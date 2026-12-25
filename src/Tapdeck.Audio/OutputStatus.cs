namespace Tapdeck.Audio;

public enum OutputState
{
    /// <summary>Nothing is playing on this output: not selected, unavailable, or blocked. <see cref="OutputStatus.Issue"/> says which.</summary>
    Inactive,

    /// <summary>The output is being opened.</summary>
    Starting,

    /// <summary>The output is open and will play sounds.</summary>
    Running,

    /// <summary>The output failed to start or stopped while running. It plays nothing until it is retried or reconfigured.</summary>
    Faulted,
}

/// <summary>Why an output is not doing what was asked, or a note about how it is running.</summary>
public enum OutputIssue
{
    None,

    /// <summary>
    /// Monitor only. The chosen device is not available, so the output is running on the system default device instead.
    /// The state is <see cref="OutputState.Running"/>.
    /// </summary>
    DeviceMissingFellBackToDefault,

    /// <summary>Cable only. The chosen device is not available, so the output is silent. The state is <see cref="OutputState.Inactive"/>.</summary>
    DeviceMissing,

    /// <summary>The device was removed or turned off while the output was running. The state is <see cref="OutputState.Faulted"/>.</summary>
    DeviceRemoved,

    /// <summary>The output could not be opened, for example because another program has the device in exclusive mode.</summary>
    InitFailed,

    /// <summary>The output stopped while running, for a reason other than the device going away.</summary>
    PlaybackFailed,

    /// <summary>There is no audio output device at all.</summary>
    NoDevices,

    /// <summary>
    /// Cable only. The cable was set to the same device as the monitor, which would play every sound twice on one device,
    /// so the cable output is off. It starts by itself once either one is changed. The state is <see cref="OutputState.Inactive"/>.
    /// </summary>
    SameDeviceAsMonitor,
}

/// <summary>The current condition of one output.</summary>
/// <param name="Role">Which output.</param>
/// <param name="State">What it is doing.</param>
/// <param name="DeviceId">The device it is using or last used (or, for <see cref="OutputIssue.SameDeviceAsMonitor"/>, the clashing device). Null when there is none.</param>
/// <param name="DeviceName">The friendly name of <paramref name="DeviceId"/>.</param>
/// <param name="Issue">Why it is not as requested, or <see cref="OutputIssue.None"/>.</param>
/// <param name="Detail">Technical detail for a failure, such as the system's error message. Null otherwise.</param>
public sealed record OutputStatus(
    OutputRole Role,
    OutputState State,
    string? DeviceId,
    string? DeviceName,
    OutputIssue Issue = OutputIssue.None,
    string? Detail = null);

public sealed class OutputStatusChangedEventArgs : EventArgs
{
    public OutputStatusChangedEventArgs(OutputStatus status)
    {
        Status = status;
    }

    public OutputStatus Status { get; }
}
