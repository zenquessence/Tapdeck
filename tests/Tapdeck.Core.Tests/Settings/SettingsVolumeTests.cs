using Tapdeck.Core.Settings;

namespace Tapdeck.Core.Tests.Settings;

/// <summary>The monitor and cable volumes in the settings file.</summary>
public class SettingsVolumeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<AppSettings> Load(string json)
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, json, Ct);

        var result = await new SettingsStore(path).LoadAsync(Ct);

        Assert.Null(result.Warning);
        return result.Settings;
    }

    [Fact]
    public void Both_volumes_default_to_100()
    {
        var settings = new AppSettings();

        Assert.Equal(100, settings.MonitorVolumePercent);
        Assert.Equal(100, settings.CableVolumePercent);
    }

    [Fact]
    public async Task A_settings_file_from_before_volumes_existed_loads_at_100()
    {
        var settings = await Load("""{ "monitorDeviceId": "A", "lastProfilePath": "p.json" }""");

        Assert.Equal(100, settings.MonitorVolumePercent);
        Assert.Equal(100, settings.CableVolumePercent);
        Assert.Equal("A", settings.MonitorDeviceId);
    }

    [Fact]
    public async Task The_volumes_survive_a_save_and_load()
    {
        using var dir = new TempDirectory();
        var store = new SettingsStore(dir.FilePath("settings.json"));

        await store.SaveAsync(new AppSettings { MonitorVolumePercent = 35, CableVolumePercent = 0 }, Ct);
        var result = await store.LoadAsync(Ct);

        Assert.Equal(35, result.Settings.MonitorVolumePercent);
        Assert.Equal(0, result.Settings.CableVolumePercent);
        Assert.Null(result.Warning);
    }

    [Fact]
    public async Task Volumes_outside_0_to_100_are_brought_inside_without_a_warning()
    {
        var settings = await Load("""{ "monitorVolumePercent": 250, "cableVolumePercent": -4 }""");

        Assert.Equal(100, settings.MonitorVolumePercent);
        Assert.Equal(0, settings.CableVolumePercent);
    }
}
