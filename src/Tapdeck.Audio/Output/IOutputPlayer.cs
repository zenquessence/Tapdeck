using NAudio.Wave;

namespace Tapdeck.Audio.Output;

/// <summary>What went wrong with an output player, in terms the engine acts on.</summary>
internal enum OutputFailure
{
    /// <summary>The device was removed, disabled or not found.</summary>
    DeviceRemoved,

    /// <summary>Another program has the device open in exclusive mode.</summary>
    DeviceInUse,

    /// <summary>Anything else.</summary>
    Other,
}

/// <summary>An output player failed to start or stopped with an error. <see cref="Exception.Message"/> is written for the user.</summary>
internal sealed class OutputPlayerException : Exception
{
    public OutputPlayerException(OutputFailure failure, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Failure = failure;
    }

    public OutputFailure Failure { get; }
}

internal sealed class OutputPlayerStoppedEventArgs : EventArgs
{
    public OutputPlayerStoppedEventArgs(OutputPlayerException? error)
    {
        Error = error;
    }

    /// <summary>Why the player stopped. Null when it stopped without an error.</summary>
    public OutputPlayerException? Error { get; }
}

/// <summary>
/// Plays a stream of audio to one device. A seam over NAudio's <c>WasapiPlayer</c> so the engine can be tested without hardware.
/// </summary>
internal interface IOutputPlayer : IDisposable
{
    /// <summary>
    /// Raised, on a background thread, when the player stops for any reason, including a device being removed.
    /// Not guaranteed to be raised after <see cref="IDisposable.Dispose"/>.
    /// </summary>
    event EventHandler<OutputPlayerStoppedEventArgs>? Stopped;

    /// <summary>Opens the device and starts pulling audio from <paramref name="source"/>. Blocks until it is playing.</summary>
    /// <exception cref="OutputPlayerException">The device could not be opened.</exception>
    void Start(ISampleProvider source);
}

internal interface IOutputPlayerFactory
{
    /// <summary>
    /// Creates a player for a device, set up for the output <paramref name="role"/> it serves. Does not open the device
    /// until <see cref="IOutputPlayer.Start"/>.
    /// </summary>
    IOutputPlayer Create(string deviceId, OutputRole role);
}
