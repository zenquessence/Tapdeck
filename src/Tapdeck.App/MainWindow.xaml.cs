using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Tapdeck.App.Services;
using Tapdeck.App.ViewModels;

namespace Tapdeck.App;

public partial class MainWindow : Window, IShellWindow
{
    private bool _closeConfirmed;
    private bool _confirmingClose;

    public MainWindow()
    {
        InitializeComponent();

        // The window handle exists from SourceInitialized on, which is the earliest point the title bar can be styled.
        SourceInitialized += (_, _) => DarkTitleBar.Apply(new WindowInteropHelper(this).Handle);
    }

    /// <summary>Decides whether closing and minimizing hide the window to the tray. Set by the app once the tray icon exists.</summary>
    internal TrayShell? Shell { get; set; }

    public void HideToTray() => Hide();

    public void ShowAndActivate()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        // Windows only lets the foreground process take focus. Toggling Topmost brings the window up when a second launch asked for it.
        Topmost = true;
        Topmost = false;
        Activate();
    }

    public void AllowClose() => _closeConfirmed = true;

    /// <summary>Ctrl+F goes to the search box. A hotkey box that is recording handles the key first, so it can still record Ctrl+F.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && SearchBox.IsVisible)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized)
        {
            Shell?.OnMinimized();
        }
    }

    /// <summary>
    /// With unsaved changes the close is put on hold while the view model asks the user. The question can involve saving a file,
    /// which is asynchronous, so the window is closed again once the answer is in.
    /// </summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);

        // With Keep running in tray on, closing only hides the window. Exit from the tray goes through AllowClose instead.
        if (!_closeConfirmed && Shell?.TryHideInsteadOfClose() == true)
        {
            e.Cancel = true;
            return;
        }

        if (_closeConfirmed || DataContext is not MainViewModel { IsDirty: true } viewModel)
        {
            return;
        }

        e.Cancel = true;
        if (_confirmingClose)
        {
            return;
        }

        _confirmingClose = true;
        try
        {
            if (await viewModel.ConfirmCloseAsync())
            {
                _closeConfirmed = true;
                Close();
            }
        }
        finally
        {
            _confirmingClose = false;
        }
    }
}
