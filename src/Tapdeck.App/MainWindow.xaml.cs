using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using Tapdeck.App.Services;
using Tapdeck.App.ViewModels;

namespace Tapdeck.App;

public partial class MainWindow : Window
{
    private bool _closeConfirmed;
    private bool _confirmingClose;

    public MainWindow()
    {
        InitializeComponent();

        // The window handle exists from SourceInitialized on, which is the earliest point the title bar can be styled.
        SourceInitialized += (_, _) => DarkTitleBar.Apply(new WindowInteropHelper(this).Handle);
    }

    /// <summary>
    /// With unsaved changes the close is put on hold while the view model asks the user. The question can involve saving a file,
    /// which is asynchronous, so the window is closed again once the answer is in.
    /// </summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);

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
