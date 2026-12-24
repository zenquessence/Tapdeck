using System.Windows;
using Tapdeck.App.ViewModels;

namespace Tapdeck.App;

/// <summary>
/// Application entry point and composition root. Services are wired by hand here as they are added.
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var window = new MainWindow { DataContext = new MainViewModel() };
        MainWindow = window;
        window.Show();
    }
}
