using System.Windows;
using Microsoft.Win32;

namespace Tapdeck.App.Services;

/// <summary>What the user chose when asked about unsaved changes.</summary>
public enum UnsavedChoice
{
    Save,
    DontSave,
    Cancel,
}

/// <summary>The dialogs the profile commands need. A seam so view models can be tested without showing any window.</summary>
public interface IDialogService
{
    /// <summary>Asks for a profile file to open. Returns null when the user cancels.</summary>
    string? PickProfileToOpen();

    /// <summary>Asks where to save a profile. Returns null when the user cancels.</summary>
    string? PickProfileToSave(string suggestedName, string? currentPath);

    /// <summary>Asks whether to save the changes to <paramref name="profileName"/> before going on.</summary>
    UnsavedChoice ConfirmUnsaved(string profileName);
}

public sealed class WpfDialogService : IDialogService
{
    private const string Filter = "Tapdeck profile (*.json)|*.json|All files (*.*)|*.*";

    public string? PickProfileToOpen()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open profile",
            Filter = Filter,
            CheckFileExists = true,
        };

        return dialog.ShowDialog(Application.Current?.MainWindow) == true ? dialog.FileName : null;
    }

    public string? PickProfileToSave(string suggestedName, string? currentPath)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save profile",
            Filter = Filter,
            DefaultExt = ".json",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = suggestedName,
        };

        if (!string.IsNullOrWhiteSpace(currentPath) && System.IO.Path.GetDirectoryName(currentPath) is { Length: > 0 } directory)
        {
            dialog.InitialDirectory = directory;
        }

        return dialog.ShowDialog(Application.Current?.MainWindow) == true ? dialog.FileName : null;
    }

    public UnsavedChoice ConfirmUnsaved(string profileName)
    {
        var message = $"Save changes to \"{profileName}\"?";
        var owner = Application.Current?.MainWindow;
        var result = owner is null
            ? MessageBox.Show(message, "Tapdeck", MessageBoxButton.YesNoCancel, MessageBoxImage.Question)
            : MessageBox.Show(owner, message, "Tapdeck", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);

        return result switch
        {
            MessageBoxResult.Yes => UnsavedChoice.Save,
            MessageBoxResult.No => UnsavedChoice.DontSave,
            _ => UnsavedChoice.Cancel,
        };
    }
}
