using System.Collections.ObjectModel;
using System.Collections.Specialized;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Tapdeck.App.ViewModels;

/// <summary>
/// The list of warnings shown under the top bar. Each warning has a key, so a condition that is still true is updated in place
/// rather than repeated, and a condition that has cleared removes exactly its own warning. Use from the UI thread only.
/// </summary>
public sealed class WarningsViewModel : ObservableObject
{
    public WarningsViewModel()
    {
        Items.CollectionChanged += OnItemsChanged;
    }

    public ObservableCollection<WarningItemViewModel> Items { get; } = [];

    public bool HasWarnings => Items.Count > 0;

    /// <summary>Shows a warning, or replaces the one already shown under the same key (keeping its place in the list).</summary>
    /// <param name="key">What the warning is about, such as <c>output:Cable</c>.</param>
    /// <param name="actionText">The label of an action button, such as "Retry". Null for none.</param>
    /// <param name="action">What the action button does. Required when <paramref name="actionText"/> is given.</param>
    /// <param name="dismissible">Whether the user can close it. Use for one-off notices, not for conditions that are still true.</param>
    public void Set(string key, string message, string? actionText = null, Func<Task>? action = null, bool dismissible = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(message);
        if ((actionText is null) != (action is null))
        {
            throw new ArgumentException("An action needs both a label and something to run, or neither.");
        }

        var item = new WarningItemViewModel(this, key, message, actionText, action, dismissible);

        var index = IndexOf(key);
        if (index >= 0)
        {
            Items[index] = item;
        }
        else
        {
            Items.Add(item);
        }
    }

    /// <summary>Removes the warning with this key, if there is one.</summary>
    public void Clear(string key)
    {
        var index = IndexOf(key);
        if (index >= 0)
        {
            Items.RemoveAt(index);
        }
    }

    public bool Contains(string key) => IndexOf(key) >= 0;

    private int IndexOf(string key)
    {
        for (var i = 0; i < Items.Count; i++)
        {
            if (Items[i].Key == key)
            {
                return i;
            }
        }

        return -1;
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e) => OnPropertyChanged(nameof(HasWarnings));
}

public sealed class WarningItemViewModel : ObservableObject
{
    private readonly WarningsViewModel _owner;

    internal WarningItemViewModel(
        WarningsViewModel owner,
        string key,
        string message,
        string? actionText,
        Func<Task>? action,
        bool isDismissible)
    {
        _owner = owner;
        Key = key;
        Message = message;
        ActionText = actionText;
        IsDismissible = isDismissible;

        if (action is not null)
        {
            ActionCommand = new AsyncRelayCommand(action);
        }

        DismissCommand = new RelayCommand(() => _owner.Clear(Key));
    }

    public string Key { get; }

    public string Message { get; }

    public string? ActionText { get; }

    public bool HasAction => ActionCommand is not null;

    /// <summary>Runs the action. Null when there is none.</summary>
    public IAsyncRelayCommand? ActionCommand { get; }

    public bool IsDismissible { get; }

    public IRelayCommand DismissCommand { get; }
}
