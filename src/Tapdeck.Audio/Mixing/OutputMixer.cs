using System.Collections.Concurrent;
using NAudio.Wave;

namespace Tapdeck.Audio.Mixing;

/// <summary>
/// Mixes the sounds that are playing on one output device into a single stereo float stream.
/// <para>
/// <b>Threads.</b> <see cref="Play"/>, <see cref="StopLoop"/> and <see cref="StopAll"/> may be called from any thread. They only put a command in a
/// queue. <see cref="Read"/> is called by the one audio thread, which takes the commands at the start of each read, so a
/// command takes effect on the next buffer (a few milliseconds), and commands apply in the order they were queued.
/// </para>
/// <para>
/// <b>Real-time rules.</b> <see cref="Read"/> takes no locks and, once the voice array has grown to the number of sounds in
/// use, allocates nothing. Voices are created by the caller of <see cref="Play"/>, never on the audio thread.
/// </para>
/// <para>
/// <b>Output.</b> <see cref="Read"/> always fills the whole buffer (silence when nothing is playing) and returns its length,
/// because an NAudio player treats a return of 0 as the end of the stream and stops. The sum is clamped to ±1.
/// </para>
/// </summary>
internal sealed class OutputMixer : ISampleProvider
{
    private const int InitialVoiceCapacity = 32;

    private readonly ConcurrentQueue<Command> _commands = new();
    private readonly int _fadeFrames;

    // The sounds asked to loop and not asked to stop since. Kept by the callers, never touched by the audio thread.
    private readonly ConcurrentDictionary<Guid, byte> _loops = new();

    // Touched only by the audio thread.
    private Voice[] _voices = new Voice[InitialVoiceCapacity];
    private int _voiceCount;

    private int _activeVoiceCount;

    // The output level. _targetVolume is written from any thread. _appliedVolume is where the audio thread has got to.
    private float _targetVolume;
    private float _appliedVolume;

