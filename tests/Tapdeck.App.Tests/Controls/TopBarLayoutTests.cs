using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Tapdeck.App.Controls;
using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;
using Tapdeck.App.ViewModels;
using Tapdeck.Audio;
using Tapdeck.Core.Hotkeys;
using Tapdeck.Core.Profiles;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Tests.Controls;

/// <summary>
/// The top bar laid out inside the real window at its smallest and larger sizes, with device names far longer than the columns.
/// Everything must stay inside the window: nothing pushed out to the right, nothing wider than its column.
/// </summary>
public class TopBarLayoutTests
{
    private const string LongMonitor = "Speakers (Realtek(R) High Definition Audio Device With An Extremely Long Driver Name 1234567890)";
    private const string LongCable = "CABLE Input (VB-Audio Virtual Cable) - Second Instance With Another Very Long Marketing Name Appended";

    private sealed record Bounds(bool PercentClipped, Rect Window, Rect Monitor, Rect Cable, Rect MonitorPercent, Rect CablePercent, Rect StopAllKey, Rect StopAll, Rect Profile);

    private static async Task<(MainViewModel ViewModel, FakeAudioEngine Engine)> CreateViewModelAsync()
    {
        var engine = new FakeAudioEngine();
        engine.Devices.Add(new AudioDeviceInfo("M", LongMonitor));
        engine.Devices.Add(new AudioDeviceInfo("C", LongCable));
        engine.Devices.Add(new AudioDeviceInfo("S", "Short"));
        var settings = new AppSettings
        {
            MonitorDeviceId = "M",
            MonitorDeviceName = LongMonitor,
            CableDeviceId = "C",
            CableDeviceName = LongCable,
            MonitorVolumePercent = 100,
            CableVolumePercent = 100,
        };
        var state = new StartupState(
            settings with { StopAllHotkey = new HotkeyGesture(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Win, "Numpad Multiply") },
            new Profile(),
            @"C:\Users\Someone\Documents\A profile with an extremely long name that goes on and on and on.json",
            Notice: null);
        var viewModel = new MainViewModel(
            state,
            engine,
            new SettingsSession(new FakeSettingsStore(), settings),
            new ImmediateDispatcher());
        await viewModel.InitializeAsync(TestContext.Current.CancellationToken);
        return (viewModel, engine);
    }

    private static Bounds Measure(MainWindow window, double width, double height)
    {
        // An unshown window does not lay out its own content, so the content is laid out directly, as the window would at this size.
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();

        var combos = Descendants<ComboBox>(root).ToList();
        var percents = Descendants<TextBlock>(root).Where(t => t.Text.EndsWith('%')).ToList();
        var keyBox = Descendants<HotkeyCaptureBox>(root).First();
        var stopAll = Descendants<Button>(root).First(b => Equals(b.Content, "Stop All"));
        var profile = Descendants<Button>(root).First(b => b.Name == "ProfileButton");

        Rect In(FrameworkElement element) => element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
        return new Bounds(
            percents.Any(IsClipped),
            new Rect(root.RenderSize),
            In(combos[0]),
            In(combos[1]),
            In(percents[0]),
            In(percents[1]),
            In(keyBox),
            In(stopAll),
            In(profile));
    }

    /// <summary>True when the label is narrower than its own text, so part of it is cut off.</summary>
    private static bool IsClipped(TextBlock label)
    {
        var text = new FormattedText(label.Text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch), label.FontSize, Brushes.White, 1.0);
        return label.ActualWidth + 0.5 < text.Width;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var inner in Descendants<T>(child))
            {
                yield return inner;
            }
        }
    }

    private static void AssertInside(Bounds b)
    {
        const double rightPadding = 16;
        var limit = b.Window.Width - rightPadding + 0.5;
        string where = $"window={b.Window.Width}: monitor={b.Monitor}, cable={b.Cable}, key={b.StopAllKey}, cablePercent={b.CablePercent}";

        Assert.True(b.StopAllKey.Right <= limit, $"Stop All key box runs past the right padding. {where}");
        Assert.True(b.Cable.Right <= limit, $"Cable dropdown runs past the right padding. {where}");
        Assert.True(b.CablePercent.Right <= limit, $"Cable percentage runs past the right padding. {where}");
        Assert.True(b.StopAll.Right <= limit, $"Stop All button runs past the right padding. {where}");
        Assert.Equal(130, b.StopAllKey.Width, 0.5);
        Assert.Equal(b.Monitor.Width, b.Cable.Width, 0.5); // equal columns
        Assert.True(b.Monitor.Right <= b.Cable.Left, $"Monitor overlaps Cable. {where}");
        Assert.True(b.Cable.Right <= b.StopAllKey.Left, $"Cable overlaps the Stop All key. {where}");
        Assert.False(b.PercentClipped, $"A percentage label is narrower than its text. {where}");
        Assert.True(b.MonitorPercent.Width >= 20 && b.CablePercent.Width >= 20, $"A percentage label got squeezed. {where}");
    }

    [Theory]
    [InlineData(600, 400)]
    [InlineData(760, 480)]
    [InlineData(1100, 700)]
    [InlineData(1920, 1040)]
    public async Task Long_device_names_stay_inside_the_window(double width, double height)
    {
        var (viewModel, _) = await CreateViewModelAsync();

        var bounds = UiThread.Run(() => Measure(new MainWindow { DataContext = viewModel }, width, height));

        AssertInside(bounds);
    }

    [Fact]
    public async Task Switching_to_a_long_device_name_keeps_everything_inside()
    {
        var (viewModel, _) = await CreateViewModelAsync();

        var bounds = UiThread.Run(() =>
        {
            var window = new MainWindow { DataContext = viewModel };
            Measure(window, 600, 400);
            viewModel.Cable.SelectedChoice = viewModel.Cable.Choices.First(c => c.Id == "S");
            Measure(window, 600, 400);
            viewModel.Cable.SelectedChoice = viewModel.Cable.Choices.First(c => c.Id == "C");
            viewModel.Monitor.SelectedChoice = viewModel.Monitor.Choices.First(c => c.Id == "M");
            return Measure(window, 600, 400);
        });

        AssertInside(bounds);
    }

    [Fact]
    public void No_part_of_the_window_scrolls_sideways_or_gets_unlimited_width()
    {
        var xaml = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Tapdeck.App", "MainWindow.xaml"));

        Assert.DoesNotContain("HorizontalScrollBarVisibility=\"Auto\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("HorizontalScrollBarVisibility=\"Visible\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Infinity", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("SizeToContent", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<WrapPanel", xaml, StringComparison.Ordinal); // the top bar must not wrap
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Tapdeck.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Tapdeck.slnx not found above the test output.");
    }
}