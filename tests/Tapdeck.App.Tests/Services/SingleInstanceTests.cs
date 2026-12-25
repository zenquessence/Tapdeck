using System.IO;
using Tapdeck.App.Services;

namespace Tapdeck.App.Tests.Services;

public class SingleInstanceTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    /// <summary>A name of its own, so a test never meets a running Tapdeck or another test.</summary>
    private static string NewName() => "Tapdeck.Tests." + Guid.NewGuid().ToString("N");

    [Fact]
    public void The_first_copy_gets_the_instance()
    {
        using var first = SingleInstance.TryAcquire(NewName());

        Assert.NotNull(first);
    }

    [Fact]
    public void A_second_copy_gets_nothing()
    {
        var name = NewName();
        using var first = SingleInstance.TryAcquire(name);

        using var second = SingleInstance.TryAcquire(name);

        Assert.NotNull(first);
        Assert.Null(second);
    }

    [Fact]
    public void A_second_copy_asks_the_first_to_show_its_window()
    {
        var name = NewName();
        using var first = SingleInstance.TryAcquire(name);
        Assert.NotNull(first);
        using var shown = new ManualResetEventSlim();
        first.ShowRequested += shown.Set;

        SingleInstance.TryAcquire(name);

        Assert.True(shown.Wait(Wait, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Every_further_launch_asks_again()
    {
        var name = NewName();
        using var first = SingleInstance.TryAcquire(name);
        Assert.NotNull(first);
        using var twice = new CountdownEvent(2);
        first.ShowRequested += () => twice.Signal();

        SingleInstance.TryAcquire(name);
        Assert.True(SpinWait.SpinUntil(() => twice.CurrentCount == 1, Wait));
        SingleInstance.TryAcquire(name);

        Assert.True(twice.Wait(Wait, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Once_the_first_copy_has_exited_a_new_launch_becomes_the_instance()
    {
        var name = NewName();
        SingleInstance.TryAcquire(name)!.Dispose();

        using var next = SingleInstance.TryAcquire(name);

        Assert.NotNull(next);
    }

    [Fact]
    public void The_installer_looks_for_the_same_mutex_the_app_takes()
    {
        var script = File.ReadAllText(Path.Combine(FindRepoRoot(), "installer", "Tapdeck.iss"));

        Assert.Contains($"#define AppMutex \"{SingleInstance.DefaultName}\"", script, StringComparison.Ordinal);
        Assert.Contains("CheckForMutexes('{#AppMutex}')", script, StringComparison.Ordinal);
        Assert.Contains("function InitializeSetup", script, StringComparison.Ordinal);
        Assert.Contains("function InitializeUninstall", script, StringComparison.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Tapdeck.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Tapdeck.slnx not found above the test output.");
    }
}