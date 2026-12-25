using Tapdeck.App.Services;

namespace Tapdeck.App.Tests.Fakes;

/// <summary>Runs posted work immediately, on the calling thread.</summary>
internal sealed class ImmediateDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();
}

/// <summary>Holds posted work until the test runs it, so a test can check that work really was handed to the UI thread.</summary>
internal sealed class QueueDispatcher : IUiDispatcher
{
    private readonly Queue<Action> _queue = new();

    public int Pending => _queue.Count;

    public void Post(Action action) => _queue.Enqueue(action);

    public void RunAll()
    {
        while (_queue.Count > 0)
        {
            _queue.Dequeue()();
        }
    }
}
