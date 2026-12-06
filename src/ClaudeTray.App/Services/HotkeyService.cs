using ClaudeTray.App.Interop;
using ClaudeTray.Core.Settings;

namespace ClaudeTray.App.Services;

/// <summary>Whether the shortcut that opens the session list works.</summary>
internal enum ShortcutStatus
{
    /// <summary>Turned off in Settings.</summary>
    Off,

    /// <summary>Registered: pressing it opens or hides the session list.</summary>
    Active,

    /// <summary>Another app (or Windows) has it.</summary>
    InUse,

    /// <summary>The settings file holds something that isn't a shortcut the app accepts.</summary>
    Invalid,
}

/// <summary>
/// The system-wide shortcut that opens and hides the session list (PLAN.md §4.7). It follows the
/// settings, and tries again now and then while another app has it.
/// </summary>
internal sealed class HotkeyService : IDisposable
{
    private const int ShowId = 1;
    private const int ProbeId = 2;

    private readonly SettingsService _settings;
    private readonly HotkeyWindow _window = new();
    private Hotkey? _registered;
    private bool _suspended;
    private Hotkey? _arrivedFor; // the shortcut that was last seen arriving

    public HotkeyService(SettingsService settings)
    {
        _settings = settings;
        _window.Pressed += (_, id) =>
        {
            if (id == ShowId)
            {
                if (!HasArrived)
                {
                    _arrivedFor = _registered;
                    Changed?.Invoke(this, EventArgs.Empty);
                }

                Pressed?.Invoke(this, EventArgs.Empty);
            }
        };
        _settings.Changed += (_, _) => Apply();
        Apply();
    }

    public ShortcutStatus Status { get; private set; }

    /// <summary>
    /// The shortcut was pressed and reached the app since it was registered. Registering can succeed and the
    /// keys still never arrive, when another program swallows them first; only a press tells.
    /// </summary>
    public bool HasArrived => _arrivedFor is { } keys && keys == Shortcut && Status == ShortcutStatus.Active;

    /// <summary>The shortcut in the settings, or the default when that isn't one.</summary>
    public Hotkey Shortcut => Configured ?? Hotkey.Default;

    /// <summary>The shortcut text of the tray menu: only while it works.</summary>
    public string? ActiveText => Status == ShortcutStatus.Active ? Shortcut.ToString() : null;

    /// <summary>The shortcut was pressed. Raised on the UI thread.</summary>
    public event EventHandler? Pressed;

    /// <summary><see cref="Status"/>, the shortcut or <see cref="HasArrived"/> changed.</summary>
    public event EventHandler? Changed;

    private Hotkey? Configured => Hotkey.Parse(_settings.Current.Shortcut) is { Verdict: not HotkeyVerdict.NeedsTwoModifiers } h ? h : null;

    /// <summary>Lets go of the shortcut while a new one is recorded, so that pressing it can be recorded too.</summary>
    public void Suspend()
    {
        _suspended = true;
        Release();
    }

    public void Resume()
    {
        _suspended = false;
        Apply();
    }

    /// <summary>Tries again if another app had the shortcut; it may have let go of it.</summary>
    public void Retry()
    {
        if (Status == ShortcutStatus.InUse)
        {
            Apply();
        }
    }

    /// <summary>Whether a shortcut is free to use: ours already, or registered and released again just now.</summary>
    public bool IsAvailable(Hotkey hotkey)
    {
        if (_registered == hotkey)
        {
            return true;
        }

        if (!_window.TryRegister(ProbeId, hotkey, out _))
        {
            return false;
        }

        _window.Unregister(ProbeId);
        return true;
    }

    public void Dispose()
    {
        Release();
        _window.Dispose();
    }

    private void Apply()
    {
        if (_suspended)
        {
            return;
        }

        var enabled = _settings.Current.ShortcutEnabled;
        var wanted = enabled ? Configured : null;
        if (wanted is not null && wanted == _registered)
        {
            return;
        }

        Release();
        ShortcutStatus status;
        if (!enabled)
        {
            status = ShortcutStatus.Off;
        }
        else if (wanted is not { } hotkey)
        {
            AppLog.Info($"The shortcut in the settings isn't one: {_settings.Current.Shortcut}");
            status = ShortcutStatus.Invalid;
        }
        else if (_window.TryRegister(ShowId, hotkey, out var error))
        {
            _registered = hotkey;
            status = ShortcutStatus.Active;
        }
        else
        {
            if (Status != ShortcutStatus.InUse)
            {
                AppLog.Info($"Couldn't register the shortcut {hotkey} (error {error})");
            }

            status = ShortcutStatus.InUse;
        }

        // Raised even when the status stays the same: the shortcut itself may have changed.
        Status = status;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Release()
    {
        if (_registered is not null)
        {
            _window.Unregister(ShowId);
            _registered = null;
        }
    }
}
