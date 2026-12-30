using System.Windows;
using System.Windows.Controls;

namespace Tapdeck.App.Controls;

/// <summary>
/// Lays children out left to right in rows like a <see cref="WrapPanel"/>, but stretches every child to the same width so each
/// row fills the panel. The number of columns is as many as fit at <see cref="MinItemWidth"/>, so there is never a wide empty gap
/// on the right. A child keeps its own height, and a collapsed child takes no space. The panel needs a finite width (inside a scroll viewer that only scrolls vertically).
/// </summary>
public sealed class EvenWrapPanel : Panel
{
    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(
        nameof(MinItemWidth),
        typeof(double),
        typeof(EvenWrapPanel),
        new FrameworkPropertyMetadata(160d, FrameworkPropertyMetadataOptions.AffectsMeasure),
        value => value is double width && width > 0);

    /// <summary>The narrowest a child may get, margin included. Decides how many columns fit.</summary>
    public double MinItemWidth
    {
        get => (double)GetValue(MinItemWidthProperty);
        set => SetValue(MinItemWidthProperty, value);
    }

    /// <summary>How many columns fit in <paramref name="availableWidth"/>: at least one.</summary>
    public static int ColumnsFor(double availableWidth, double minItemWidth)
    {
        if (double.IsNaN(availableWidth) || double.IsInfinity(availableWidth) || minItemWidth <= 0)
        {
            return 1;
        }

        return Math.Max(1, (int)Math.Floor(availableWidth / minItemWidth));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var columns = ColumnsFor(availableSize.Width, MinItemWidth);
        var itemWidth = ItemWidth(availableSize.Width, columns);
        var rowsHeight = 0d;
        var rowHeight = 0d;
        var column = 0;

        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(itemWidth, double.PositiveInfinity));
            if (child.Visibility == Visibility.Collapsed)
            {
                continue;
            }

            rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
            if (++column == columns)
            {
                rowsHeight += rowHeight;
                rowHeight = 0;
                column = 0;
            }
        }

        var width = double.IsInfinity(availableSize.Width) ? columns * itemWidth : availableSize.Width;
        return new Size(width, rowsHeight + rowHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var columns = ColumnsFor(finalSize.Width, MinItemWidth);
        var itemWidth = ItemWidth(finalSize.Width, columns);
        var y = 0d;
        var rowHeight = 0d;
        var column = 0;

        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed)
            {
                continue;
            }

            child.Arrange(new Rect(column * itemWidth, y, itemWidth, child.DesiredSize.Height));
            rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
            if (++column == columns)
            {
                y += rowHeight;
                rowHeight = 0;
                column = 0;
            }
        }

        return finalSize;
    }

    private double ItemWidth(double availableWidth, int columns) =>
        double.IsInfinity(availableWidth) || double.IsNaN(availableWidth) ? MinItemWidth : availableWidth / columns;
}
