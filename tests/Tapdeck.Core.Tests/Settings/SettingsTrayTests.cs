using Tapdeck.Core.Settings;

namespace Tapdeck.Core.Tests.Settings;

/// <summary>The Keep running in tray setting in the settings file.</summary>
public class SettingsTrayTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Keep_running_in_tray_is_on_by_default()
    {
        Assert.True(new AppSettings().KeepRunningInTray);
    }

    [Fact]
    public async Task A_settings_file_from_before_the_tray_existed_loads_with_it_on()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, """{ "monitorDeviceId": "A", "lastProfilePath": "p.json" }""", Ct);

        var result = await new SettingsStore(path).LoadAsync(Ct);

        Assert.Null(result.Warning);
        Assert.True(result.Settings.KeepRunningInTray);
        Assert.Equal("A", result.Settings.MonitorDeviceId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_choice_survives_a_save_and_load(bool keepRunning)
    {
        using var dir = new TempDirectory();
        var store = new SettingsStore(dir.FilePath("settings.json"));

        await store.SaveAsync(new AppSettings { KeepRunningInTray = keepRunning }, Ct);
        var result = await store.LoadAsync(Ct);

        Assert.Equal(keepRunning, result.Settings.KeepRunningInTray);
        Assert.Null(result.Warning);
    }
}