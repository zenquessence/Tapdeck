using Tapdeck.Core.Hotkeys;

namespace Tapdeck.Core.Settings;

/// <summary>
/// Per-machine settings that are not part of a profile. A null device ID means "System default" for the monitor
/// and "None" for the cable.
/// </summary>
public sealed record AppSettings
{
    public string? MonitorDeviceId { get; init; }

    /// <summary>Friendly name of the monitor device, kept so a warning can name a device that is no longer present.</summary>
    public string? MonitorDeviceName { get; init; }

    public string? CableDeviceId { get; init; }

    /// <summary>Friendly name of the cable device, kept so a warning can name a device that is no longer present.</summary>
    public string? CableDeviceName { get; init; }

    public HotkeyGesture? StopAllHotkey { get; init; }

    /// <summary>The profile file to reopen at startup.</summary>
    public string? LastProfilePath { get; init; }
}
