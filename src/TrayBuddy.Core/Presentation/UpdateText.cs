using System.Globalization;
using TrayBuddy.Core.Settings;

namespace TrayBuddy.Core.Presentation;

/// <summary>Where the app is with updates, as the About page shows it (PLAN.md §10.6).</summary>
public enum UpdateStatus
{
    /// <summary>A development build or a copied folder: it doesn't update.</summary>
    Unavailable,

    /// <summary>Nothing going on: up to date, or not checked yet.</summary>
    Idle,

    Checking,

    Downloading,

    /// <summary>A version is downloaded and waits to be installed.</summary>
    Ready,

    /// <summary>The last check or download failed.</summary>
    Failed,
}

/// <summary>The title and description of the About page's update card.</summary>
public readonly record struct UpdateCard(string Title, string Description);

/// <summary>The words for the update card on About (PLAN.md §10.6).</summary>
public static class UpdateText
{
    public static UpdateCard Card(UpdateStatus status, UpdateMode mode, string? readyVersion, int percent, DateTimeOffset? lastChecked, DateTimeOffset now) =>
        status switch
        {
            UpdateStatus.Unavailable => new("Updates come with the installed app", "This copy wasn't installed with Setup, so it doesn't update."),
            UpdateStatus.Checking => new("Checking for updates…", LastChecked(lastChecked, now)),
            UpdateStatus.Downloading => new(readyVersion is null ? "Downloading the new version…" : $"Downloading version {readyVersion}…", $"{Math.Clamp(percent, 0, 100)} %"),
            UpdateStatus.Ready => new(
                $"Version {readyVersion} is ready",
                UpdatePolicy.InstallsOnExit(mode) ? "It installs when Tray Buddy exits." : "Select Restart to update when you're ready."),
            UpdateStatus.Failed => new("Couldn't check for updates", "Check your connection and try again."),
            _ when lastChecked is null => new(
                mode == UpdateMode.Off ? "Updates are off" : "Not checked yet",
                mode == UpdateMode.Off ? "Tray Buddy only checks when you ask it to." : "Tray Buddy checks at startup and every few hours."),
            _ => new("You're up to date", LastChecked(lastChecked, now)),
        };

    /// <summary>"Last checked today at 14:02", "yesterday at…", or "on 7 Dec at…"; empty when never.</summary>
    public static string LastChecked(DateTimeOffset? when, DateTimeOffset now)
    {
        if (when is not { } at)
        {
            return string.Empty;
        }

        var local = at.ToLocalTime();
        var today = now.ToLocalTime().Date;
        var time = local.ToString("t", CultureInfo.CurrentCulture);
        var day = (today - local.Date).Days switch
        {
            <= 0 => "today",
            1 => "yesterday",
            _ => "on " + local.ToString("d MMM", CultureInfo.CurrentCulture),
        };
        return $"Last checked {day} at {time}";
    }
}
