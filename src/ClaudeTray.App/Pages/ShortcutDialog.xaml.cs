using ClaudeTray.App.Services;
using ClaudeTray.Core.Settings;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Core;

namespace ClaudeTray.App.Pages;

/// <summary>
/// Records a new shortcut from the keys pressed, and tells at once whether it can be used: it needs
/// two modifiers, another app may have it, and some get a warning (PLAN.md §4.7). Tab, Enter, Space
/// and Esc on their own still move around the dialog and close it.
/// </summary>
internal sealed partial class ShortcutDialog : ContentDialog
{
    private readonly HotkeyService _hotkeys;

    public ShortcutDialog(HotkeyService hotkeys, Hotkey current)
    {
        _hotkeys = hotkeys;
        InitializeComponent();
        Caps.Keys = current.KeyNames();
        Show(InfoBarSeverity.Informational, "Waiting for keys", $"The shortcut now is {current}.");
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewKeyUp += OnPreviewKeyUp;
        SecondaryButtonClick += OnUseDefault;
    }

    /// <summary>The shortcut to save, once one that can be used was pressed.</summary>
    public Hotkey? Chosen { get; private set; }

    private static bool IsDown(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private static HotkeyModifiers HeldModifiers()
    {
        var modifiers = HotkeyModifiers.None;
        if (IsDown(VirtualKey.Control))
        {
            modifiers |= HotkeyModifiers.Control;
        }

        if (IsDown(VirtualKey.Menu))
        {
            modifiers |= HotkeyModifiers.Alt;
        }

        if (IsDown(VirtualKey.Shift))
        {
            modifiers |= HotkeyModifiers.Shift;
        }

        if (IsDown(VirtualKey.LeftWindows) || IsDown(VirtualKey.RightWindows))
        {
            modifiers |= HotkeyModifiers.Windows;
        }

        return modifiers;
    }

    private static bool IsModifier(VirtualKey key) => key is VirtualKey.Control or VirtualKey.LeftControl or VirtualKey.RightControl
        or VirtualKey.Menu or VirtualKey.LeftMenu or VirtualKey.RightMenu
        or VirtualKey.Shift or VirtualKey.LeftShift or VirtualKey.RightShift
        or VirtualKey.LeftWindows or VirtualKey.RightWindows;

    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var modifiers = HeldModifiers();
        if (IsModifier(e.Key))
        {
            // Shows what is held so far, while the rest of the shortcut is pressed.
            Caps.Keys = [.. new Hotkey(modifiers, 0).ModifierNames()];
            e.Handled = true;
            return;
        }

        // Moving around the dialog and closing it keep working.
        if (modifiers is HotkeyModifiers.None or HotkeyModifiers.Shift
            && e.Key is VirtualKey.Tab or VirtualKey.Enter or VirtualKey.Space or VirtualKey.Escape)
        {
            return;
        }

        e.Handled = true;
        var key = (int)e.Key;
        if (!Hotkey.IsSupportedKey(key))
        {
            Chosen = null;
            IsPrimaryButtonEnabled = false;
            Show(InfoBarSeverity.Error, "That key can't be used", "End the shortcut with a letter, a digit, a function key, Space or a navigation key.");
            return;
        }

        Consider(new Hotkey(modifiers, key));
    }

    private void OnPreviewKeyUp(object sender, KeyRoutedEventArgs e)
    {
        // Letting go of the modifiers before pressing a key goes back to the last shortcut pressed.
        if (IsModifier(e.Key) && HeldModifiers() == HotkeyModifiers.None && Chosen is { } chosen)
        {
            Caps.Keys = chosen.KeyNames();
        }
    }

    private void OnUseDefault(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        args.Cancel = true; // stays open, to be saved
        Consider(Hotkey.Default);
    }

    private void Consider(Hotkey hotkey)
    {
        Caps.Keys = hotkey.KeyNames();
        var verdict = hotkey.Verdict;
        var usable = verdict != HotkeyVerdict.NeedsTwoModifiers && _hotkeys.IsAvailable(hotkey);
        Chosen = usable ? hotkey : null;
        IsPrimaryButtonEnabled = usable;

        switch (verdict)
        {
            case HotkeyVerdict.NeedsTwoModifiers:
                Show(InfoBarSeverity.Error, "Add another modifier", "With fewer than two of Ctrl, Alt, Shift and Win, the shortcut would take keys away from every other app.");
                break;
            case var _ when !usable:
                Show(InfoBarSeverity.Error, "Already in use", $"Another app, or Windows, uses {hotkey}. Try a different one.");
                break;
            case HotkeyVerdict.AltGrRisk:
                Show(InfoBarSeverity.Warning, "Available, with a catch", "On keyboards with an AltGr key, Ctrl+Alt shortcuts can block characters typed with it, such as € or @. Adding Shift avoids that.");
                break;
            case HotkeyVerdict.WindowsKeyRisk:
                Show(InfoBarSeverity.Warning, "Available, with a catch", "Windows keeps shortcuts with the Windows key for itself, and an update may take this one.");
                break;
            default:
                Show(InfoBarSeverity.Success, "Available", $"Press Save to use {hotkey}.");
                break;
        }
    }

    private void Show(InfoBarSeverity severity, string title, string message)
    {
        Verdict.Severity = severity;
        Verdict.Title = title;
        Verdict.Message = message;
    }
}
