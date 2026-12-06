using ClaudeTray.App.Services;
using ClaudeTray.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ClaudeTray.App.ViewModels;

/// <summary>
/// The shortcut that opens the session list (PLAN.md §4.7), for <see cref="Pages.ShortcutControl"/>,
/// shared by the General settings page and the setup.
/// </summary>
internal sealed partial class ShortcutViewModel : ObservableObject
{
    private readonly SettingsService _settings;

    public ShortcutViewModel(SettingsService settings, HotkeyService hotkeys)
    {
        _settings = settings;
        Hotkeys = hotkeys;
        _settings.Changed += OnChanged;
        Hotkeys.Changed += OnChanged;
        Update();
    }

    /// <summary>For the recording dialog: let go of the shortcut, check others.</summary>
    public HotkeyService Hotkeys { get; }

    public bool Enabled
    {
        get => _settings.Current.ShortcutEnabled;
        set
        {
            if (value != _settings.Current.ShortcutEnabled)
            {
                _settings.Modify(s => s with { ShortcutEnabled = value });
            }
        }
    }

    public Hotkey Shortcut => Hotkeys.Shortcut;

    [ObservableProperty]
    public partial IReadOnlyList<string> Keys { get; private set; } = [];

    /// <summary>What a screen reader says for the button that changes it.</summary>
    [ObservableProperty]
    public partial string ChangeName { get; private set; } = string.Empty;

    /// <summary>
    /// Whether a press was seen: Windows can accept a shortcut that another program then swallows,
    /// so only pressing it tells. Empty while the shortcut is off or not working.
    /// </summary>
    [ObservableProperty]
    public partial string CheckText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasWarning { get; private set; }

    [ObservableProperty]
    public partial string WarningTitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string WarningMessage { get; private set; } = string.Empty;

    /// <summary>Stops following the services, for a view model that goes away with its window.</summary>
    public void Detach()
    {
        _settings.Changed -= OnChanged;
        Hotkeys.Changed -= OnChanged;
    }

    /// <summary>Keeps a new shortcut, turning the shortcut on if it was off.</summary>
    public void Save(Hotkey hotkey) => _settings.Modify(s => s with { Shortcut = hotkey.ToString(), ShortcutEnabled = true });

    private void OnChanged(object? sender, EventArgs e) => Update();

    private void Update()
    {
        OnPropertyChanged(nameof(Enabled));
        var shortcut = Hotkeys.Shortcut;
        Keys = shortcut.KeyNames();
        ChangeName = $"Shortcut: {shortcut}. Change it";
        CheckText = Hotkeys.Status != ShortcutStatus.Active ? string.Empty
            : Hotkeys.HasArrived ? "✓ Works: the last press reached Claude Tray"
            : "Press it once to check that it works. If nothing happens, another program takes it: pick other keys.";

        (WarningTitle, WarningMessage) = Hotkeys.Status switch
        {
            ShortcutStatus.InUse => ("The shortcut isn't working", $"Another app uses {shortcut}. Pick a different one, or close that app: Claude Tray tries again every minute."),
            ShortcutStatus.Invalid => ("The shortcut isn't set", $"The settings file holds \"{_settings.Current.Shortcut}\", which isn't a shortcut Claude Tray can use. Pick a new one."),
            _ => (string.Empty, string.Empty),
        };
        HasWarning = WarningTitle.Length > 0;
    }
}
