using System.IO;
using Tapdeck.Core.Profiles;

namespace Tapdeck.App.Services;

/// <summary>
/// The profile the app has open: its file (null while untitled), the profile as last loaded or saved, and whether the board has
/// changed since. The board itself lives in the tiles, so <see cref="Profile"/> is the saved copy, not the live one.
/// Use from the UI thread only.
/// </summary>
public sealed class ProfileSession
{
    public const string UntitledName = "Untitled";

    private string? _path;
    private bool _isDirty;

    public ProfileSession(string? path, Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _path = string.IsNullOrWhiteSpace(path) ? null : path;
        Profile = profile;
    }

    /// <summary>The profile as it was when it was last opened or saved.</summary>
    public Profile Profile { get; private set; }

    /// <summary>The file the profile is saved in, or null for an untitled profile.</summary>
    public string? Path => _path;

    /// <summary>True when something was added, removed or edited since the profile was opened or saved.</summary>
    public bool IsDirty => _isDirty;

    /// <summary>The file name without extension, or "Untitled".</summary>
    public string Name
    {
        get
        {
            if (_path is null)
            {
                return UntitledName;
            }

            var name = System.IO.Path.GetFileNameWithoutExtension(_path);
            return string.IsNullOrWhiteSpace(name) ? UntitledName : name;
        }
    }

    /// <summary>Raised when the path, the name or the dirty flag changes.</summary>
    public event Action? Changed;

    public void MarkDirty()
    {
        if (_isDirty)
        {
            return;
        }

        _isDirty = true;
        Changed?.Invoke();
    }

    /// <summary>The board was written to <paramref name="path"/>. Clears the dirty flag.</summary>
    public void Saved(string path, Profile profile) => Replace(path, profile);

    /// <summary>A profile was opened from <paramref name="path"/>, or a new empty one started (path null). Clears the dirty flag.</summary>
    public void Opened(string? path, Profile profile) => Replace(path, profile);

    private void Replace(string? path, Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _path = string.IsNullOrWhiteSpace(path) ? null : path;
        Profile = profile;
        _isDirty = false;
        Changed?.Invoke();
    }
}
