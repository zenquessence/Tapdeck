using System.Windows;
using Tapdeck.App.Services;
using Tapdeck.App.ViewModels;
using Tapdeck.Audio;
using Tapdeck.Core.Profiles;
using Tapdeck.Core.Settings;

namespace Tapdeck.App;

/// <summary>
/// Application entry point and composition root. Services are wired by hand here as they are added.
/// </summary>
public partial class App : Application
{
    private AudioEngine? _engine;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            var settingsStore = new SettingsStore(SettingsStore.DefaultPath);
            var startup = await new StartupLoader(settingsStore, new ProfileStore()).LoadAsync();

            _engine = new AudioEngine();
            var settings = new SettingsSession(settingsStore, startup.Settings);
            var viewModel = new MainViewModel(startup, _engine, settings, new WpfUiDispatcher(Dispatcher));

            var window = new MainWindow { DataContext = viewModel };
            MainWindow = window;
            window.Show();

            // After the window is up: opening the devices can take a moment and must not hold the window back.
            await viewModel.InitializeAsync();
        }
        catch (Exception ex)
        {
            // StartupLoader and the output selectors handle the expected failures themselves, so reaching here is a bug.
            // Say so rather than leaving a process running with no window.
            MessageBox.Show(
                $"Tapdeck could not start.\n\n{ex.Message}",
                "Tapdeck",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _engine?.Dispose();
        base.OnExit(e);
    }
}
