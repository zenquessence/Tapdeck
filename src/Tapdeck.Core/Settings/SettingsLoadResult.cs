namespace Tapdeck.Core.Settings;

/// <summary>The outcome of reading the settings file.</summary>
/// <param name="Settings">The settings to use. Defaults when the file was missing or unusable.</param>
/// <param name="Warning">
/// A message for the user when the file existed but could not be used (damaged or empty), saying what happened to it.
/// Null when the file loaded normally or did not exist.
/// </param>
public sealed record SettingsLoadResult(AppSettings Settings, string? Warning = null);
