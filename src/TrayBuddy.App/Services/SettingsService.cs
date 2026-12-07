using TrayBuddy.Core.Ipc;
using TrayBuddy.Core.Settings;
using Microsoft.UI.Dispatching;

namespace TrayBuddy.App.Services;

/// <summary>
/// The user's settings, loaded from <c>settings.json</c> and read again whenever the file changes,
/// so edits made by hand apply at once. Everything happens on the UI thread.
/// </summary>
internal sealed class SettingsService : IDisposable
{
    private readonly DispatcherQueueTimer _reload;
    private readonly FileSystemWatcher? _watcher;

    /// <summary>
    /// A newer version wrote the file (the user went back to an older one): changes apply until the
    /// app exits, but the file is left for the version that understands it (PLAN.md §10.4).
    /// </summary>
    private bool _fileIsNewer;

    public SettingsService(DispatcherQueue ui)
    {
        Current = SettingsStore.Load(AppPaths.SettingsPath);

        // Editors save in several steps (truncate, write, rename): read once they're done.
        _reload = ui.CreateTimer();
        _reload.Interval = TimeSpan.FromMilliseconds(300);
        _reload.IsRepeating = false;
        _reload.Tick += (_, _) => Reload();

        try
        {
            Directory.CreateDirectory(AppPaths.SettingsDirectory);
            _watcher = new FileSystemWatcher(AppPaths.SettingsDirectory, Path.GetFileName(AppPaths.SettingsPath))
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            FileSystemEventHandler changed = (_, _) => ui.TryEnqueue(QueueReload);
            _watcher.Changed += changed;
            _watcher.Created += changed;
            _watcher.Deleted += changed;
            _watcher.Renamed += (_, _) => ui.TryEnqueue(QueueReload);
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppLog.Error("Cannot watch the settings file", ex);
        }
    }

    public AppSettings Current { get; private set; }

    public event EventHandler? Changed;

    /// <summary>
    /// Changes some settings and saves them. The file is read first, so a hand edit that hasn't been
    /// picked up yet is not written over.
    /// </summary>
    public void Modify(Func<AppSettings, AppSettings> change)
    {
        if (!_fileIsNewer)
        {
            Reload(); // a newer file never holds our unsaved changes: reading it would undo them
        }

        var settings = change(Current);
        if (settings == Current)
        {
            return;
        }

        Current = settings;
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Writes the settings file if there is none yet, so it can be opened.</summary>
    public void EnsureFile()
    {
        if (!File.Exists(AppPaths.SettingsPath))
        {
            Save();
        }
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _reload.Stop();
    }

    private void QueueReload()
    {
        _reload.Stop();
        _reload.Start();
    }

    /// <summary>
    /// Re-reads the file; raises <see cref="Changed"/> only if something differs, so our own writes
    /// pass unnoticed. A file that can't be parsed leaves the settings as they are.
    /// </summary>
    private void Reload()
    {
        if (SettingsStore.TryLoad(AppPaths.SettingsPath, out var loaded) && loaded != Current)
        {
            Current = loaded;
            AppLog.Info("Settings reloaded from the file");
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Save()
    {
        try
        {
            var saved = SettingsStore.Save(AppPaths.SettingsPath, Current);
            if (!saved && !_fileIsNewer)
            {
                AppLog.Info("The settings file is from a newer version of Tray Buddy: changes are not saved");
            }

            _fileIsNewer = !saved;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error("Cannot save settings", ex);
        }
    }
}
