using ClaudeTray.Core.Ipc;
using ClaudeTray.Core.Settings;

namespace ClaudeTray.App.Services;

/// <summary>
/// The user's settings, loaded from <c>settings.json</c>. Until the settings window exists the
/// file is edited by hand, so it is read again each time the session window opens.
/// </summary>
internal sealed class SettingsService
{
    public SettingsService() => Current = SettingsStore.Load(AppPaths.SettingsPath);

    public AppSettings Current { get; private set; }

    public event EventHandler? Changed;

    /// <summary>Re-reads the file; raises <see cref="Changed"/> only if something differs.</summary>
    public void Reload()
    {
        var loaded = SettingsStore.Load(AppPaths.SettingsPath);
        if (loaded != Current)
        {
            Current = loaded;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Update(AppSettings settings)
    {
        if (settings == Current)
        {
            return;
        }

        Current = settings;
        try
        {
            SettingsStore.Save(AppPaths.SettingsPath, settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error("Cannot save settings", ex);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
