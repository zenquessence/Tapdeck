using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using Tapdeck.Core.Profiles;

namespace Tapdeck.App.Controls;

/// <summary>Turns a <see cref="TileColor"/> into its brush. <see cref="TileColor.None"/> is transparent.</summary>
public sealed class TileColorToBrushConverter : IValueConverter
{
    private static readonly Dictionary<TileColor, Brush> Brushes = new()
    {
        [TileColor.Red] = Frozen(0xE5, 0x53, 0x4B),
        [TileColor.Orange] = Frozen(0xE8, 0x82, 0x3A),
        [TileColor.Yellow] = Frozen(0xE0, 0xC0, 0x3C),
        [TileColor.Green] = Frozen(0x4F, 0xB8, 0x5F),
        [TileColor.Teal] = Frozen(0x2F, 0xB5, 0xB0),
        [TileColor.Blue] = Frozen(0x4A, 0x90, 0xE2),
        [TileColor.Purple] = Frozen(0x9B, 0x6B, 0xE8),
        [TileColor.Pink] = Frozen(0xE0, 0x62, 0xA8),
    };

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is TileColor color && Brushes.TryGetValue(color, out var brush) ? brush : System.Windows.Media.Brushes.Transparent;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
