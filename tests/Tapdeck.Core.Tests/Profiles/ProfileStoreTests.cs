using System.Text;
using System.Text.Json;
using Tapdeck.Core.Hotkeys;
using Tapdeck.Core.Profiles;

namespace Tapdeck.Core.Tests.Profiles;

public class ProfileStoreTests
{
    private readonly ProfileStore _store = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- Round trip --------------------------------------------------------------------------------------------

    [Fact]
    public async Task Round_trip_preserves_every_field()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("board.json");

        var original = new Profile
        {
            Sounds =
            [
                new SoundEntry
                {
                    Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                    Name = "Airhorn",
                    FilePath = @"C:\Sounds\airhorn.mp3",
                    Volume = 0.8f,
                    Mode = PlaybackMode.Restart,
                    Hotkey = new HotkeyGesture(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, "F1"),
                },
                new SoundEntry
                {
                    Id = Guid.Parse("22222222-2222-2222-2222-222222222222"),
                    Name = "Rimshot",
                    FilePath = @"D:\Fx\rim shot.wav",
                    Volume = 0.25f,
                    Mode = PlaybackMode.Overlap,
                    Hotkey = new HotkeyGesture(HotkeyModifiers.None, "NumPad5"),
                },
                new SoundEntry
                {
                    Id = Guid.Parse("33333333-3333-3333-3333-333333333333"),
                    Name = "No hotkey",
                    FilePath = @"E:\a.flac",
                },
            ],
        };

        await _store.SaveAsync(path, original, Ct);
        var loaded = await _store.LoadAsync(path, Ct);

