using Tapdeck.Core.Hotkeys;

namespace Tapdeck.Core.Profiles;

/// <summary>
/// Repairs the parts of a freshly parsed profile that a hand-edited or older file can get wrong, so the rest of the
/// app can rely on non-null names, unique ids and in-range volumes. It never drops a hotkey, even an invalid one.
/// </summary>
internal static class ProfileNormalizer
{
    private const string FallbackName = "Untitled sound";

    public static Profile Normalize(Profile profile)
    {
        var seenIds = new HashSet<Guid>();
        var sounds = new List<SoundEntry>();

        // JSON can hold nulls where the model says non-null, so guard the list and its elements.
        foreach (var entry in profile.Sounds ?? [])
        {
            if (entry is null)
            {
                continue;
            }

            sounds.Add(Normalize(entry, seenIds));
        }

        return new Profile { Version = Profile.CurrentVersion, Sounds = sounds };
    }

    private static SoundEntry Normalize(SoundEntry entry, HashSet<Guid> seenIds)
    {
        var id = entry.Id;
        while (id == Guid.Empty || seenIds.Contains(id))
        {
            id = Guid.NewGuid();
        }

        seenIds.Add(id);

        var filePath = entry.FilePath ?? string.Empty;

        var name = entry.Name;
        if (string.IsNullOrWhiteSpace(name))
        {
            name = Path.GetFileNameWithoutExtension(filePath);
            if (string.IsNullOrWhiteSpace(name))
            {
                name = FallbackName;
            }
        }

        return entry with
        {
            Id = id,
            Name = name,
            FilePath = filePath,
            Volume = Math.Clamp(entry.Volume, 0f, 1f),
            Hotkey = NormalizeHotkey(entry.Hotkey),
        };
    }

    internal static HotkeyGesture? NormalizeHotkey(HotkeyGesture? hotkey)
    {
        if (hotkey is null)
        {
            return null;
        }

        // A missing "key" in the JSON arrives as null even though the model says string.
        var key = (hotkey.Key ?? string.Empty).Trim();
        return new HotkeyGesture(hotkey.Modifiers, key);
    }
}
