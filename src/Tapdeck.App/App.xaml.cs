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
    private MainViewModel? _viewModel;
    private SingleInstance? _instance;
    private TrayShell? _shell;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _instance = SingleInstance.TryAcquire();
        if (_instance is null)
        {
            // Tapdeck is already running; TryAcquire has asked that copy to show its window.
            Shutdown(0);
            return;
        }

        _instance.ShowRequested += () => Dispatcher.BeginInvoke(() => _shell?.Open());
        SessionEnding += (_, _) => _shell?.OnSessionEnding();

        try
        {
            var settingsStore = new SettingsStore(SettingsStore.DefaultPath);
            var profileStore = new ProfileStore();
            var startup = await new StartupLoader(settingsStore, profileStore).LoadAsync();

            _engine = new AudioEngine();
            var settings = new SettingsSession(settingsStore, startup.Settings);
            _viewModel = new MainViewModel(
                startup,
                _engine,
                settings,
                new WpfUiDispatcher(Dispatcher),
                hotkeys: new HotkeyService(),
                profileStore: profileStore,
                dialogs: new WpfDialogService());
            var viewModel = _viewModel;

            var window = new MainWindow { DataContext = viewModel };
            MainWindow = window;
            window.Show();

            // The tray icon reads the setting live, so toggling Keep running in tray takes effect without a restart.
            _shell = new TrayShell(
                new NativeTrayIcon(),
                window,
                () => viewModel.KeepRunningInTray,
                () => viewModel.IsDirty,
                viewModel.ConfirmCloseAsync,
                () => viewModel.StopAllCommand.Execute(null),
                Shutdown);
            window.Shell = _shell;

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
        _shell?.Dispose(); // removes the tray icon
        _viewModel?.Dispose(); // unregisters the global hotkeys
        _engine?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
