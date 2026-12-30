using Tapdeck.Audio.Clips;

namespace Tapdeck.Audio;

/// <summary>
/// Everything the app needs from the audio engine: loading clips, playing them to the monitor and cable outputs, and
/// choosing and watching those outputs. Contains no UI types.
/// </summary>
public interface IAudioEngine : IDisposable
{
    /// <summary>Raised when an output's status changes, on whatever thread caused the change. Read <see cref="GetStatus"/> for the latest.</summary>
    event EventHandler<OutputStatusChangedEventArgs>? OutputStatusChanged;

    /// <summary>The output devices available right now, sorted by name.</summary>
    IReadOnlyList<AudioDeviceInfo> GetRenderDevices();

    /// <summary>The latest status of an output. Safe to call from any thread.</summary>
    OutputStatus GetStatus(OutputRole role);

    /// <summary>
    /// Chooses the device for an output and brings it up to date, including re-checking whether the cable clashes with the
    /// monitor. Passing the device an output already runs on does nothing, except that it reconnects an output that has faulted.
    /// </summary>
    /// <param name="deviceId">
    /// The device to use. Null means the system default device for the monitor, and no device (silent) for the cable.
    /// A device that is not available falls back to the default for the monitor and leaves the cable silent.
    /// </param>
    /// <returns>The output's status afterwards.</returns>
    Task<OutputStatus> ConfigureOutputAsync(OutputRole role, string? deviceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tries to bring a faulted output back on the same device it was set to. Unlike <see cref="ConfigureOutputAsync"/> it never
    /// falls back to the default device: if the device is still not there, the output stays as it was.
    /// </summary>
    Task<OutputStatus> RetryOutputAsync(OutputRole role, CancellationToken cancellationToken = default);

    /// <summary>Decodes a file and keeps it ready to play under <paramref name="soundId"/>. A failure is returned, not thrown.</summary>
    Task<ClipLoadResult> LoadClipAsync(Guid soundId, string? path, CancellationToken cancellationToken = default);

    /// <summary>Forgets a clip. Plays already sounding finish normally, except a loop, which fades out because it has no end.</summary>
    void RemoveClip(Guid soundId);

    /// <summary>
    /// Plays a loaded sound on every output that is running. Returns immediately. Does nothing if the sound is not loaded.
    /// If the sound is looping, the loop fades out on every output first, and with <see cref="RetriggerMode.Loop"/> that is all
    /// that happens, so the same trigger starts and stops a loop.
    /// </summary>
    /// <param name="volume">Linear level, clamped to 0 to 1.</param>
    void Play(Guid soundId, float volume, RetriggerMode mode);

    /// <summary>True while the sound is looping on at least one output. Safe to call from any thread.</summary>
    bool IsLooping(Guid soundId);

    /// <summary>
    /// Sets the level of one output, which scales everything that output plays and nothing the other output plays. It applies
    /// at once to sounds already playing, is kept when the output changes device, and is applied again when the output starts.
    /// Safe to call from any thread.
    /// </summary>
    /// <param name="volume">Linear level, clamped to 0 to 1. The default is 1.</param>
    void SetOutputVolume(OutputRole role, float volume);

    /// <summary>Fades every sound to silence over <see cref="AudioConstants.StopFadeMilliseconds"/> milliseconds.</summary>
    void StopAll();
}
