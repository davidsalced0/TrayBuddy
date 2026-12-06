using ClaudeTray.Core.Settings;

namespace ClaudeTray.Core.Tests.Settings;

public sealed class HotkeyTests
{
    private const HotkeyModifiers CtrlAlt = HotkeyModifiers.Control | HotkeyModifiers.Alt;

    [Fact]
    public void The_default_is_ctrl_alt_shift_k()
    {
        Assert.Equal("Ctrl+Alt+Shift+K", Hotkey.Default.ToString());
        Assert.Equal(HotkeyVerdict.Allowed, Hotkey.Default.Verdict);
    }

    [Theory]
    [InlineData("Ctrl+Alt+Shift+C", "Ctrl+Alt+Shift+C")]
    [InlineData("shift+ctrl+alt+c", "Ctrl+Alt+Shift+C")]
    [InlineData("Control + Windows + 7", "Win+Ctrl+7")]
    [InlineData("Ctrl+Shift+f12", "Ctrl+Shift+F12")]
    [InlineData("Alt+Win+space", "Win+Alt+Space")]
    [InlineData("Ctrl+Alt+PageDown", "Ctrl+Alt+PageDown")]
    public void Text_is_read_and_written_the_way_windows_shows_shortcuts(string text, string expected) =>
        Assert.Equal(expected, Hotkey.Parse(text)?.ToString());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Ctrl+Alt+")]
    [InlineData("Ctrl+Ctrl+C")]
    [InlineData("Ctrl+Hyper+C")]
    [InlineData("Ctrl+Alt+Shift+;")]
    [InlineData("Ctrl+Alt+F25")]
    [InlineData("Ctrl+Alt+CC")]
    public void Anything_else_isnt_a_shortcut(string? text) => Assert.Null(Hotkey.Parse(text));

    [Fact]
    public void Keys_are_virtual_key_codes()
    {
        Assert.Equal(new Hotkey(CtrlAlt, 0x43), Hotkey.Parse("Ctrl+Alt+C"));
        Assert.Equal(new Hotkey(CtrlAlt, 0x71), Hotkey.Parse("Ctrl+Alt+F2"));
        Assert.Equal(new Hotkey(CtrlAlt, 0x2E), Hotkey.Parse("Ctrl+Alt+Delete"));
    }

    [Fact]
    public void Punctuation_and_modifier_keys_cant_end_a_shortcut()
    {
        Assert.True(Hotkey.IsSupportedKey('K'));
        Assert.False(Hotkey.IsSupportedKey(0xBA)); // ; on US keyboards, Ñ on Spanish ones
        Assert.False(Hotkey.IsSupportedKey(0x10)); // Shift
    }

    [Fact]
    public void The_key_caps_list_modifiers_first()
    {
        Assert.Equal(["Win", "Ctrl", "Alt", "Shift", "K"], new Hotkey(HotkeyModifiers.Windows | HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift, 'K').KeyNames());
    }

    [Theory]
    [InlineData("C", HotkeyVerdict.NeedsTwoModifiers)]
    [InlineData("Ctrl+C", HotkeyVerdict.NeedsTwoModifiers)]
    [InlineData("Shift+F5", HotkeyVerdict.NeedsTwoModifiers)]
    [InlineData("Ctrl+Shift+C", HotkeyVerdict.Allowed)]
    [InlineData("Alt+Shift+F5", HotkeyVerdict.Allowed)]
    [InlineData("Ctrl+Alt+E", HotkeyVerdict.AltGrRisk)]
    [InlineData("Win+Shift+C", HotkeyVerdict.WindowsKeyRisk)]
    [InlineData("Win+Ctrl+Alt+C", HotkeyVerdict.WindowsKeyRisk)]
    public void Shortcuts_need_two_modifiers_and_some_get_a_warning(string text, HotkeyVerdict verdict) =>
        Assert.Equal(verdict, Hotkey.Parse(text)!.Value.Verdict);

    [Fact]
    public void The_settings_default_to_the_shortcut_turned_on()
    {
        var settings = SettingsStore.Parse("{}");
        Assert.True(settings.ShortcutEnabled);
        Assert.Equal("Ctrl+Alt+Shift+K", settings.Shortcut);

        var json = SettingsStore.Serialize(new AppSettings { ShortcutEnabled = false, Shortcut = "Win+Alt+K" });
        Assert.Contains("\"Win+Alt+K\"", json, StringComparison.Ordinal); // readable, not Win+Alt+K
        var back = SettingsStore.Parse(json);
        Assert.False(back.ShortcutEnabled);
        Assert.Equal("Win+Alt+K", back.Shortcut);
    }
}
