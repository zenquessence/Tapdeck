using System.IO;
using Tapdeck.Core.Profiles;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Tests.Fakes;

internal sealed class FakeSettingsStore : ISettingsStore
{
    public AppSettings Settings { get; set; } = new();

    /// <summary>The warning the store reports with the settings, such as "settings.json was damaged".</summary>
    public string? Warning { get; set; }

    public Exception? ThrowOnLoad { get; set; }

    public List<AppSettings> Saved { get; } = [];

    public Task<SettingsLoadResult> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (ThrowOnLoad is not null)
        {
            throw ThrowOnLoad;
        }

        return Task.FromResult(new SettingsLoadResult(Settings, Warning));
    }

    public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        Saved.Add(settings);
        return Task.CompletedTask;
    }
}

internal sealed class FakeProfileStore : IProfileStore
{
    private readonly Dictionary<string, Func<Profile>> _files = new(StringComparer.OrdinalIgnoreCase);

    public List<string> LoadedPaths { get; } = [];

    public List<(string Path, Profile Profile)> Saved { get; } = [];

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
        Saved.Add((path, profile));
        return Task.CompletedTask;
    }
}
