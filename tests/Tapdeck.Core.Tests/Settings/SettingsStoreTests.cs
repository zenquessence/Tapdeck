using System.Text;
using Tapdeck.Core.Hotkeys;
using Tapdeck.Core.Settings;

namespace Tapdeck.Core.Tests.Settings;

public class SettingsStoreTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Non-empty contents that are not valid settings JSON, so the file counts as damaged.</summary>
    public static TheoryData<string> DamagedContents() =>
    [
        "not json",
        "{",
        """{ "cableDeviceId": "c", """,
        "[]",
        "null",
        "42",
        """{ "monitorDeviceId": 5 }""",
        """{ "stopAllHotkey": "F12" }""",
        """{ "stopAllHotkey": { "modifiers": "banana", "key": "F12" } }""",
        """{ "stopAllHotkey": { "modifiers": 3, "key": "F12" } }""",
    ];

    // ---- Normal loading ----------------------------------------------------------------------------------------

    [Fact]
    public async Task A_missing_file_gives_default_settings_with_no_warning_and_no_backup()
    {
        using var dir = new TempDirectory();
        var store = new SettingsStore(dir.FilePath("settings.json"));

        var result = await store.LoadAsync(Ct);

        Assert.Equal(new AppSettings(), result.Settings);
        Assert.Null(result.Warning);
        Assert.Empty(Directory.GetFiles(dir.DirectoryPath));
    }

    [Fact]
    public async Task A_missing_folder_gives_default_settings_with_no_warning()
    {
        using var dir = new TempDirectory();
        var store = new SettingsStore(Path.Combine(dir.DirectoryPath, "not", "there", "settings.json"));

        var result = await store.LoadAsync(Ct);

        Assert.Equal(new AppSettings(), result.Settings);
        Assert.Null(result.Warning);
    }

    [Fact]
    public async Task Round_trip_preserves_every_field_with_no_warning()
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
        var result = await store.LoadAsync(Ct);

        Assert.Equal(original, result.Settings);
        Assert.Null(result.Warning);
        Assert.False(File.Exists(store.BackupPath));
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

    [Fact]
    public async Task Blank_strings_become_null_without_a_warning()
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

        var result = await new SettingsStore(path).LoadAsync(Ct);

        Assert.Equal(new AppSettings(), result.Settings);
        Assert.Null(result.Warning);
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

        var result = await new SettingsStore(path).LoadAsync(Ct);

        Assert.Null(result.Warning);
        Assert.Equal("c", result.Settings.CableDeviceId);
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.Ctrl, string.Empty), result.Settings.StopAllHotkey);
    }

    [Fact]
    public async Task A_stored_stop_all_hotkey_that_breaks_the_rules_is_kept()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, """{ "stopAllHotkey": { "modifiers": "none", "key": "Space" } }""", Ct);

        var result = await new SettingsStore(path).LoadAsync(Ct);

        Assert.Null(result.Warning);
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.None, "Space"), result.Settings.StopAllHotkey);
        Assert.False(HotkeyRules.Validate(result.Settings.StopAllHotkey!).IsValid);
    }

    [Fact]
    public async Task A_file_with_a_byte_order_mark_loads()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, """{ "cableDeviceId": "c" }""", new UTF8Encoding(true), Ct);

        var result = await new SettingsStore(path).LoadAsync(Ct);

        Assert.Equal("c", result.Settings.CableDeviceId);
        Assert.Null(result.Warning);
    }

    // ---- Damaged files: backup + defaults + warning ------------------------------------------------------------

    [Theory]
    [MemberData(nameof(DamagedContents))]
    public async Task A_damaged_file_is_backed_up_byte_for_byte_and_defaults_are_returned_with_a_warning(string contents)
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, contents, Ct);
        var damagedBytes = await File.ReadAllBytesAsync(path, Ct);
        var store = new SettingsStore(path);

        var result = await store.LoadAsync(Ct);

        Assert.Equal(new AppSettings(), result.Settings);
        Assert.Equal(dir.FilePath("settings.json.bak"), store.BackupPath);
        Assert.Equal(damagedBytes, await File.ReadAllBytesAsync(store.BackupPath, Ct));

        Assert.NotNull(result.Warning);
        Assert.Contains("damaged", result.Warning, StringComparison.Ordinal);
        Assert.Contains("default settings", result.Warning, StringComparison.Ordinal);
        Assert.Contains("settings.json.bak", result.Warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_backup_is_made_before_anything_can_overwrite_the_damaged_file()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, "precious but broken", Ct);
        var store = new SettingsStore(path);

        // Load (backs up), then save new settings (replaces the damaged file).
        var result = await store.LoadAsync(Ct);
        await store.SaveAsync(result.Settings with { CableDeviceId = "c" }, Ct);

        Assert.Equal("precious but broken", await File.ReadAllTextAsync(store.BackupPath, Ct));
        var reloaded = await store.LoadAsync(Ct);
        Assert.Equal("c", reloaded.Settings.CableDeviceId);
        Assert.Null(reloaded.Warning);
    }

    [Fact]
    public async Task A_second_damaged_file_replaces_the_earlier_backup()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        var store = new SettingsStore(path);

        await File.WriteAllTextAsync(path, "first damage", Ct);
        await store.LoadAsync(Ct);
        await File.WriteAllTextAsync(path, "second damage", Ct);
        var result = await store.LoadAsync(Ct);

        Assert.Equal("second damage", await File.ReadAllTextAsync(store.BackupPath, Ct));
        Assert.Contains("settings.json.bak", result.Warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Loading_a_damaged_file_twice_keeps_the_same_backup_and_warns_both_times()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, "not json", Ct);
        var store = new SettingsStore(path);

        var first = await store.LoadAsync(Ct);
        var second = await store.LoadAsync(Ct);

        Assert.NotNull(first.Warning);
        Assert.NotNull(second.Warning);
        Assert.Equal("not json", await File.ReadAllTextAsync(store.BackupPath, Ct));
        Assert.Equal("not json", await File.ReadAllTextAsync(path, Ct)); // untouched until a save replaces it
    }

    [Fact]
    public async Task A_valid_file_never_touches_an_existing_backup()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        var store = new SettingsStore(path);
        await File.WriteAllTextAsync(store.BackupPath, "old backup", Ct);
        await store.SaveAsync(new AppSettings { CableDeviceId = "c" }, Ct);

        var result = await store.LoadAsync(Ct);

        Assert.Null(result.Warning);
        Assert.Equal("old backup", await File.ReadAllTextAsync(store.BackupPath, Ct));
    }

    [Fact]
    public async Task If_the_backup_cannot_be_written_defaults_and_a_warning_still_come_back_and_the_damaged_file_is_untouched()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, "not json", Ct);
        var store = new SettingsStore(path);
        Directory.CreateDirectory(store.BackupPath); // a folder where the backup file should go

        var result = await store.LoadAsync(Ct);

        Assert.Equal(new AppSettings(), result.Settings);
        Assert.NotNull(result.Warning);
        Assert.Contains("damaged", result.Warning, StringComparison.Ordinal);
        Assert.Contains("could not be backed up", result.Warning, StringComparison.Ordinal);
        Assert.Equal("not json", await File.ReadAllTextAsync(path, Ct));
    }

    // ---- Empty files: warning, but nothing worth backing up ----------------------------------------------------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\r\n\t  \r\n")]
    public async Task An_empty_file_gives_defaults_and_a_warning_but_no_backup(string contents)
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        await File.WriteAllTextAsync(path, contents, Ct);
        var store = new SettingsStore(path);

        var result = await store.LoadAsync(Ct);

        Assert.Equal(new AppSettings(), result.Settings);
        Assert.NotNull(result.Warning);
        Assert.Contains("empty", result.Warning, StringComparison.Ordinal);
        Assert.Contains("default settings", result.Warning, StringComparison.Ordinal);
        Assert.False(File.Exists(store.BackupPath));
    }

    [Fact]
    public async Task An_empty_file_does_not_overwrite_an_earlier_good_backup()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("settings.json");
        var store = new SettingsStore(path);
        await File.WriteAllTextAsync(store.BackupPath, "earlier backup worth keeping", Ct);
        await File.WriteAllTextAsync(path, string.Empty, Ct);

        await store.LoadAsync(Ct);

        Assert.Equal("earlier backup worth keeping", await File.ReadAllTextAsync(store.BackupPath, Ct));
    }

    // ---- Paths -------------------------------------------------------------------------------------------------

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
    public void The_backup_path_is_the_settings_path_plus_bak()
    {
        Assert.Equal(@"C:\x\settings.json.bak", new SettingsStore(@"C:\x\settings.json").BackupPath);
    }

    [Fact]
    public void A_blank_path_is_rejected()
    {
        Assert.ThrowsAny<ArgumentException>(() => new SettingsStore(" "));
    }
}
