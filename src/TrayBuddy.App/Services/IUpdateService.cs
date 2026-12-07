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

    /// <summary>The version downloaded and waiting to be applied when the app exits; null when none.</summary>
    string? ReadyVersion { get; }

    /// <summary>
    /// Looks for a newer version and downloads it. Returns the version now waiting to be applied,
    /// or null when there is none.
    /// </summary>
    Task<string?> CheckAndDownloadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Called as the app exits: a downloaded version is applied once the app is gone, without
    /// starting it again. A running tray app is never interrupted for an update.
    /// </summary>
    void ApplyOnExit();
}
