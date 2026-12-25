using System.Windows;
using System.Windows.Input;

namespace Tapdeck.App.Behaviors;

/// <summary>
/// Lets an element accept dropped files without code-behind. Set <see cref="CommandProperty"/> to a command that takes the dropped
/// paths as a <c>string[]</c>. Any file drop is accepted (with the Copy effect), so the command can report files it does not
/// support instead of the cursor silently refusing them. <see cref="IsDragOverProperty"/> is true while files are dragged over
/// the element, for drop highlights.
/// </summary>
public static class FileDrop
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command",
        typeof(ICommand),
        typeof(FileDrop),
        new PropertyMetadata(null, OnCommandChanged));

    private static readonly DependencyPropertyKey IsDragOverPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "IsDragOver",
        typeof(bool),
        typeof(FileDrop),
        new PropertyMetadata(false));

    public static readonly DependencyProperty IsDragOverProperty = IsDragOverPropertyKey.DependencyProperty;

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked",
        typeof(bool),
        typeof(FileDrop),
        new PropertyMetadata(false));

    public static ICommand? GetCommand(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (ICommand?)element.GetValue(CommandProperty);
    }

    public static void SetCommand(DependencyObject element, ICommand? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(CommandProperty, value);
    }

    public static bool GetIsDragOver(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(IsDragOverProperty);
    }

    private static void SetIsDragOver(DependencyObject element, bool value) =>
        element.SetValue(IsDragOverPropertyKey, value);

    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
        {
            return;
        }

        // Handlers are added once, when the first command is set, and stay for the element's life.
        if (e.NewValue is not null && !(bool)element.GetValue(HookedProperty))
        {
            element.SetValue(HookedProperty, true);
            element.AllowDrop = true;

            // Tracking uses the tunnelling events so it still sees drags that a child (a tile) answers and marks handled.
            element.AddHandler(UIElement.PreviewDragEnterEvent, new DragEventHandler(OnPreviewDragOver), handledEventsToo: true);
            element.AddHandler(UIElement.PreviewDragOverEvent, new DragEventHandler(OnPreviewDragOver), handledEventsToo: true);
            element.AddHandler(UIElement.PreviewDragLeaveEvent, new DragEventHandler(OnPreviewDragLeave), handledEventsToo: true);
            element.AddHandler(UIElement.PreviewDropEvent, new DragEventHandler(OnPreviewDrop), handledEventsToo: true);

            // Answering the drag and the drop itself use the bubbling events, so the innermost element with a command wins.
            element.AddHandler(UIElement.DragEnterEvent, new DragEventHandler(OnDragOver));
            element.AddHandler(UIElement.DragOverEvent, new DragEventHandler(OnDragOver));
            element.AddHandler(UIElement.DropEvent, new DragEventHandler(OnDrop));
        }
    }

    private static bool HasFiles(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop);

    private static void OnPreviewDragOver(object sender, DragEventArgs e)
    {
        if (sender is UIElement element && HasFiles(e))
        {
            SetIsDragOver(element, true);
        }
    }

    private static void OnPreviewDragLeave(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement element)
        {
            return;
        }

        // DragLeave also fires when the pointer moves from the element onto one of its children. Only a pointer that is
        // really outside the element ends the drag-over state.
        var position = e.GetPosition(element);
        var inside = position.X >= 0 && position.Y >= 0 && position.X < element.ActualWidth && position.Y < element.ActualHeight;
        if (!inside)
        {
            SetIsDragOver(element, false);
        }
    }

    private static void OnPreviewDrop(object sender, DragEventArgs e)
    {
        if (sender is UIElement element)
        {
            SetIsDragOver(element, false);
        }
    }

    private static void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = HasFiles(e) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private static void OnDrop(object sender, DragEventArgs e)
    {
        // Whoever has a command and is closest to the drop owns it, so the window does not also add a file dropped on a tile.
        e.Handled = true;

        if (sender is not DependencyObject element || !HasFiles(e))
        {
            return;
        }

        var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
        var command = GetCommand(element);
        if (paths is { Length: > 0 } && command is not null && command.CanExecute(paths))
        {
            command.Execute(paths);
        }
    }
}
