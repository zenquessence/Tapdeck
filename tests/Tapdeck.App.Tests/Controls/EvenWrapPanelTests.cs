using System.Windows;
using System.Windows.Controls;
using Tapdeck.App.Controls;
using Tapdeck.App.Tests.Fakes;

namespace Tapdeck.App.Tests.Controls;

/// <summary>How the sound grid fits tiles into rows: as many columns as fit, stretched to fill the width.</summary>
public class EvenWrapPanelTests
{
    [Theory]
    [InlineData(568, 160, 3)] // 600 px window
    [InlineData(728, 160, 4)] // 760 px window
    [InlineData(1068, 160, 6)] // 1100 px window
    [InlineData(159, 160, 1)] // narrower than one tile still gets a column
    [InlineData(0, 160, 1)]
    [InlineData(double.PositiveInfinity, 160, 1)]
    [InlineData(double.NaN, 160, 1)]
    public void Columns_are_as_many_as_fit_and_never_fewer_than_one(double width, double minItemWidth, int expected)
    {
        Assert.Equal(expected, EvenWrapPanel.ColumnsFor(width, minItemWidth));
    }

    /// <summary>Lays out <paramref name="count"/> tiles 82 high in a panel <paramref name="width"/> wide and returns their rectangles.</summary>
    private static (List<Rect> Slots, Size Desired) Layout(double width, int count)
    {
        List<Rect> slots = [];
        Size desired = default;
        var thread = new Thread(() =>
        {
            var panel = new EvenWrapPanel { MinItemWidth = 160 };
            for (var i = 0; i < count; i++)
            {
                panel.Children.Add(new Border { Height = 82, Margin = new Thickness(5) });
            }

            panel.Measure(new Size(width, double.PositiveInfinity));
            panel.Arrange(new Rect(0, 0, width, panel.DesiredSize.Height));
            desired = panel.DesiredSize;
            foreach (FrameworkElement child in panel.Children)
            {
                var slot = System.Windows.Media.VisualTreeHelper.GetOffset(child);
                slots.Add(new Rect(slot.X - 5, slot.Y - 5, child.ActualWidth + 10, child.ActualHeight + 10));
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return (slots, desired);
    }

    [Theory]
    [InlineData(568, 3)]
    [InlineData(728, 4)]
    [InlineData(1068, 6)]
    public void A_full_row_fills_the_width_with_equal_tiles(double width, int columns)
    {
        var (slots, _) = Layout(width, columns);

        Assert.Equal(columns, slots.Count);
        Assert.All(slots, slot => Assert.Equal(width / columns, slot.Width, 3));
        Assert.Equal(width, slots[^1].Right, 3);
        Assert.All(slots, slot => Assert.Equal(0, slot.Y, 3));
    }

    [Fact]
    public void Tiles_wrap_to_the_next_row_and_keep_their_column_widths()
    {
        var (slots, desired) = Layout(width: 728, count: 6);

        Assert.Equal(182, slots[0].Width, 3);
        Assert.Equal(0, slots[4].X, 3); // fifth tile starts the second row
        Assert.Equal(92, slots[4].Y, 3); // 82 tall plus the 5 px margin above and below
        Assert.Equal(182, slots[5].X, 3);
        Assert.Equal(184, desired.Height, 3); // two rows
    }

    [Fact]
    public void A_short_last_row_keeps_the_same_tile_width_as_the_rows_above()
    {
        var (slots, _) = Layout(width: 728, count: 5);

        Assert.Equal(slots[0].Width, slots[4].Width, 3);
    }

    [Fact]
    public void An_empty_panel_has_no_height()
    {
        var (_, desired) = Layout(width: 728, count: 0);

        Assert.Equal(0, desired.Height);
    }

    [Fact]
    public void A_collapsed_tile_leaves_no_hole()
    {
        var second = UiThread.Run(() =>
        {
            var panel = new EvenWrapPanel { MinItemWidth = 160 };
            panel.Children.Add(new Border { Height = 82, Visibility = Visibility.Collapsed });
            panel.Children.Add(new Border { Height = 82 });
            panel.Measure(new Size(480, double.PositiveInfinity));
            panel.Arrange(new Rect(0, 0, 480, panel.DesiredSize.Height));
            return (Offset: System.Windows.Media.VisualTreeHelper.GetOffset(panel.Children[1]), panel.DesiredSize.Height);
        });

        Assert.Equal(0, second.Offset.X);
        Assert.Equal(82, second.Height);
    }
}
