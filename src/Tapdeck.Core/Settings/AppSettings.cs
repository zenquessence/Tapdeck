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

    /// <summary>Level of the monitor output as a whole percentage, 0 to 100. A file without it means 100.</summary>
    public int MonitorVolumePercent { get; init; } = MaxVolumePercent;

    /// <summary>Level of the cable output as a whole percentage, 0 to 100. A file without it means 100.</summary>
    public int CableVolumePercent { get; init; } = MaxVolumePercent;

    public const int MaxVolumePercent = 100;

    public HotkeyGesture? StopAllHotkey { get; init; }

    /// <summary>The profile file to reopen at startup.</summary>
    public string? LastProfilePath { get; init; }

    /// <summary>
    /// True (the default, and what a file from before this setting means) when closing or minimizing the window hides it to
    /// the tray instead, so hotkeys and audio keep working. False makes close exit and minimize go to the taskbar.
    /// </summary>
    public bool KeepRunningInTray { get; init; } = true;
}
