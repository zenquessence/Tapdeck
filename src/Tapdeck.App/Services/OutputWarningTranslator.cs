using Tapdeck.Audio;

namespace Tapdeck.App.Services;

/// <summary>What to tell the user about an output, and whether Retry makes sense for it.</summary>
public sealed record OutputWarning(string Message, bool CanRetry);

/// <summary>Turns the engine's output status into the words the user sees. Pure, so every case can be tested.</summary>
public static class OutputWarningTranslator
{
    /// <param name="status">The output's current status.</param>
    /// <param name="savedDeviceName">
    /// The friendly name of the device the user chose, from the settings. The engine only knows a missing device's ID,
    /// so the message uses this to name it.
    /// </param>
    /// <returns>The warning to show, or null when nothing needs saying.</returns>
    public static OutputWarning? Translate(OutputStatus status, string? savedDeviceName)
    {
        ArgumentNullException.ThrowIfNull(status);

        var output = status.Role == OutputRole.Monitor ? "monitor" : "cable";
        var device = status.DeviceName ?? savedDeviceName;
        var quoted = device is null ? "the device" : $"\"{device}\"";

        switch (status.Issue)
        {
            case OutputIssue.DeviceMissingFellBackToDefault:
                var chosen = savedDeviceName is null ? "The monitor device you chose" : $"The monitor device \"{savedDeviceName}\"";
                return new OutputWarning(
                    $"{chosen} isn't available, so Tapdeck is using the default device, \"{status.DeviceName}\". " +
                    "Connect it and open the Monitor list to switch back.",
                    CanRetry: false);

            case OutputIssue.NoDevices:
                return new OutputWarning(
                    "No audio output device was found, so the monitor output is off. Connect one and press Retry.",
                    CanRetry: true);

            case OutputIssue.DeviceMissing:
                var missing = savedDeviceName is null ? "The cable device you chose" : $"The cable device \"{savedDeviceName}\"";
                return new OutputWarning(
                    $"{missing} isn't available, so the cable output is off. " +
                    "Connect it and open the Cable list, or choose another device.",
                    CanRetry: false);

            case OutputIssue.SameDeviceAsMonitor:
                return new OutputWarning(
                    $"The cable is set to the same device as the monitor ({quoted}). The cable output is off, so sounds " +
                    "don't play twice on one device. Choose a different device for one of them.",
                    CanRetry: false);

            case OutputIssue.DeviceRemoved:
                return new OutputWarning(
                    $"The {output} device {quoted} was removed or turned off, so the {output} output has stopped. " +
                    "Reconnect it and press Retry, or choose another device.",
                    CanRetry: true);

            case OutputIssue.InitFailed:
                return new OutputWarning(
                    $"Tapdeck couldn't start the {output} output on {quoted}. {Detail(status)}".TrimEnd(),
                    CanRetry: true);

            case OutputIssue.PlaybackFailed:
                return new OutputWarning(
                    $"The {output} output on {quoted} stopped. {Detail(status)}".TrimEnd(),
                    CanRetry: true);

            default:
                return null;
        }
    }

    private static string Detail(OutputStatus status) =>
        string.IsNullOrWhiteSpace(status.Detail) ? string.Empty : status.Detail.TrimEnd('.') + ". You can press Retry or choose another device.";
}
