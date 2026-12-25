namespace Tapdeck.Audio.Output;

/// <summary>
/// The buffer length and MMCSS task that <see cref="WasapiOutputPlayer"/> asks NAudio for. A null value means the option is
/// not requested, so NAudio's own default applies.
/// </summary>
/// <param name="LatencyMilliseconds">The shared-mode buffer length, or null for NAudio's default.</param>
/// <param name="MmcssTaskName">The MMCSS task for the audio thread, or null for no MMCSS elevation.</param>
internal sealed record WasapiPlayerSettings(int? LatencyMilliseconds, string? MmcssTaskName)
{
    /// <summary>The shared-mode buffer length, in milliseconds, of the low-delay settings.</summary>
    public const int LowDelayLatencyMilliseconds = 30;

    /// <summary>The MMCSS task name of the low-delay settings.</summary>
    public const string LowDelayMmcssTaskName = "Pro Audio";

    /// <summary>
    /// The settings an output with the given role is built with. The monitor keeps the low-delay settings. The cable gets
    /// NAudio's stock settings (no buffer length, no MMCSS), because the low-delay settings made it crackle.
    /// </summary>
    public static WasapiPlayerSettings For(OutputRole role) => role switch
    {
        OutputRole.Monitor => new WasapiPlayerSettings(LowDelayLatencyMilliseconds, LowDelayMmcssTaskName),
        OutputRole.Cable => new WasapiPlayerSettings(null, null),
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
    };
}
