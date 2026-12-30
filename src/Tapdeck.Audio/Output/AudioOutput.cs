using Tapdeck.Audio.Clips;
using Tapdeck.Audio.Mixing;

namespace Tapdeck.Audio.Output;

/// <summary>
/// One running output: a device, the mixer feeding it, and the player pulling from that mixer. Built by <see cref="Start"/>,
/// which returns only once the device is playing. The mixer keeps running (silent when idle) until <see cref="Dispose"/>.
/// </summary>
internal sealed class AudioOutput : IDisposable
{
    private readonly IOutputPlayer _player;
    private readonly Action<AudioOutput, OutputPlayerException?> _onStopped;

    private AudioOutput(
        AudioDeviceInfo device,
        int sampleRate,
        OutputMixer mixer,
        IOutputPlayer player,
        Action<AudioOutput, OutputPlayerException?> onStopped)
    {
        DeviceId = device.Id;
        DeviceName = device.Name;
        SampleRate = sampleRate;
        Mixer = mixer;
        _player = player;
        _onStopped = onStopped;
    }

    public string DeviceId { get; }

    public string DeviceName { get; }

    /// <summary>The device's mix rate, which the mixer and every clip buffer on this output use.</summary>
    public int SampleRate { get; }

    public OutputMixer Mixer { get; }

    /// <summary>Opens the device and starts playing silence, ready for sounds.</summary>
    /// <param name="role">Which output this is. The player factory uses it to choose the player's settings.</param>
    /// <param name="onStopped">
    /// Called, on a background thread, when the player stops: a removed device, a driver error, or simply this output being
    /// disposed, because a player may announce that too. The owner decides whether it still cares. The engine does so by
    /// checking that this output still holds its slot, which is the case only for a failure, never for a deliberate stop.
    /// </param>
    /// <exception cref="OutputPlayerException">The device could not be opened.</exception>
    public static AudioOutput Start(
        IOutputPlayerFactory factory,
        AudioDeviceInfo device,
        int sampleRate,
        OutputRole role,
        Action<AudioOutput, OutputPlayerException?> onStopped,
        float volume = 1f)
    {
        var mixer = new OutputMixer(sampleRate, volume);
        var player = factory.Create(device.Id, role);
        var output = new AudioOutput(device, sampleRate, mixer, player, onStopped);

        player.Stopped += output.OnPlayerStopped;
        try
        {
            player.Start(mixer);
        }
        catch
        {
            output.Dispose();
            throw;
        }

        return output;
    }

    /// <summary>Queues a sound on this output at this output's own sample rate.</summary>
    public void Play(PreloadedClip clip, float gain, RetriggerMode mode) =>
        Mixer.Play(clip.Id, clip.GetBuffer(SampleRate), gain, mode);

    public bool IsLooping(Guid soundId) => Mixer.IsLooping(soundId);

    public void StopLoop(Guid soundId) => Mixer.StopLoop(soundId);

    public void StopAll() => Mixer.StopAll();

    /// <summary>Sets the level of this whole output, 0 to 1.</summary>
    public void SetVolume(float volume) => Mixer.SetVolume(volume);

    public void Dispose() => _player.Dispose();

    private void OnPlayerStopped(object? sender, OutputPlayerStoppedEventArgs e) => _onStopped(this, e.Error);
}
