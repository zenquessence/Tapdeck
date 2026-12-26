using System.Windows;
using System.Windows.Threading;

namespace Tapdeck.App.Tests.Fakes;

/// <summary>
/// One long-lived STA thread that owns the WPF <see cref="Application"/> (with Tapdeck's theme loaded), so a test can build the real
/// <see cref="MainWindow"/> and lay it out without showing it. WPF allows one Application per process and ties it to one thread,
/// which is why every such test runs its UI work through <see cref="Run{T}"/>.
/// </summary>
internal static class UiThread
{
    private static readonly Lazy<Dispatcher> Ui = new(Start);

    public static T Run<T>(Func<T> work)
    {
        // An exception that escapes into the dispatcher would shut the Application down for every later test, so carry it out instead.
        Exception? failure = null;
        var result = Ui.Value.Invoke(() =>
        {
            try
            {
                return work();
            }
            catch (Exception ex)
            {
                failure = ex;
                return default!;
            }
        });
        if (failure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }

        return result;
    }

    public static void Run(Action work) => Run<object?>(() =>
    {
        work();
        return null;
    });

    private static Dispatcher Start()
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            var app = new global::Tapdeck.App.App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.InitializeComponent(); // loads the theme dictionaries; the app is never Run
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "Tapdeck.Tests.Ui",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    }
}
