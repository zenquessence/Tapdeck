using System.IO;
using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;
using Tapdeck.Core.Hotkeys;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Tests.Services;

public class SettingsSessionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Current_starts_as_the_initial_settings()
    {
        var initial = new AppSettings { MonitorDeviceId = "A" };

        var session = new SettingsSession(new FakeSettingsStore(), initial);

        Assert.Same(initial, session.Current);
    }

    [Fact]
    public async Task An_update_changes_the_current_settings_and_saves_them()
    {
        var store = new FakeSettingsStore();
        var session = new SettingsSession(store, new AppSettings { LastProfilePath = @"C:\a.json" });

        await session.UpdateAsync(s => s with { CableDeviceId = "C" }, Ct);

        Assert.Equal("C", session.Current.CableDeviceId);
        Assert.Equal(@"C:\a.json", session.Current.LastProfilePath); // untouched fields survive
        Assert.Equal(session.Current, Assert.Single(store.Saved));
    }

    [Fact]
    public async Task Successive_updates_build_on_each_other()
    {
        var store = new FakeSettingsStore();
        var session = new SettingsSession(store, new AppSettings());

        await session.UpdateAsync(s => s with { MonitorDeviceId = "A" }, Ct);
        await session.UpdateAsync(s => s with { CableDeviceId = "C" }, Ct);
        await session.UpdateAsync(s => s with { StopAllHotkey = new HotkeyGesture(HotkeyModifiers.None, "F12") }, Ct);

        var last = store.Saved[^1];
        Assert.Equal("A", last.MonitorDeviceId);
        Assert.Equal("C", last.CableDeviceId);
        Assert.Equal("F12", last.StopAllHotkey?.Key);
        Assert.Equal(3, store.Saved.Count);
    }

    [Fact]
    public async Task Two_changes_made_at_once_both_end_up_saved_with_no_lost_update()
    {
        var store = new FakeSettingsStore();
        var release = new TaskCompletionSource();
        var firstSaveEntered = new TaskCompletionSource();
        var saves = 0;
        store.OnSave = async () =>
        {
            if (Interlocked.Increment(ref saves) == 1)
            {
                firstSaveEntered.SetResult();
                await release.Task; // hold the first save open
            }
        };
        var session = new SettingsSession(store, new AppSettings());

        var monitor = session.UpdateAsync(s => s with { MonitorDeviceId = "A", MonitorDeviceName = "Speakers" }, Ct);
        await firstSaveEntered.Task;
        var cable = session.UpdateAsync(s => s with { CableDeviceId = "C", CableDeviceName = "CABLE Input" }, Ct);
        release.SetResult();
        await Task.WhenAll(monitor, cable);

        var last = store.Saved[^1];
        Assert.Equal("A", last.MonitorDeviceId);
        Assert.Equal("C", last.CableDeviceId); // the second change was not overwritten by a stale copy
        Assert.Equal("A", session.Current.MonitorDeviceId);
        Assert.Equal("C", session.Current.CableDeviceId);
    }

    [Fact]
    public async Task A_save_always_writes_the_latest_settings_even_if_they_changed_while_it_waited()
    {
        var store = new FakeSettingsStore();
        var release = new TaskCompletionSource();
        var entered = new TaskCompletionSource();
        var saves = 0;
        store.OnSave = async () =>
        {
            if (Interlocked.Increment(ref saves) == 1)
            {
                entered.SetResult();
                await release.Task;
            }
        };
        var session = new SettingsSession(store, new AppSettings());

        var first = session.UpdateAsync(s => s with { MonitorDeviceId = "A" }, Ct);
        await entered.Task;
        var second = session.UpdateAsync(s => s with { MonitorDeviceId = "B" }, Ct); // queued behind the held save
        release.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal("B", store.Saved[^1].MonitorDeviceId); // the last write on disk is the latest value, never "A"
    }

    [Fact]
    public async Task Saves_never_overlap()
    {
        var store = new FakeSettingsStore();
        var concurrent = 0;
        var maxConcurrent = 0;
        store.OnSave = async () =>
        {
            var now = Interlocked.Increment(ref concurrent);
            int seen;
            do
            {
                seen = Volatile.Read(ref maxConcurrent);
            }
            while (now > seen && Interlocked.CompareExchange(ref maxConcurrent, now, seen) != seen);

            await Task.Delay(10, Ct);
            Interlocked.Decrement(ref concurrent);
        };
        var session = new SettingsSession(store, new AppSettings());

        await Task.WhenAll(Enumerable.Range(0, 12).Select(i => session.UpdateAsync(s => s with { LastProfilePath = $"p{i}" }, Ct)));

        Assert.Equal(1, maxConcurrent);
        Assert.Equal(12, store.Saved.Count);
    }

    [Fact]
    public async Task A_failed_save_throws_but_the_change_stays_in_effect_in_memory()
    {
        var store = new FakeSettingsStore { ThrowOnSave = new IOException("The disk is full.") };
        var session = new SettingsSession(store, new AppSettings());

        var ex = await Assert.ThrowsAsync<IOException>(() => session.UpdateAsync(s => s with { CableDeviceId = "C" }, Ct));

        Assert.Equal("The disk is full.", ex.Message);
        Assert.Equal("C", session.Current.CableDeviceId);
    }

    [Fact]
    public async Task A_failed_save_does_not_block_later_saves()
    {
        var store = new FakeSettingsStore { ThrowOnSave = new IOException("busy") };
        var session = new SettingsSession(store, new AppSettings());
        await Assert.ThrowsAsync<IOException>(() => session.UpdateAsync(s => s with { MonitorDeviceId = "A" }, Ct));

        store.ThrowOnSave = null;
        await session.UpdateAsync(s => s with { CableDeviceId = "C" }, Ct);

        var saved = Assert.Single(store.Saved);
        Assert.Equal("A", saved.MonitorDeviceId); // the earlier change that could not be saved goes out with the next one
        Assert.Equal("C", saved.CableDeviceId);
    }

    [Fact]
    public async Task Constructor_and_update_reject_nulls()
    {
        Assert.Throws<ArgumentNullException>(() => new SettingsSession(null!, new AppSettings()));
        Assert.Throws<ArgumentNullException>(() => new SettingsSession(new FakeSettingsStore(), null!));
        var session = new SettingsSession(new FakeSettingsStore(), new AppSettings());
        await Assert.ThrowsAsync<ArgumentNullException>(() => session.UpdateAsync(null!, Ct));
    }
}
