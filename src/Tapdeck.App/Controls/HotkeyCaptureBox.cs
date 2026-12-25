using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Tapdeck.App.Services;
using Tapdeck.Core.Hotkeys;

namespace Tapdeck.App.Controls;

/// <summary>
/// A box that records a hotkey. Click it or Tab to it and press the combination: modifier-only presses are ignored, Backspace or
/// Delete clears, Esc cancels, and a combination that breaks the hotkey rules is not applied (the reason goes to
/// <see cref="StatusCommand"/>). While the box has keyboard focus <see cref="CaptureStartedCommand"/> has run and
/// <see cref="CaptureEndedCommand"/> has not: the app uses them to suspend every registered hotkey, because a registered hotkey
/// swallows its own keystroke. The decisions are in <see cref="HotkeyCapture"/>.
/// </summary>
public sealed class HotkeyCaptureBox : Control
{
    public static readonly DependencyProperty GestureProperty = DependencyProperty.Register(
        nameof(Gesture),
        typeof(HotkeyGesture),
        typeof(HotkeyCaptureBox),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnGestureChanged));

    private static readonly DependencyPropertyKey DisplayTextPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(DisplayText),
        typeof(string),
        typeof(HotkeyCaptureBox),
        new PropertyMetadata("None"));

    public static readonly DependencyProperty DisplayTextProperty = DisplayTextPropertyKey.DependencyProperty;

    public static readonly DependencyProperty CaptureStartedCommandProperty = DependencyProperty.Register(
        nameof(CaptureStartedCommand), typeof(ICommand), typeof(HotkeyCaptureBox));

    public static readonly DependencyProperty CaptureEndedCommandProperty = DependencyProperty.Register(
        nameof(CaptureEndedCommand), typeof(ICommand), typeof(HotkeyCaptureBox));

    public static readonly DependencyProperty StatusCommandProperty = DependencyProperty.Register(
        nameof(StatusCommand), typeof(ICommand), typeof(HotkeyCaptureBox));

    private bool _capturing;

    static HotkeyCaptureBox()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(HotkeyCaptureBox), new FrameworkPropertyMetadata(typeof(HotkeyCaptureBox)));
        FocusableProperty.OverrideMetadata(typeof(HotkeyCaptureBox), new FrameworkPropertyMetadata(true));
    }

    public HotkeyCaptureBox()
    {
        Unloaded += (_, _) => EndCapture();
    }

    /// <summary>The recorded hotkey, or null for none. Two-way by default.</summary>
    public HotkeyGesture? Gesture
    {
        get => (HotkeyGesture?)GetValue(GestureProperty);
        set => SetValue(GestureProperty, value);
    }

    /// <summary>What the box shows: "Press a key…" while capturing with no hotkey, otherwise the hotkey or "None".</summary>
    public string DisplayText => (string)GetValue(DisplayTextProperty);

    /// <summary>Runs when the box gets keyboard focus. The app suspends its hotkeys.</summary>
    public ICommand? CaptureStartedCommand
    {
        get => (ICommand?)GetValue(CaptureStartedCommandProperty);
        set => SetValue(CaptureStartedCommandProperty, value);
    }

    /// <summary>Runs when the box loses keyboard focus. The app registers its hotkeys again.</summary>
    public ICommand? CaptureEndedCommand
    {
        get => (ICommand?)GetValue(CaptureEndedCommandProperty);
        set => SetValue(CaptureEndedCommandProperty, value);
    }

    /// <summary>Gets the reason (a string) when a combination is rejected, or null when the box has nothing to complain about.</summary>
    public ICommand? StatusCommand
    {
        get => (ICommand?)GetValue(StatusCommandProperty);
        set => SetValue(StatusCommandProperty, value);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        e.Handled = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        if (!_capturing)
        {
            _capturing = true;
            Execute(CaptureStartedCommand, null);
            UpdateDisplayText();
        }
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        EndCapture();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);

        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key,
        };

        var outcome = HotkeyCapture.Evaluate(key, Keyboard.Modifiers);
        if (outcome.Kind == HotkeyCaptureKind.PassThrough)
        {
            return;
        }

        e.Handled = true;

        switch (outcome.Kind)
        {
            case HotkeyCaptureKind.Captured:
                Gesture = outcome.Gesture;
                Execute(StatusCommand, null);
                MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                break;

            case HotkeyCaptureKind.Cleared:
                Gesture = null;
                Execute(StatusCommand, null);
                MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                break;

            case HotkeyCaptureKind.Cancelled:
                Execute(StatusCommand, null);
                MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                break;

            case HotkeyCaptureKind.Rejected:
                Execute(StatusCommand, outcome.Message);
                break;
        }
    }

    private void EndCapture()
    {
        if (!_capturing)
        {
            return;
        }

        _capturing = false;
        UpdateDisplayText();
        Execute(CaptureEndedCommand, null);
    }

    private static void Execute(ICommand? command, object? parameter)
    {
        if (command?.CanExecute(parameter) == true)
        {
            command.Execute(parameter);
        }
    }

    private static void OnGestureChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((HotkeyCaptureBox)d).UpdateDisplayText();

    private void UpdateDisplayText()
    {
        var text = Gesture is null
            ? (_capturing ? "Press a key\u2026" : "None")
            : Gesture.ToDisplayString();
        SetValue(DisplayTextPropertyKey, text);
    }
}
