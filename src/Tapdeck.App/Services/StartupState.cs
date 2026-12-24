using Tapdeck.Core.Profiles;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Services;

/// <summary>What the app starts with: the settings, the profile to show, and where that profile came from.</summary>
/// <param name="Settings">The loaded settings, or defaults.</param>
/// <param name="Profile">The profile to open. Empty when starting untitled.</param>
/// <param name="ProfilePath">The file the profile was loaded from, or null for an untitled profile.</param>
/// <param name="Notice">
/// A message for the user when startup did not go as expected (for example the last profile is missing or damaged).
/// Null when everything loaded normally.
/// </param>
public sealed record StartupState(AppSettings Settings, Profile Profile, string? ProfilePath, string? Notice)
{
    public static StartupState Untitled(AppSettings? settings = null, string? notice = null) =>
        new(settings ?? new AppSettings(), new Profile(), ProfilePath: null, notice);
}
