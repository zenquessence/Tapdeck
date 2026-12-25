using Tapdeck.App.Services;

namespace Tapdeck.App.Tests.Fakes;

/// <summary>Answers the dialogs with what a test sets and counts how often each was shown.</summary>
internal sealed class FakeDialogService : IDialogService
{
    public string? OpenPath { get; set; }

    public string? SavePath { get; set; }

    public UnsavedChoice Choice { get; set; } = UnsavedChoice.Cancel;

    public int OpenPrompts { get; private set; }

    public int SavePrompts { get; private set; }

    public int UnsavedPrompts { get; private set; }

    public string? PickProfileToOpen()
    {
        OpenPrompts++;
        return OpenPath;
    }

    public string? PickProfileToSave(string suggestedName, string? currentPath)
    {
        SavePrompts++;
        return SavePath;
    }

    public UnsavedChoice ConfirmUnsaved(string profileName)
    {
        UnsavedPrompts++;
        return Choice;
    }
}
