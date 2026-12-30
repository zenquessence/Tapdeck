using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;
using Tapdeck.App.ViewModels;
using Tapdeck.Audio;
using Tapdeck.Audio.Clips;
using Tapdeck.Core.Hotkeys;
using Tapdeck.Core.Profiles;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Tests.Controls;

/// <summary>
/// Draws the real window with a sample board. Set TAPDECK_SNAPSHOT_DIR to keep the pictures. CI does, and attaches them to the
/// run, so a change to the look can be seen without building the app.
/// </summary>
public class WindowSnapshotTests
{
    private static SoundEntry Sound(string name, TileColor color = TileColor.None, PlaybackMode mode = PlaybackMode.Overlap, string? key = null) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        FilePath = $@"C:\Sounds\{name}.wav",
        Color = color,
        Mode = mode,
        Hotkey = key is null ? null : new HotkeyGesture(HotkeyModifiers.Ctrl, key),
    };

    private static async Task<MainViewModel> SampleBoardAsync()
    {
        var engine = new FakeAudioEngine
        {
            LoadResult = (id, path) => path!.Contains("Old jingle", StringComparison.Ordinal)
                ? ClipLoadResult.Failed(ClipLoadFailure.FileNotFound, "The file was not found.")
                : ClipLoadResult.Success(new PreloadedClip(id, path, new float[4])),
        };
        engine.Devices.Add(new AudioDeviceInfo("M", "Speakers (Realtek Audio)"));
        engine.Devices.Add(new AudioDeviceInfo("C", "CABLE Input (VB-Audio)"));
        var settings = new AppSettings { MonitorDeviceId = "M", CableDeviceId = "C", MonitorVolumePercent = 80, CableVolumePercent = 100 };
        var profile = new Profile
        {
            Sounds =
            [
                Sound("Air horn", TileColor.Red, key: "F1"),
                Sound("Rain", TileColor.Blue, PlaybackMode.Loop, "F2"),
                Sound("Drum roll", TileColor.Orange, key: "F3"),
                Sound("Crickets", TileColor.Green, key: "F4"),
                Sound("Applause", TileColor.Yellow),
                Sound("Lofi background", TileColor.Purple, PlaybackMode.Loop),
                Sound("Door bell", TileColor.Teal),
                Sound("Laugh track", TileColor.Pink),
                Sound("Old jingle"),
                Sound("Whoosh"),
            ],
        };
        var viewModel = new MainViewModel(
            new StartupState(settings, profile, @"C:\Sounds\Stream.json", Notice: null),
            engine,
            new SettingsSession(new FakeSettingsStore(), settings),
            new ImmediateDispatcher(),
            new ManualTimeProvider());
        await viewModel.InitializeAsync(TestContext.Current.CancellationToken);
        return viewModel;
    }

    private static HashSet<int> Draw(MainViewModel viewModel, string name, int width = 760, int height = 480) => UiThread.Run(() =>
    {
        const int scale = 2;
        var window = new MainWindow { DataContext = viewModel };
        var content = (FrameworkElement)window.Content;
        window.Content = null; // so it can sit on a background of its own

        // Outside its window the content loses what it inherited from it, so hand that over.
        var root = new Border { Child = content, Background = window.Background, DataContext = viewModel, UseLayoutRounding = true };
        TextBlock.SetForeground(root, window.Foreground);
        TextBlock.SetFontFamily(root, window.FontFamily);
        TextBlock.SetFontSize(root, window.FontSize);
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();

        var bitmap = new RenderTargetBitmap(width * scale, height * scale, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(root);

        if (Environment.GetEnvironmentVariable("TAPDECK_SNAPSHOT_DIR") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(folder, name + ".png"));
            encoder.Save(file);
        }

        var pixels = new int[bitmap.PixelWidth * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        return pixels.ToHashSet();
    });

    [Fact]
    public async Task The_board_the_edit_panel_and_the_search_can_be_drawn()
    {
        var viewModel = await SampleBoardAsync();
        viewModel.Sounds[1].TriggerCommand.Execute(null); // Rain is looping
        Assert.True(Draw(viewModel, "board").Count > 100, "The board came out blank.");

        viewModel.SelectSoundCommand.Execute(viewModel.Sounds[1]);
        Assert.True(Draw(viewModel, "edit-panel", height: 620).Count > 100, "The edit panel came out blank.");
        viewModel.CloseEditCommand.Execute(null);

        viewModel.FilterText = "ra";
        Draw(viewModel, "search");
        Draw(viewModel, "search-narrow", 600, 400);

        viewModel.FilterText = "piano";
        Draw(viewModel, "search-no-match");
    }
}
