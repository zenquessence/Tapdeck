using Tapdeck.App.Services;

namespace Tapdeck.App.Tests.Fakes;

internal sealed class FakeTrayIcon : ITrayIcon
{
    public event Action? OpenRequested;

    public event Action? StopAllRequested;

    public event Action? ExitRequested;

    public bool Shown { get; private set; }

    public int DisposeCalls { get; private set; }

    public bool Removed => DisposeCalls > 0;

    public void Show() => Shown = true;

    public void Dispose() => DisposeCalls++;

    public void DoubleClick() => OpenRequested?.Invoke();

    public void ChooseOpen() => OpenRequested?.Invoke();

    public void ChooseStopAll() => StopAllRequested?.Invoke();

    public void ChooseExit() => ExitRequested?.Invoke();
}

internal sealed class FakeShellWindow : IShellWindow
{
    public bool Visible { get; private set; } = true;

    public int ShowCalls { get; private set; }

    public bool CloseAllowed { get; private set; }

    public List<string> Log { get; } = [];

    public void HideToTray()
    {
        Visible = false;
        Log.Add("hide");
    }

    public void ShowAndActivate()
    {
        Visible = true;
        ShowCalls++;
        Log.Add("show");
    }

    public void AllowClose()
    {
        CloseAllowed = true;
        Log.Add("allow-close");
    }
}