using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace Tapdeck.Core.Persistence;

/// <summary>JSON settings shared by the profile and settings files.</summary>
internal static class TapdeckJson
{
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,

        // Keep non-ASCII characters (accents, CJK) readable in paths instead of writing \uXXXX escapes.
        // The files are never embedded in HTML, so the default HTML-safe escaping is not needed.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),

        // Be forgiving of hand edits.
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,

        // Enums are written as camelCase text ("restart", "ctrl, alt"). Reading ignores case. Numbers are refused,
        // so a typo like "mode": 7 is reported instead of becoming an undefined enum value.
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>Strips a leading UTF-8 byte order mark, which Windows editors and PowerShell often write.</summary>
    public static ReadOnlySpan<byte> SkipBom(ReadOnlySpan<byte> utf8) =>
        utf8.StartsWith(Utf8Bom) ? utf8[Utf8Bom.Length..] : utf8;
}
