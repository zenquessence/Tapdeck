using System.IO;
using Tapdeck.Core.Profiles;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Tests.Fakes;

internal sealed class FakeSettingsStore : ISettingsStore
{
    private readonly object _lock = new();
    private readonly List<AppSettings> _saved = [];

    public AppSettings Settings { get; set; } = new();

    /// <summary>The warning the store reports with the settings, such as "settings.json was damaged".</summary>
    public string? Warning { get; set; }

    public Exception? ThrowOnLoad { get; set; }

    /// <summary>Thrown by <see cref="SaveAsync"/>, to test how the app copes with a settings file that cannot be written.</summary>
    public Exception? ThrowOnSave { get; set; }

    /// <summary>Runs inside <see cref="SaveAsync"/> before it finishes. Tests use it to hold a save open.</summary>
    public Func<Task>? OnSave { get; set; }

    public IReadOnlyList<AppSettings> Saved
    {
        get
        {
            lock (_lock)
            {
                return _saved.ToList();
            }
        }
    }

    public Task<SettingsLoadResult> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (ThrowOnLoad is not null)
        {
            throw ThrowOnLoad;
        }

        return Task.FromResult(new SettingsLoadResult(Settings, Warning));
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        if (OnSave is not null)
        {
            await OnSave();
        }

        if (ThrowOnSave is not null)
        {
            throw ThrowOnSave;
        }

        lock (_lock)
        {
            _saved.Add(settings);
        }
    }
}

internal sealed class FakeProfileStore : IProfileStore
{
    private readonly Dictionary<string, Func<Profile>> _files = new(StringComparer.OrdinalIgnoreCase);

    public List<string> LoadedPaths { get; } = [];

    public List<(string Path, Profile Profile)> Saved { get; } = [];

    /// <summary>Thrown by <see cref="SaveAsync"/>, to test how the app copes with a profile file that cannot be written.</summary>
    public Exception? ThrowOnSave { get; set; }

    public void Add(string path, Profile profile) => _files[path] = () => profile;

    public void AddFailure(string path, Exception exception) => _files[path] = () => throw exception;

    public Task<Profile> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        LoadedPaths.Add(path);

        if (!_files.TryGetValue(path, out var load))
        {
            throw new FileNotFoundException($"No such file: {path}", path);
        }

        return Task.FromResult(load());
    }

    public Task SaveAsync(string path, Profile profile, CancellationToken cancellationToken = default)
    {
        if (ThrowOnSave is not null)
        {
            throw ThrowOnSave;
        }

        Saved.Add((path, profile));
        return Task.CompletedTask;
    }
}
