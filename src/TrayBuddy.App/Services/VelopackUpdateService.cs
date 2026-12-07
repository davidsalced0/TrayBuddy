using Velopack;
using Velopack.Sources;

namespace TrayBuddy.App.Services;

/// <summary>Updates through Velopack, from the GitHub releases of the repository (PLAN.md §10.2).</summary>
internal sealed class VelopackUpdateService : IUpdateService
{
    /// <summary>Where releases are published: Velopack reads their assets (releases.win.json, the packages).</summary>
    public const string RepositoryUrl = "https://github.com/davidsalced0/TrayBuddy";

    private readonly UpdateManager _manager = new(new GithubSource(RepositoryUrl, accessToken: null, prerelease: false));
    private VelopackAsset? _downloaded;

    public bool CanUpdate => _manager.IsInstalled && !_manager.IsPortable;

    public string? ReadyVersion => Ready?.Version.ToString();

    /// <summary>Downloaded now, or by an earlier run that exited before applying it.</summary>
    private VelopackAsset? Ready => _downloaded ?? _manager.UpdatePendingRestart;

    public async Task<string?> CheckAndDownloadAsync(CancellationToken cancellationToken = default)
    {
        if (!CanUpdate)
        {
            return null;
        }

        var update = await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
        if (update is not null)
        {
            await _manager.DownloadUpdatesAsync(update, progress: null, cancellationToken).ConfigureAwait(false);
            _downloaded = update.TargetFullRelease;
        }

        return ReadyVersion;
    }

    public void ApplyOnExit()
    {
        if (CanUpdate && Ready is { } ready)
        {
            _manager.WaitExitThenApplyUpdates(ready, silent: true, restart: false);
        }
    }
}