    /// <param name="sampleRate">The device's sample rate. Every buffer passed to <see cref="Play"/> must be at this rate.</param>
    /// <param name="volume">The starting output level, 0 to 1.</param>
    public OutputMixer(int sampleRate, float volume = 1f)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);

        _targetVolume = _appliedVolume = ClampVolume(volume);

        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);
        _fadeFrames = (int)Math.Max(1L, (long)sampleRate * AudioConstants.StopFadeMilliseconds / 1000);
    }

    public WaveFormat WaveFormat { get; }

    /// <summary>How many frames a fade-out lasts at this sample rate.</summary>
    public int FadeFrames => _fadeFrames;

    /// <summary>
    /// How many voices were sounding at the end of the last <see cref="Read"/>, including ones fading out.
    /// Safe to read from any thread.
    /// </summary>
    public int ActiveVoiceCount => Volatile.Read(ref _activeVoiceCount);

    /// <summary>The level this output is heading to, 0 to 1. Safe to read from any thread.</summary>
    public float Volume => Volatile.Read(ref _targetVolume);

    /// <summary>How many queued commands the audio thread has not taken yet. Safe to read from any thread.</summary>
    public int PendingCommandCount => _commands.Count;

    /// <summary>
    /// Starts a sound. With <see cref="RetriggerMode.Restart"/>, plays of the same sound that are already sounding fade out
    /// over <see cref="FadeFrames"/> frames as this one starts. With <see cref="RetriggerMode.Overlap"/> they are left alone.
    /// With <see cref="RetriggerMode.Loop"/> the sound repeats until <see cref="StopLoop"/> or <see cref="StopAll"/>. The caller
    /// checks <see cref="IsLooping"/> first: a second loop of the same sound would play on top of the first.
    /// </summary>
    /// <param name="soundId">Identifies the sound, so a restart knows which voices to fade.</param>
    /// <param name="samples">Interleaved stereo float at this mixer's sample rate. Never modified, and kept until the voice ends.</param>
    /// <param name="gain">Linear level, 0 or more.</param>
    public void Play(Guid soundId, ReadOnlyMemory<float> samples, float gain, RetriggerMode mode)
    {
        if (samples.Length % 2 != 0)
        {
            throw new ArgumentException("Samples must hold whole stereo frames.", nameof(samples));
        }

        if (!(gain >= 0f) || float.IsInfinity(gain)) // also rejects NaN
        {
            throw new ArgumentOutOfRangeException(nameof(gain), gain, "Gain must be a finite number, 0 or more.");
        }

        if (mode == RetriggerMode.Loop && samples.Length > 0)
        {
            _loops[soundId] = 0;
        }

        var voice = new Voice(soundId, samples, gain, isLooping: mode == RetriggerMode.Loop);
        _commands.Enqueue(new Command(CommandKind.Play, soundId, voice, mode));
    }

    /// <summary>Whether the sound was started as a loop and has not been stopped since. Safe to call from any thread.</summary>
    public bool IsLooping(Guid soundId) => _loops.ContainsKey(soundId);

    /// <summary>Fades the sound's loop to silence over <see cref="FadeFrames"/> frames. Other plays of the sound are left alone.</summary>
    public void StopLoop(Guid soundId)
    {
        _loops.TryRemove(soundId, out _);
        _commands.Enqueue(new Command(CommandKind.StopLoop, soundId, null, RetriggerMode.Overlap));
    }

    /// <summary>
    /// Sets the level of this whole output (all sounds together), 0 to 1. Safe from any thread. It takes effect within the
    /// next buffer and moves in a straight line across that buffer, so a drag on a slider does not click.
    /// </summary>
    public void SetVolume(float volume) => Volatile.Write(ref _targetVolume, ClampVolume(volume));

    private static float ClampVolume(float volume) => float.IsNaN(volume) ? 0f : Math.Clamp(volume, 0f, 1f);

    /// <summary>Fades every sound that is playing to silence over <see cref="FadeFrames"/> frames. Sounds started afterwards play normally.</summary>
    public void StopAll()
    {
        _loops.Clear();
        _commands.Enqueue(new Command(CommandKind.StopAll, Guid.Empty, null, RetriggerMode.Overlap));
    }

    /// <summary>Fills <paramref name="buffer"/> completely and returns its length. A trailing odd sample, if any, is set to 0.</summary>
    public int Read(Span<float> buffer)
    {
        while (_commands.TryDequeue(out var command))
        {
            Apply(command);
        }

        buffer.Clear();

        var frames = buffer.Length / 2;
        if (frames > 0 && _voiceCount > 0)
        {
            for (var i = 0; i < _voiceCount; i++)
            {
                MixInto(_voices[i], buffer, frames);
            }

            ApplyVolume(buffer[..(frames * 2)], frames);
            Clamp(buffer[..(frames * 2)]);
        }
        else
        {
            // Nothing to scale, but keep up with the level so a sound that starts later does not fade in from an old one.
            _appliedVolume = Volatile.Read(ref _targetVolume);
        }

        RemoveFinishedVoices();
        Volatile.Write(ref _activeVoiceCount, _voiceCount);

        return buffer.Length;
    }

    // ---- Commands ----------------------------------------------------------------------------------------------

    private void Apply(Command command)
    {
        switch (command.Kind)
        {
            case CommandKind.Play:
                var voice = command.Voice!;
                if (command.Mode == RetriggerMode.Restart)
                {
                    for (var i = 0; i < _voiceCount; i++)
                    {
                        if (_voices[i].SoundId == voice.SoundId)
                        {
                            BeginFadeOut(_voices[i]);
                        }
                    }
                }

                if (voice.FrameCount > 0)
                {
                    AddVoice(voice);
                }

                break;

            case CommandKind.StopLoop:
                for (var i = 0; i < _voiceCount; i++)
                {
                    if (_voices[i].IsLooping && _voices[i].SoundId == command.SoundId)
                    {
                        BeginFadeOut(_voices[i]);
                    }
                }

                break;

            case CommandKind.StopAll:
                for (var i = 0; i < _voiceCount; i++)
                {
                    BeginFadeOut(_voices[i]);
                }

                break;
        }
    }

    private void BeginFadeOut(Voice voice)
    {
        if (voice.IsFading)
        {
            return; // already on its way out; a second request must not restart the fade
        }

        if (!voice.HasStarted)
        {
            // It has not made a sound yet (it was started in this same batch of commands), so there is nothing to
            // fade. Dropping it avoids a doubled attack when a button is hit twice within one buffer.
            voice.Position = voice.FrameCount;
            return;
        }

        voice.FadeFrames = _fadeFrames;
        voice.FadePosition = 0;
    }

    private void AddVoice(Voice voice)
    {
        if (_voiceCount == _voices.Length)
        {
            // Rare: more simultaneous sounds than ever before. This is the only allocation the audio thread can make.
            Array.Resize(ref _voices, _voices.Length * 2);
        }

        _voices[_voiceCount++] = voice;
    }

    // ---- Mixing ------------------------------------------------------------------------------------------------

    private static void MixInto(Voice voice, Span<float> output, int frames)
    {
        // Once for a normal play. A loop goes round as often as the buffer needs, joining the end to the start with no gap.
        for (var done = 0; done < frames && !voice.IsFinished;)
        {
            done += MixSegment(voice, output[(done * 2)..], frames - done);
            if (voice.IsLooping && voice.Position == voice.FrameCount)
            {
                voice.Position = 0;
            }
        }
    }

    /// <summary>Mixes up to the end of the clip, the fade or the buffer, whichever comes first. Returns the frames mixed.</summary>
    private static int MixSegment(Voice voice, Span<float> output, int frames)
    {
        voice.HasStarted = true;

        var source = voice.Samples.Span;
        var count = Math.Min(frames, voice.FrameCount - voice.Position);
        var gain = voice.Gain;

        if (voice.IsFading)
        {
            count = Math.Min(count, voice.FadeFrames - voice.FadePosition);

            // Linear ramp from full level down to 1/FadeFrames of it over FadeFrames frames. The frame after the last
            // one is silent, so the voice is gone exactly FadeFrames frames after the fade began.
            var step = 1f / voice.FadeFrames;
            for (var i = 0; i < count; i++)
            {
                var level = gain * (voice.FadeFrames - voice.FadePosition - i) * step;
                var s = (voice.Position + i) * 2;
                output[i * 2] += source[s] * level;
                output[i * 2 + 1] += source[s + 1] * level;
            }

            voice.FadePosition += count;
        }
        else
        {
            for (var i = 0; i < count; i++)
            {
                var s = (voice.Position + i) * 2;
                output[i * 2] += source[s] * gain;
                output[i * 2 + 1] += source[s + 1] * gain;
            }
        }

        voice.Position += count;
        return count;
    }

    /// <summary>Scales the mix by the output level, moving from the previous level to the current one across the buffer.</summary>
    private void ApplyVolume(Span<float> samples, int frames)
    {
        var target = Volatile.Read(ref _targetVolume);
        var start = _appliedVolume;
        _appliedVolume = target;

        if (start == 1f && target == 1f)
        {
            return;
        }

        var step = (target - start) / frames;
        for (var i = 0; i < frames; i++)
        {
            var level = start + step * (i + 1);
            samples[i * 2] *= level;
            samples[i * 2 + 1] *= level;
        }
    }

    private static void Clamp(Span<float> samples)
    {
        for (var i = 0; i < samples.Length; i++)
        {
            var s = samples[i];
            if (s > 1f)
            {
                samples[i] = 1f;
            }
            else if (s < -1f)
            {
                samples[i] = -1f;
            }
        }
    }

    /// <summary>Removes voices that have reached the end of their clip or the end of their fade, keeping the order of the rest.</summary>
    private void RemoveFinishedVoices()
    {
        var kept = 0;
        for (var i = 0; i < _voiceCount; i++)
        {
            var voice = _voices[i];
            if (voice.IsFinished)
            {
                continue;
            }

            _voices[kept++] = voice;
        }

        // Clear the vacated slots so finished voices (and their clips) can be collected.
        Array.Clear(_voices, kept, _voiceCount - kept);
        _voiceCount = kept;
    }

    // ---- Types -------------------------------------------------------------------------------------------------

    private enum CommandKind
    {
        Play,
        StopLoop,
        StopAll,
    }

    private readonly record struct Command(CommandKind Kind, Guid SoundId, Voice? Voice, RetriggerMode Mode);

    /// <summary>One play of one sound. Owned by the audio thread once it has been dequeued.</summary>
    private sealed class Voice
    {
        public Voice(Guid soundId, ReadOnlyMemory<float> samples, float gain, bool isLooping)
        {
            IsLooping = isLooping;
            SoundId = soundId;
            Samples = samples;
            Gain = gain;
            FrameCount = samples.Length / 2;
        }

        public Guid SoundId { get; }

        public ReadOnlyMemory<float> Samples { get; }

        public float Gain { get; }

        public int FrameCount { get; }

        /// <summary>Goes back to the start of the clip at the end, until it is faded out.</summary>
        public bool IsLooping { get; }

        /// <summary>Whether any of it has been mixed yet. <see cref="Position"/> cannot tell, because a loop returns to 0.</summary>
        public bool HasStarted;

        /// <summary>The next frame to play.</summary>
        public int Position;

        /// <summary>Length of the fade-out in frames, or 0 when the voice is not fading.</summary>
        public int FadeFrames;

        /// <summary>How many frames of the fade-out have been played.</summary>
        public int FadePosition;

        public bool IsFading => FadeFrames > 0;

        public bool IsFinished => Position >= FrameCount || (IsFading && FadePosition >= FadeFrames);
    }
}
