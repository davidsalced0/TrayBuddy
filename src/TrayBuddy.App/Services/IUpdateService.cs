namespace TrayBuddy.App.Services;

/// <summary>
/// Finding, downloading and applying new versions (PLAN.md §10.6). Only
/// <see cref="VelopackUpdateService"/> knows the installer, so another one can replace it
/// without touching the rest of the app.
/// </summary>
internal interface IUpdateService
{
    /// <summary>False for a development build or a copied folder: they don't update.</summary>
    bool CanUpdate { get; }

    /// <summary>Betas (pre-releases) count as new versions too (PLAN.md §10.10).</summary>
    bool IncludeBetas { get; set; }

    /// <summary>The version downloaded and waiting to be applied; null when none.</summary>
    string? ReadyVersion { get; }

    /// <summary>
    /// Looks for a newer version and downloads it. <paramref name="downloading"/> is called, on
    /// any thread, with the version and the percent done while it downloads. Returns the version
    /// now waiting to be applied, or null when there is none.
    /// </summary>
    Task<string?> CheckAndDownloadAsync(Action<string, int>? downloading = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called as the app exits: the downloaded version is applied once the app is gone, and the app
    /// started again if <paramref name="restart"/>.
    /// </summary>
    void ApplyOnExit(bool restart);

    /// <summary>The release notes of a version.</summary>
    Uri ReleaseNotes(string version);
}
