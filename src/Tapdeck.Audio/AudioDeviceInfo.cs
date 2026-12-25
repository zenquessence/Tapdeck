namespace Tapdeck.Audio;

/// <summary>An audio output device that is currently available.</summary>
/// <param name="Id">The endpoint ID Windows uses. Stable across restarts for the same device.</param>
/// <param name="Name">The name shown to the user, such as "CABLE Input (VB-Audio Virtual Cable)".</param>
public sealed record AudioDeviceInfo(string Id, string Name);
