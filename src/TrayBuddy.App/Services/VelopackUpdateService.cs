using Velopack;
using Velopack.Sources;

namespace TrayBuddy.App.Services;

/// <summary>Updates through Velopack, from the GitHub releases of the repository (PLAN.md §10.2).</summary>
internal sealed class VelopackUpdateService : IUpdateService
{
    /// <summary>Where releases are published: Velopack reads their assets (releases.win.json, the packages).</summary>
    public const string RepositoryUrl = "https://github.com/davidsalced0/TrayBuddy";

    private UpdateManager _manager = Create(includeBetas: false);
    private bool _includeBetas;
    private VelopackAsset? _downloaded;

    public bool CanUpdate => _manager.IsInstalled && !_manager.IsPortable;

    public bool IncludeBetas
    {
        get => _includeBetas;
        set
        {
            if (value != _includeBetas)
            {
                // The source decides whether pre-releases are read; a version already downloaded stays.
                _includeBetas = value;
                _manager = Create(value);
            }
        }
    }

    public string? ReadyVersion => Ready?.Version.ToString();

    /// <summary>Downloaded now, or by an earlier run that exited before applying it.</summary>
    private VelopackAsset? Ready => _downloaded ?? _manager.UpdatePendingRestart;

    public async Task<string?> CheckAndDownloadAsync(Action<string, int>? downloading = null, CancellationToken cancellationToken = default)
    {
        if (!CanUpdate)
        {
            return null;
        }

        var update = await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
        if (update is not null)
        {
            var version = update.TargetFullRelease.Version.ToString();
            downloading?.Invoke(version, 0);
            await _manager.DownloadUpdatesAsync(update, percent => downloading?.Invoke(version, percent), cancellationToken).ConfigureAwait(false);
            _downloaded = update.TargetFullRelease;
        }

        return ReadyVersion;
    }

    public void ApplyOnExit(bool restart)
    {
        if (CanUpdate && Ready is { } ready)
        {
            _manager.WaitExitThenApplyUpdates(ready, silent: true, restart: restart);
        }
    }

    public Uri ReleaseNotes(string version) => new($"{RepositoryUrl}/releases/tag/v{version}");

    private static UpdateManager Create(bool includeBetas) =>
        new(new GithubSource(RepositoryUrl, accessToken: null, prerelease: includeBetas));
}