        Assert.Equal(Profile.CurrentVersion, loaded.Version);
        Assert.Equal(original.Sounds, loaded.Sounds);
    }

    [Fact]
    public async Task Round_trip_preserves_paths_with_spaces_and_unicode()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("unicode.json");

        var entry = new SoundEntry
        {
            Id = Guid.NewGuid(),
            Name = "Çà va ✓ 日本語 🔊",
            FilePath = @"C:\Users\Zoë Müller\Music\Café Sounds\ça va ✓ 日本語 🔊.mp3",
        };

        await _store.SaveAsync(path, new Profile { Sounds = [entry] }, Ct);
        var loaded = await _store.LoadAsync(path, Ct);

        Assert.Equal(entry, Assert.Single(loaded.Sounds));
    }

    [Fact]
    public async Task Saved_file_is_indented_camelCase_json_with_readable_accents()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("shape.json");
        var entry = new SoundEntry
        {
            Id = Guid.NewGuid(),
            Name = "Café",
            FilePath = @"C:\Café\a.wav",
            Mode = PlaybackMode.Restart,
            Hotkey = new HotkeyGesture(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, "F1"),
        };

        await _store.SaveAsync(path, new Profile { Sounds = [entry] }, Ct);

        var text = await File.ReadAllTextAsync(path, Ct);
        Assert.Contains("Café", text, StringComparison.Ordinal); // not escaped as \u00E9
        Assert.Contains(Environment.NewLine + "  ", text, StringComparison.Ordinal); // indented

        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("version").GetInt32());

        var sound = root.GetProperty("sounds")[0];
        Assert.Equal("Café", sound.GetProperty("name").GetString());
        Assert.Equal(@"C:\Café\a.wav", sound.GetProperty("filePath").GetString());
        Assert.Equal("restart", sound.GetProperty("mode").GetString());

        var hotkey = sound.GetProperty("hotkey");
        Assert.Equal("F1", hotkey.GetProperty("key").GetString());
        Assert.Equal("alt, ctrl", hotkey.GetProperty("modifiers").GetString());
    }

    [Theory]
    [InlineData(PlaybackMode.Overlap, 1)]
    [InlineData(PlaybackMode.Restart, 1)]
    [InlineData(PlaybackMode.Loop, 2)] // Tapdeck 1.1.0 cannot read "loop", so it must see a newer version instead of a damaged file
    public async Task Save_writes_the_oldest_version_that_can_hold_the_profile(PlaybackMode mode, int expected)
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("version.json");
        var sounds = new[] { new SoundEntry { Id = Guid.NewGuid(), Name = "a" }, new SoundEntry { Id = Guid.NewGuid(), Name = "b", Mode = mode } };

        await _store.SaveAsync(path, new Profile { Version = 99, Sounds = sounds }, Ct);

        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(path, Ct));
        Assert.Equal(expected, doc.RootElement.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Loop_mode_and_color_survive_a_round_trip()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("loop.json");
        var entry = new SoundEntry { Id = Guid.NewGuid(), Name = "Rain", FilePath = @"C:\s\rain.wav", Mode = PlaybackMode.Loop, Color = TileColor.Teal };

        await _store.SaveAsync(path, new Profile { Sounds = [entry] }, Ct);

        Assert.Equal(entry, Assert.Single((await _store.LoadAsync(path, Ct)).Sounds));
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(path, Ct));
        Assert.Equal("teal", doc.RootElement.GetProperty("sounds")[0].GetProperty("color").GetString());
    }

    [Fact]
    public async Task A_sound_saved_before_colors_existed_has_none()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("old.json");
        await File.WriteAllTextAsync(path, """{ "version": 1, "sounds": [ { "name": "A", "mode": "restart" } ] }""", Ct);

        Assert.Equal(TileColor.None, Assert.Single((await _store.LoadAsync(path, Ct)).Sounds).Color);
    }

    [Fact]
    public async Task Save_creates_missing_folders()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.DirectoryPath, "a", "b", "board.json");

        await _store.SaveAsync(path, new Profile(), Ct);

        Assert.True(File.Exists(path));
    }

    // ---- Hand-written JSON -------------------------------------------------------------------------------------

    [Fact]
    public async Task Loads_hand_written_json_with_comments_trailing_commas_and_mixed_case_text()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("hand.json");
        await File.WriteAllTextAsync(path, """
            {
              // my board
              "version": 1,
              "sounds": [
                {
                  "id": "11111111-1111-1111-1111-111111111111",
                  "name": "Airhorn",
                  "filePath": "C:\\Sounds\\airhorn.mp3",
                  "volume": 0.8,
                  "mode": "Restart",
                  "hotkey": { "modifiers": "Ctrl, Alt", "key": "F1" },
                },
                { "name": "Rimshot", "filePath": "D:\\Fx\\rim shot.wav" }
              ],
            }
            """, Ct);

        var profile = await _store.LoadAsync(path, Ct);

        Assert.Equal(2, profile.Sounds.Count);

        var airhorn = profile.Sounds[0];
        Assert.Equal(Guid.Parse("11111111-1111-1111-1111-111111111111"), airhorn.Id);
        Assert.Equal("Airhorn", airhorn.Name);
        Assert.Equal(@"C:\Sounds\airhorn.mp3", airhorn.FilePath);
        Assert.Equal(0.8f, airhorn.Volume);
        Assert.Equal(PlaybackMode.Restart, airhorn.Mode);
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, "F1"), airhorn.Hotkey);

        var rimshot = profile.Sounds[1];
        Assert.NotEqual(Guid.Empty, rimshot.Id);
        Assert.Equal("Rimshot", rimshot.Name);
        Assert.Equal(@"D:\Fx\rim shot.wav", rimshot.FilePath);
        Assert.Equal(1f, rimshot.Volume);
        Assert.Equal(PlaybackMode.Overlap, rimshot.Mode);
        Assert.Null(rimshot.Hotkey);
    }

    [Fact]
    public async Task Loads_a_file_that_starts_with_a_utf8_byte_order_mark()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("bom.json");
        var json = """{ "sounds": [ { "name": "A", "filePath": "C:\\a.wav" } ] }""";
        await File.WriteAllBytesAsync(path, [.. new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble(), .. Encoding.UTF8.GetBytes(json)], Ct);

        var profile = await _store.LoadAsync(path, Ct);

        Assert.Equal("A", Assert.Single(profile.Sounds).Name);
    }

    [Fact]
    public async Task Unknown_fields_are_ignored()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("extra.json");
        await File.WriteAllTextAsync(path, """
            {
              "version": 1,
              "futureThing": { "a": [1, 2, 3] },
              "sounds": [
                { "name": "A", "filePath": "C:\\a.wav", "color": "red", "tags": ["x"], "hotkey": { "key": "F2", "modifiers": "none", "repeat": true } }
              ]
            }
            """, Ct);

        var profile = await _store.LoadAsync(path, Ct);

        var sound = Assert.Single(profile.Sounds);
        Assert.Equal("A", sound.Name);
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.None, "F2"), sound.Hotkey);
    }

    [Fact]
    public async Task Missing_version_is_read_as_the_current_version()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("noversion.json");
        await File.WriteAllTextAsync(path, """{ "sounds": [] }""", Ct);

        var profile = await _store.LoadAsync(path, Ct);

        Assert.Equal(Profile.CurrentVersion, profile.Version);
        Assert.Empty(profile.Sounds);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "sounds": null }""")]
    [InlineData("""{ "sounds": [] }""")]
    public async Task A_profile_with_no_sounds_loads_as_empty(string json)
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("empty.json");
        await File.WriteAllTextAsync(path, json, Ct);

        var profile = await _store.LoadAsync(path, Ct);

        Assert.Empty(profile.Sounds);
    }

    // ---- Repairs on load ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData("3.5", 1f)]
    [InlineData("1", 1f)]
    [InlineData("0.5", 0.5f)]
    [InlineData("0", 0f)]
    [InlineData("-2", 0f)]
    [InlineData("-0.0001", 0f)]
    public async Task Volume_is_clamped_to_zero_through_one(string volumeJson, float expected)
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("volume.json");
        await File.WriteAllTextAsync(path, $$"""{ "sounds": [ { "name": "A", "filePath": "C:\\a.wav", "volume": {{volumeJson}} } ] }""", Ct);

        var profile = await _store.LoadAsync(path, Ct);

        Assert.Equal(expected, Assert.Single(profile.Sounds).Volume);
    }

    [Fact]
    public async Task Missing_or_duplicate_ids_are_replaced_with_unique_ids_and_valid_ids_are_kept()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("ids.json");
        const string kept = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
        await File.WriteAllTextAsync(path, $$"""
            {
              "sounds": [
                { "id": "{{kept}}", "name": "first", "filePath": "C:\\1.wav" },
                { "id": "{{kept}}", "name": "duplicate", "filePath": "C:\\2.wav" },
                { "name": "no id", "filePath": "C:\\3.wav" },
                { "id": "00000000-0000-0000-0000-000000000000", "name": "empty id", "filePath": "C:\\4.wav" }
              ]
            }
            """, Ct);

        var profile = await _store.LoadAsync(path, Ct);

        Assert.Equal(4, profile.Sounds.Count);
        Assert.Equal(Guid.Parse(kept), profile.Sounds[0].Id);
        Assert.Equal(4, profile.Sounds.Select(s => s.Id).Distinct().Count());
        Assert.DoesNotContain(profile.Sounds, s => s.Id == Guid.Empty);
    }

    [Theory]
    [InlineData("""{ "filePath": "C:\\Sounds\\Air Horn.mp3" }""", "Air Horn")]
    [InlineData("""{ "name": "", "filePath": "C:\\Sounds\\clap.wav" }""", "clap")]
    [InlineData("""{ "name": "   ", "filePath": "C:\\Sounds\\clap.wav" }""", "clap")]
    [InlineData("""{ "name": null, "filePath": "C:\\Sounds\\clap.wav" }""", "clap")]
    [InlineData("""{ "name": "Mine", "filePath": "C:\\Sounds\\clap.wav" }""", "Mine")]
    [InlineData("""{ }""", "Untitled sound")]
    public async Task A_blank_name_defaults_to_the_file_name_without_extension(string soundJson, string expectedName)
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("names.json");
        await File.WriteAllTextAsync(path, $$"""{ "sounds": [ {{soundJson}} ] }""", Ct);

        var profile = await _store.LoadAsync(path, Ct);

        var sound = Assert.Single(profile.Sounds);
        Assert.Equal(expectedName, sound.Name);
        Assert.NotNull(sound.FilePath);
    }

    [Fact]
    public async Task Null_entries_in_the_sound_list_are_skipped()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("nulls.json");
        await File.WriteAllTextAsync(path, """{ "sounds": [ null, { "name": "A", "filePath": "C:\\a.wav" }, null ] }""", Ct);

        var profile = await _store.LoadAsync(path, Ct);

        Assert.Equal("A", Assert.Single(profile.Sounds).Name);
    }

    // ---- Invalid hotkeys are kept ------------------------------------------------------------------------------

    [Fact]
    public async Task A_stored_hotkey_that_breaks_the_rules_is_kept_and_survives_a_save()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("badhotkey.json");
        await File.WriteAllTextAsync(path, """
            { "sounds": [ { "name": "A", "filePath": "C:\\a.wav", "hotkey": { "modifiers": "none", "key": "A" } } ] }
            """, Ct);

        var loaded = await _store.LoadAsync(path, Ct);

        var hotkey = Assert.Single(loaded.Sounds).Hotkey;
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.None, "A"), hotkey);
        Assert.False(HotkeyRules.Validate(hotkey!).IsValid);

        // Saving must not silently delete it.
        var resavedPath = dir.FilePath("resaved.json");
        await _store.SaveAsync(resavedPath, loaded, Ct);
        var reloaded = await _store.LoadAsync(resavedPath, Ct);
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.None, "A"), Assert.Single(reloaded.Sounds).Hotkey);
    }

    [Fact]
    public async Task A_hotkey_with_no_key_is_kept_with_an_empty_key()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("nokey.json");
        await File.WriteAllTextAsync(path, """
            { "sounds": [ { "name": "A", "filePath": "C:\\a.wav", "hotkey": { "modifiers": "ctrl" } } ] }
            """, Ct);

        var loaded = await _store.LoadAsync(path, Ct);

        var hotkey = Assert.Single(loaded.Sounds).Hotkey;
        Assert.NotNull(hotkey);
        Assert.Equal(HotkeyModifiers.Ctrl, hotkey.Modifiers);
        Assert.Equal(string.Empty, hotkey.Key);
        Assert.False(HotkeyRules.Validate(hotkey).IsValid);
    }

    // ---- Version -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(3)]
    [InlineData(99)]
    public async Task A_newer_version_is_rejected_with_a_clear_message(int version)
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("newer.json");
        await File.WriteAllTextAsync(path, $$"""{ "version": {{version}}, "sounds": [] }""", Ct);

        var ex = await Assert.ThrowsAsync<ProfileFormatException>(() => _store.LoadAsync(path, Ct));

        Assert.Equal(ProfileFormatError.NewerVersion, ex.Error);
        Assert.Equal(path, ex.FilePath);
        Assert.Contains("newer version of Tapdeck", ex.Message, StringComparison.Ordinal);
        Assert.Contains("newer.json", ex.Message, StringComparison.Ordinal);
        Assert.Contains(version.ToString(), ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task A_version_below_one_is_corrupt(int version)
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("zero.json");
        await File.WriteAllTextAsync(path, $$"""{ "version": {{version}}, "sounds": [] }""", Ct);

        var ex = await Assert.ThrowsAsync<ProfileFormatException>(() => _store.LoadAsync(path, Ct));

        Assert.Equal(ProfileFormatError.Corrupt, ex.Error);
    }

    // ---- Corrupt files -----------------------------------------------------------------------------------------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json at all")]
    [InlineData("{")]
    [InlineData("""{ "sounds": [ { "name": "A" """)]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("42")]
    [InlineData("""{ "sounds": "oops" }""")]
    [InlineData("""{ "sounds": { "a": 1 } }""")]
    [InlineData("""{ "version": "one", "sounds": [] }""")]
    [InlineData("""{ "sounds": [ { "mode": "shuffle" } ] }""")]
    [InlineData("""{ "sounds": [ { "color": "beige" } ] }""")]
    [InlineData("""{ "sounds": [ { "mode": 1 } ] }""")]
    [InlineData("""{ "sounds": [ { "volume": "loud" } ] }""")]
    [InlineData("""{ "sounds": [ { "id": "not-a-guid" } ] }""")]
    [InlineData("""{ "sounds": [ { "hotkey": { "modifiers": "banana", "key": "F1" } } ] }""")]
    [InlineData("""{ "sounds": [ { "hotkey": { "modifiers": 3, "key": "F1" } } ] }""")]
    [InlineData("""{ "sounds": [ { "hotkey": "F1" } ] }""")]
    public async Task A_corrupt_file_throws_one_clear_exception_type(string contents)
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("corrupt.json");
        await File.WriteAllTextAsync(path, contents, Ct);

        var ex = await Assert.ThrowsAsync<ProfileFormatException>(() => _store.LoadAsync(path, Ct));

        Assert.Equal(ProfileFormatError.Corrupt, ex.Error);
        Assert.Equal(path, ex.FilePath);
        Assert.Contains("corrupt.json", ex.Message, StringComparison.Ordinal);
        Assert.Contains("isn't a valid Tapdeck profile", ex.Message, StringComparison.Ordinal);

        // The message is for the user: no .NET type names or serializer wording.
        Assert.DoesNotContain("Tapdeck.Core", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("System.", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("could not be converted", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("LineNumber", ex.Message, StringComparison.Ordinal);

        // The technical detail stays available to a debugger or a log. The one input with no inner exception is
        // the literal "null": valid JSON that simply holds no profile.
        if (contents == "null")
        {
            Assert.Null(ex.InnerException);
        }
        else
        {
            Assert.IsType<JsonException>(ex.InnerException, exactMatch: false);
        }
    }

    [Fact]
    public async Task A_corrupt_value_is_located_by_path_and_line_in_the_message()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("where.json");
        await File.WriteAllTextAsync(path, """
            {
              "sounds": [
                { "name": "ok" },
                { "mode": "shuffle" }
              ]
            }
            """, Ct);

        var ex = await Assert.ThrowsAsync<ProfileFormatException>(() => _store.LoadAsync(path, Ct));

        Assert.Equal("'where.json' isn't a valid Tapdeck profile. Problem at sounds[1].mode (line 4).", ex.Message);
    }

    [Fact]
    public async Task A_syntax_error_is_located_by_line()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("syntax.json");
        await File.WriteAllTextAsync(path, "{\n  \"sounds\": [\n    { \"name\": \n", Ct);

        var ex = await Assert.ThrowsAsync<ProfileFormatException>(() => _store.LoadAsync(path, Ct));

        Assert.Contains("line ", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Tapdeck.Core", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_holds_no_profile_says_so()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("null.json");
        await File.WriteAllTextAsync(path, "null", Ct);

        var ex = await Assert.ThrowsAsync<ProfileFormatException>(() => _store.LoadAsync(path, Ct));

        Assert.Equal("'null.json' isn't a valid Tapdeck profile. The file does not contain a profile.", ex.Message);
    }

    // ---- Missing file / bad arguments --------------------------------------------------------------------------

    [Fact]
    public async Task A_missing_file_throws_FileNotFoundException_not_a_format_error()
    {
        using var dir = new TempDirectory();

        await Assert.ThrowsAsync<FileNotFoundException>(() => _store.LoadAsync(dir.FilePath("nope.json"), Ct));
    }

    [Fact]
    public async Task A_missing_folder_throws_DirectoryNotFoundException()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.DirectoryPath, "no-such-folder", "x.json");

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => _store.LoadAsync(path, Ct));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Blank_paths_are_rejected(string path)
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => _store.LoadAsync(path, Ct));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => _store.SaveAsync(path, new Profile(), Ct));
    }

    // ---- Atomic writes -----------------------------------------------------------------------------------------

    [Fact]
    public async Task A_successful_save_leaves_no_temp_files()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("board.json");

        await _store.SaveAsync(path, new Profile(), Ct);
        await _store.SaveAsync(path, new Profile { Sounds = [new SoundEntry { Id = Guid.NewGuid(), Name = "A" }] }, Ct);

        Assert.Equal([path], Directory.GetFiles(dir.DirectoryPath));
    }

    [Fact]
    public async Task Saving_over_an_existing_file_replaces_its_contents()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("board.json");
        await _store.SaveAsync(path, new Profile { Sounds = [new SoundEntry { Id = Guid.NewGuid(), Name = "old" }] }, Ct);

        await _store.SaveAsync(path, new Profile { Sounds = [new SoundEntry { Id = Guid.NewGuid(), Name = "new" }] }, Ct);

        var loaded = await _store.LoadAsync(path, Ct);
        Assert.Equal("new", Assert.Single(loaded.Sounds).Name);
    }

    [Fact]
    public async Task A_failed_replace_leaves_the_original_file_intact_and_no_temp_file()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("board.json");
        await _store.SaveAsync(path, new Profile { Sounds = [new SoundEntry { Id = Guid.NewGuid(), Name = "original" }] }, Ct);
        var originalBytes = await File.ReadAllBytesAsync(path, Ct);

        // Holding the target open with no sharing makes the final replace step fail.
        await using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await Assert.ThrowsAnyAsync<IOException>(() => _store.SaveAsync(
                path,
                new Profile { Sounds = [new SoundEntry { Id = Guid.NewGuid(), Name = "replacement" }] },
                Ct));
        }

        Assert.Equal(originalBytes, await File.ReadAllBytesAsync(path, Ct));
        Assert.Equal([path], Directory.GetFiles(dir.DirectoryPath));
    }

    [Fact]
    public async Task A_failed_move_to_a_new_path_leaves_no_temp_file()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("board.json");
        Directory.CreateDirectory(path); // a folder where the file should go

        await Assert.ThrowsAnyAsync<IOException>(() => _store.SaveAsync(path, new Profile(), Ct));

        Assert.Empty(Directory.GetFiles(dir.DirectoryPath));
    }

    [Fact]
    public async Task A_serialization_failure_does_not_touch_the_existing_file()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("board.json");
        await _store.SaveAsync(path, new Profile { Sounds = [new SoundEntry { Id = Guid.NewGuid(), Name = "original" }] }, Ct);
        var originalBytes = await File.ReadAllBytesAsync(path, Ct);

        // JSON cannot represent NaN, so serializing this profile throws before any file is written.
        var bad = new Profile { Sounds = [new SoundEntry { Id = Guid.NewGuid(), Name = "bad", Volume = float.NaN }] };
        await Assert.ThrowsAnyAsync<Exception>(() => _store.SaveAsync(path, bad, Ct));

        Assert.Equal(originalBytes, await File.ReadAllBytesAsync(path, Ct));
        Assert.Equal([path], Directory.GetFiles(dir.DirectoryPath));
    }
}
