using TrayBuddy.App.Services;
using TrayBuddy.Core.Presentation;
using TrayBuddy.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace TrayBuddy.App.ViewModels;

/// <summary>
/// The About page's updates (PLAN.md §10.6): the version, the status card with its buttons, and the
/// update mode and channel, which save at once like the other settings.
/// </summary>
internal sealed class UpdatesViewModel : ObservableObject
{
    private readonly UpdateController _updates;
    private readonly SettingsService _settings;

    public UpdatesViewModel(UpdateController updates, SettingsService settings)
    {
        _updates = updates;
        _settings = settings;
        updates.Changed += (_, _) => Refresh();
        settings.Changed += (_, _) => Refresh();
    }

    /// <summary>"0.4.0-beta.2 · Beta" while a beta runs, else the version alone.</summary>
    public static string VersionText => UpdatePolicy.IsBeta(AppVersion.Current) ? $"{AppVersion.Current} · Beta" : AppVersion.Current;

    /// <summary>The running version's release notes, for an installed copy (a development build has none).</summary>
    public bool HasVersionNotes => _updates.CanUpdate;

    public Uri VersionNotes => _updates.ReleaseNotes(AppVersion.Current);

    public string Title => Card.Title;

    public string Description => Card.Description;

    /// <summary>Checking or downloading: the progress ring turns and the check button waits.</summary>
    public bool IsBusy => _updates.Status is UpdateStatus.Checking or UpdateStatus.Downloading;

    public bool IsReady => _updates.Status == UpdateStatus.Ready;

    public Uri ReadyNotes => _updates.ReleaseNotes(_updates.ReadyVersion ?? AppVersion.Current);

    /// <summary>Check for updates, or Try again after a failure; not while a version is ready.</summary>
    public bool ShowCheckButton => _updates.CanUpdate && !IsReady;

    public bool CanCheck => !IsBusy;

    public string CheckButtonText => _updates.Status == UpdateStatus.Failed ? "Try again" : "Check for updates";

    /// <summary>The mode and channel mean nothing to a copy that doesn't update.</summary>
    public bool CanUpdate => _updates.CanUpdate;

    /// <summary>The combo box position, in the order of <see cref="UpdateMode"/>.</summary>
    public int ModeIndex
    {
        get => (int)_settings.Current.UpdateMode;
        set
        {
            if (value >= 0) // -1 while the box is being set up
            {
                _settings.Modify(s => s with { UpdateMode = (UpdateMode)value });
            }
        }
    }

    /// <summary>The combo box position, in the order of <see cref="UpdateChannel"/>.</summary>
    public int ChannelIndex
    {
        get => (int)_settings.Current.UpdateChannel;
        set
        {
            if (value >= 0)
            {
                _settings.Modify(s => s with { UpdateChannel = (UpdateChannel)value });
            }
        }
    }

    private UpdateCard Card => UpdateText.Card(_updates.Status, _updates.Mode, _updates.ReadyVersion, _updates.DownloadPercent, _updates.LastChecked, DateTimeOffset.Now);

    public Task CheckAsync() => _updates.CheckNowAsync();

    public void RestartToUpdate() => _updates.RestartToUpdate();

    /// <summary>Updates every binding, "last checked today" included.</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);
}
