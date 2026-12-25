namespace Tapdeck.Audio;

public static class AudioConstants
{
    /// <summary>
    /// How long a voice takes to fade to silence when it is stopped early, in milliseconds. A restart (the old play fades
    /// out as the new one starts) and Stop All use this same value, so neither one ends a sound with an audible click.
    /// </summary>
    public const int StopFadeMilliseconds = 5;
}
