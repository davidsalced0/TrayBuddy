namespace TrayBuddy.Core.Settings;

/// <summary>What each <see cref="UpdateMode"/> lets the app do on its own (PLAN.md §10.6).</summary>
public static class UpdatePolicy
{
    /// <summary>How often the app looks for a new version, besides at startup.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    /// <summary>Looks for new versions at startup and every <see cref="CheckInterval"/>.</summary>
    public static bool ChecksOnItsOwn(UpdateMode mode) => mode != UpdateMode.Off;

    /// <summary>A downloaded version is installed when the app exits.</summary>
    public static bool InstallsOnExit(UpdateMode mode) => mode == UpdateMode.Automatic;

    /// <summary>
    /// A version downloaded but not installed (the app was ended without exiting, say by shutting
    /// the PC down) is installed when the app starts.
    /// </summary>
    public static bool InstallsAtStartup(UpdateMode mode) => mode == UpdateMode.Automatic;

    /// <summary>
    /// The settings button shows the update dot: a downloaded version waits for the user to install
    /// it. In automatic mode it installs by itself, so there's nothing to ask.
    /// </summary>
    public static bool ShowsReadyDot(UpdateMode mode, string? readyVersion) =>
        readyVersion is not null && mode != UpdateMode.Automatic;

    /// <summary>Whether a channel takes GitHub pre-releases (betas) too.</summary>
    public static bool IncludesBetas(UpdateChannel channel) => channel == UpdateChannel.Beta;

    /// <summary>
    /// A beta version, "0.4.0-beta.2" (PLAN.md §10.10). Builds between releases
    /// ("0.4.1-alpha.0.3") are prereleases too, but not betas.
    /// </summary>
    public static bool IsBeta(string version)
    {
        var dash = version.IndexOf('-', StringComparison.Ordinal);
        return dash >= 0 && version.AsSpan(dash + 1).StartsWith("beta", StringComparison.OrdinalIgnoreCase);
    }
}
