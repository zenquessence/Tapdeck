namespace Tapdeck.App.ViewModels;

public enum DeviceChoiceKind
{
    /// <summary>"System default": the monitor follows whichever device Windows plays to.</summary>
    SystemDefault,

    /// <summary>"None": the cable is switched off.</summary>
    None,

    /// <summary>A device that is connected right now.</summary>
    Device,

    /// <summary>A device that was chosen earlier but is not connected now. Shown so the selection does not silently change.</summary>
    NotConnected,
}

/// <summary>One entry in an output's device dropdown.</summary>
/// <param name="Id">The device's endpoint ID, or null for "System default" and "None".</param>
/// <param name="Name">What the dropdown shows.</param>
/// <param name="DeviceName">The device's own name, for saving in the settings. Null for "System default" and "None".</param>
public sealed record DeviceChoice(string? Id, string Name, DeviceChoiceKind Kind, string? DeviceName = null);
