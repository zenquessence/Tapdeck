using Tapdeck.Core.Hotkeys;
using Tapdeck.Core.Settings;

namespace Tapdeck.Core.Tests.Settings;

public class SettingsStoreTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_missing_file_gives_default_settings()
    {
        using var dir = new TempDirectory();
        var store = new SettingsStore(dir.FilePath("settings.json"));

        var settings = await store.LoadAsync(Ct);

        Assert.Equal(new AppSettings(), settings);
        Assert.Null(settings.MonitorDeviceId);
        Assert.Null(settings.CableDeviceId);
        Assert.Null(settings.StopAllHotkey);
        Assert.Null(settings.LastProfilePath);
    }

    [Fact]
    public async Task A_missing_folder_gives_default_settings()
    {
        using var dir = new TempDirectory();
        var store = new SettingsStore(Path.Combine(dir.DirectoryPath, "not", "there", "settings.json"));

        Assert.Equal(new AppSettings(), await store.LoadAsync(Ct));
    }

    [Fact]
    public async Task Round_trip_preserves_every_field()
    {
        using var dir = new TempDirectory();
        var store = new SettingsStore(dir.FilePath("settings.json"));
        var original = new AppSettings
        {
            MonitorDeviceId = "{0.0.0.00000000}.{aaaa-bbbb}",
            MonitorDeviceName = "Speakers (Realtek(R) Audio)",
            CableDeviceId = "{0.0.0.00000000}.{cccc-dddd}",
            CableDeviceName = "CABLE Input (VB-Audio Virtual Cable)",
            StopAllHotkey = new HotkeyGesture(HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, "F12"),
            LastProfilePath = @"C:\Users\Zoë\Documents\Tapdeck\stream board.json",
        };

        await store.SaveAsync(original, Ct);
        var loaded = await store.LoadAsync(Ct);

        Assert.Equal(original, loaded);
    }

    [Fact]
    public async Task Save_creates_the_folder_and_leaves_no_temp_files()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.DirectoryPath, "Tapdeck", "settings.json");
        var store = new SettingsStore(path);

        await store.SaveAsync(new AppSettings { LastProfilePath = @"C:\a.json" }, Ct);

        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    [Fact]
    public async Task Saved_file_uses_camelCase_names()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        var store = new SettingsStore(path);

        await store.SaveAsync(new AppSettings
        {
            MonitorDeviceId = "m",
            CableDeviceId = "c",
            StopAllHotkey = new HotkeyGesture(HotkeyModifiers.None, "F12"),
            LastProfilePath = "p",
        }, Ct);

        var text = await File.ReadAllTextAsync(path, Ct);
        foreach (var name in new[] { "monitorDeviceId", "cableDeviceId", "stopAllHotkey", "lastProfilePath" })
        {
            Assert.Contains($"\"{name}\"", text, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("42")]
    [InlineData("""{ "monitorDeviceId": 5 }""")]
    [InlineData("""{ "stopAllHotkey": "F12" }""")]
    [InlineData("""{ "stopAllHotkey": { "modifiers": "banana", "key": "F12" } }""")]
    public async Task A_corrupt_file_falls_back_to_default_settings(string contents)
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, contents, Ct);

        var settings = await new SettingsStore(path).LoadAsync(Ct);

        Assert.Equal(new AppSettings(), settings);
    }

    [Fact]
    public async Task The_next_save_replaces_a_corrupt_file()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, "garbage", Ct);
        var store = new SettingsStore(path);

        await store.SaveAsync(new AppSettings { CableDeviceId = "c" }, Ct);

        Assert.Equal("c", (await store.LoadAsync(Ct)).CableDeviceId);
    }

    [Fact]
    public async Task Blank_strings_become_null()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, """
            {
              "monitorDeviceId": "",
              "monitorDeviceName": "   ",
              "cableDeviceId": null,
              "cableDeviceName": " ",
              "lastProfilePath": ""
            }
            """, Ct);

        var settings = await new SettingsStore(path).LoadAsync(Ct);

        Assert.Equal(new AppSettings(), settings);
    }

    [Fact]
    public async Task Unknown_fields_are_ignored_and_a_hotkey_with_no_key_is_kept_empty()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, """
            {
              "somethingNew": true,
              "cableDeviceId": "c",
              "stopAllHotkey": { "modifiers": "ctrl" }
            }
            """, Ct);

        var settings = await new SettingsStore(path).LoadAsync(Ct);

        Assert.Equal("c", settings.CableDeviceId);
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.Ctrl, string.Empty), settings.StopAllHotkey);
    }

    [Fact]
    public async Task A_stored_stop_all_hotkey_that_breaks_the_rules_is_kept()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, """{ "stopAllHotkey": { "modifiers": "none", "key": "Space" } }""", Ct);

        var settings = await new SettingsStore(path).LoadAsync(Ct);

        Assert.Equal(new HotkeyGesture(HotkeyModifiers.None, "Space"), settings.StopAllHotkey);
        Assert.False(HotkeyRules.Validate(settings.StopAllHotkey!).IsValid);
    }

    [Fact]
    public async Task A_file_with_a_byte_order_mark_loads()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, """{ "cableDeviceId": "c" }""", new System.Text.UTF8Encoding(true), Ct);

        Assert.Equal("c", (await new SettingsStore(path).LoadAsync(Ct)).CableDeviceId);
    }

    [Fact]
    public void Default_path_is_AppData_Tapdeck_settings_json()
    {
        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Tapdeck",
            "settings.json");

        Assert.Equal(expected, SettingsStore.DefaultPath);
    }

    [Fact]
    public void A_blank_path_is_rejected()
    {
        Assert.ThrowsAny<ArgumentException>(() => new SettingsStore(" "));
    }
}
