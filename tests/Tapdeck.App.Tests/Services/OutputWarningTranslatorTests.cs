using Tapdeck.App.Services;
using Tapdeck.Audio;

namespace Tapdeck.App.Tests.Services;

public class OutputWarningTranslatorTests
{
    private static OutputStatus Status(
        OutputRole role,
        OutputState state,
        OutputIssue issue = OutputIssue.None,
        string? id = "id",
        string? name = "Some Device",
        string? detail = null) => new(role, state, id, name, issue, detail);

    [Theory]
    [InlineData(OutputRole.Monitor, OutputState.Running)]
    [InlineData(OutputRole.Monitor, OutputState.Inactive)]
    [InlineData(OutputRole.Cable, OutputState.Running)]
    [InlineData(OutputRole.Cable, OutputState.Inactive)]
    public void An_output_with_no_issue_needs_no_warning(OutputRole role, OutputState state)
    {
        Assert.Null(OutputWarningTranslator.Translate(Status(role, state), "Saved"));
    }

    [Fact]
    public void A_monitor_that_fell_back_names_both_devices_and_cannot_be_retried()
    {
        var status = Status(OutputRole.Monitor, OutputState.Running, OutputIssue.DeviceMissingFellBackToDefault, name: "Speakers (Realtek)");

        var warning = OutputWarningTranslator.Translate(status, "Studio Headphones")!;

        Assert.Contains("Studio Headphones", warning.Message, StringComparison.Ordinal); // what was chosen
        Assert.Contains("Speakers (Realtek)", warning.Message, StringComparison.Ordinal); // what is used instead
        Assert.Contains("default", warning.Message, StringComparison.Ordinal);
        Assert.False(warning.CanRetry);
    }

    [Fact]
    public void A_monitor_that_fell_back_still_reads_well_when_the_saved_name_is_unknown()
    {
        var status = Status(OutputRole.Monitor, OutputState.Running, OutputIssue.DeviceMissingFellBackToDefault, name: "Speakers");

        var warning = OutputWarningTranslator.Translate(status, null)!;

        Assert.Contains("The monitor device you chose isn't available", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("\"\"", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_cable_names_the_saved_device_and_says_the_cable_is_off()
    {
        var status = Status(OutputRole.Cable, OutputState.Inactive, OutputIssue.DeviceMissing, id: "gone", name: null);

        var warning = OutputWarningTranslator.Translate(status, "CABLE Input (VB-Audio Virtual Cable)")!;

        Assert.Contains("CABLE Input (VB-Audio Virtual Cable)", warning.Message, StringComparison.Ordinal);
        Assert.Contains("cable output is off", warning.Message, StringComparison.Ordinal);
        Assert.False(warning.CanRetry);
    }

    [Fact]
    public void The_same_device_warning_names_the_device_and_explains_why_the_cable_is_off()
    {
        var status = Status(OutputRole.Cable, OutputState.Inactive, OutputIssue.SameDeviceAsMonitor, name: "Speakers");

        var warning = OutputWarningTranslator.Translate(status, "ignored")!;

        Assert.Contains("same device as the monitor", warning.Message, StringComparison.Ordinal);
        Assert.Contains("\"Speakers\"", warning.Message, StringComparison.Ordinal);
        Assert.Contains("cable output is off", warning.Message, StringComparison.Ordinal);
        Assert.Contains("twice", warning.Message, StringComparison.Ordinal);
        Assert.False(warning.CanRetry); // retrying would not help: the user has to change a choice
    }

    [Theory]
    [InlineData(OutputRole.Monitor, "monitor")]
    [InlineData(OutputRole.Cable, "cable")]
    public void A_removed_device_names_the_output_says_it_stopped_and_can_be_retried(OutputRole role, string word)
    {
        var status = Status(role, OutputState.Faulted, OutputIssue.DeviceRemoved, name: "USB DAC");

        var warning = OutputWarningTranslator.Translate(status, "old name")!;

        Assert.Contains($"The {word} device \"USB DAC\"", warning.Message, StringComparison.Ordinal);
        Assert.Contains("removed or turned off", warning.Message, StringComparison.Ordinal);
        Assert.Contains($"{word} output has stopped", warning.Message, StringComparison.Ordinal);
        Assert.Contains("Retry", warning.Message, StringComparison.Ordinal);
        Assert.True(warning.CanRetry);
    }

    [Fact]
    public void A_start_failure_shows_the_systems_reason_and_can_be_retried()
    {
        var status = Status(
            OutputRole.Cable,
            OutputState.Faulted,
            OutputIssue.InitFailed,
            name: "CABLE Input",
            detail: "Another program is using the device in exclusive mode.");

        var warning = OutputWarningTranslator.Translate(status, null)!;

        Assert.Contains("couldn't start the cable output", warning.Message, StringComparison.Ordinal);
        Assert.Contains("\"CABLE Input\"", warning.Message, StringComparison.Ordinal);
        Assert.Contains("Another program is using the device in exclusive mode", warning.Message, StringComparison.Ordinal);
        Assert.True(warning.CanRetry);
    }

    [Fact]
    public void A_playback_failure_shows_the_reason_and_can_be_retried()
    {
        var status = Status(
            OutputRole.Monitor,
            OutputState.Faulted,
            OutputIssue.PlaybackFailed,
            name: "Speakers",
            detail: "The audio driver reported an error.");

        var warning = OutputWarningTranslator.Translate(status, null)!;

        Assert.Contains("monitor output on \"Speakers\" stopped", warning.Message, StringComparison.Ordinal);
        Assert.Contains("The audio driver reported an error", warning.Message, StringComparison.Ordinal);
        Assert.True(warning.CanRetry);
    }

    [Fact]
    public void A_failure_with_no_detail_has_no_dangling_punctuation_or_blank_gaps()
    {
        var status = Status(OutputRole.Monitor, OutputState.Faulted, OutputIssue.PlaybackFailed, name: "Speakers", detail: null);

        var warning = OutputWarningTranslator.Translate(status, null)!;

        Assert.Equal("The monitor output on \"Speakers\" stopped.", warning.Message);
    }

    [Fact]
    public void No_devices_says_so_and_can_be_retried()
    {
        var status = new OutputStatus(OutputRole.Monitor, OutputState.Inactive, null, null, OutputIssue.NoDevices);

        var warning = OutputWarningTranslator.Translate(status, null)!;

        Assert.Contains("No audio output device", warning.Message, StringComparison.Ordinal);
        Assert.True(warning.CanRetry);
    }

    [Fact]
    public void A_device_with_no_known_name_is_called_the_device_not_null()
    {
        var status = new OutputStatus(OutputRole.Cable, OutputState.Faulted, "id", null, OutputIssue.DeviceRemoved);

        var warning = OutputWarningTranslator.Translate(status, null)!;

        Assert.Contains("the device", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("null", warning.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Every_issue_that_means_trouble_produces_a_message()
    {
        var issues = Enum.GetValues<OutputIssue>().Where(i => i != OutputIssue.None);

        foreach (var issue in issues)
        {
            var status = new OutputStatus(OutputRole.Cable, OutputState.Faulted, "id", "Device", issue, "detail");
            var warning = OutputWarningTranslator.Translate(status, "Saved");

            Assert.True(warning is not null && !string.IsNullOrWhiteSpace(warning.Message), $"No message for {issue}.");
        }
    }

    [Fact]
    public void A_null_status_is_rejected()
    {
        Assert.Throws<ArgumentNullException>(() => OutputWarningTranslator.Translate(null!, null));
    }
}
