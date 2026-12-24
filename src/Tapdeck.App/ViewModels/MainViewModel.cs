using CommunityToolkit.Mvvm.ComponentModel;

namespace Tapdeck.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    public string Title => "Tapdeck";

    public string EmptyStateText => "Drop WAV, MP3 or FLAC files here";
}
