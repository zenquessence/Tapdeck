using System.Windows;
using Tapdeck.App.Services;
using Tapdeck.App.ViewModels;
using Tapdeck.Core.Profiles;
using Tapdeck.Core.Settings;

namespace Tapdeck.App;

/// <summary>
/// Application entry point and composition root. Services are wired by hand here as they are added.
/// </summary>
public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            var loader = new StartupLoader(new SettingsStore(SettingsStore.DefaultPath), new ProfileStore());
            var startup = await loader.LoadAsync();

            var window = new MainWindow { DataContext = new MainViewModel(startup) };
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex)
        {
            // StartupLoader handles the expected failures itself, so reaching here is a bug. Say so rather than
            // leaving a process running with no window.
            MessageBox.Show(
                $"Tapdeck could not start.\n\n{ex.Message}",
                "Tapdeck",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
