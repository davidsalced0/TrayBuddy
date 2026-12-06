namespace ClaudeTray.Core.Settings;

/// <summary>The modifier keys of a shortcut. The values are Win32's MOD_* flags, so they can be passed to RegisterHotKey.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x1,
    Control = 0x2,
    Shift = 0x4,
    Windows = 0x8,
}

/// <summary>Whether a shortcut can be used, and what to warn about if it can.</summary>
public enum HotkeyVerdict
{
    /// <summary>Fine.</summary>
    Allowed,

    /// <summary>
    /// Ctrl+Alt without Shift or Win. Keyboards with an AltGr key send Ctrl+Alt for it, so the
    /// shortcut can take away a character people type (AltGr+E is € on many layouts).
    /// </summary>
    AltGrRisk,

    /// <summary>Uses the Windows key, whose shortcuts Windows keeps for itself and may claim in an update.</summary>
    WindowsKeyRisk,

    /// <summary>Fewer than two modifiers: a global shortcut would take the keys away from every app.</summary>
    NeedsTwoModifiers,
}

/// <summary>
/// A system-wide shortcut: modifiers and one key, the key as a Windows virtual-key code. Written as
/// text the way Windows shows shortcuts ("Ctrl+Alt+Shift+C"), which is also how it is stored.
/// </summary>
public readonly record struct Hotkey(HotkeyModifiers Modifiers, int Key)
{
    /// <summary>The shortcut that opens the session list unless the user picks another (PLAN.md §4.7).</summary>
    public static readonly Hotkey Default = new(HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift, 'C');

    // Win32 virtual-key codes of the keys that aren't letters or digits.
    private const int VkSpace = 0x20, VkPageUp = 0x21, VkPageDown = 0x22, VkEnd = 0x23, VkHome = 0x24;
    private const int VkLeft = 0x25, VkUp = 0x26, VkRight = 0x27, VkDown = 0x28;
    private const int VkInsert = 0x2D, VkDelete = 0x2E, VkF1 = 0x70, VkF24 = 0x87;

    private static readonly (int Key, string Name)[] NamedKeys =
    [
        (VkSpace, "Space"), (VkPageUp, "PageUp"), (VkPageDown, "PageDown"), (VkEnd, "End"), (VkHome, "Home"),
        (VkLeft, "Left"), (VkUp, "Up"), (VkRight, "Right"), (VkDown, "Down"), (VkInsert, "Insert"), (VkDelete, "Delete"),
    ];

    /// <summary>
    /// Keys a shortcut can end with: letters, digits, F1–F24, Space and the navigation keys. Punctuation
    /// is left out: the same key has a different character on each keyboard layout.
    /// </summary>
    public static bool IsSupportedKey(int key) => NameOf(key) is not null;

    /// <summary>The key's name as shown and stored, or null when it isn't supported.</summary>
    public static string? NameOf(int key) => key switch
    {
        >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)key).ToString(),
        >= VkF1 and <= VkF24 => $"F{key - VkF1 + 1}",
        _ => Array.Find(NamedKeys, k => k.Key == key).Name,
    };

    /// <summary>The modifiers in the order Windows shows them, as separate key names.</summary>
    public IEnumerable<string> ModifierNames()
    {
        if (Modifiers.HasFlag(HotkeyModifiers.Windows))
        {
            yield return "Win";
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Control))
        {
            yield return "Ctrl";
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            yield return "Alt";
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            yield return "Shift";
        }
    }

    /// <summary>Each key of the shortcut, modifiers first: what the key caps show.</summary>
    public IReadOnlyList<string> KeyNames() => [.. ModifierNames(), NameOf(Key) ?? "?"];

    public override string ToString() => string.Join('+', KeyNames());

    public HotkeyVerdict Verdict
    {
        get
        {
            if (System.Numerics.BitOperations.PopCount((uint)Modifiers) < 2)
            {
                return HotkeyVerdict.NeedsTwoModifiers;
            }

            if (Modifiers.HasFlag(HotkeyModifiers.Windows))
            {
                return HotkeyVerdict.WindowsKeyRisk;
            }

            return Modifiers == (HotkeyModifiers.Control | HotkeyModifiers.Alt) ? HotkeyVerdict.AltGrRisk : HotkeyVerdict.Allowed;
        }
    }

    /// <summary>
    /// Reads a shortcut written as "Ctrl+Alt+Shift+C": modifiers in any order and case, "Control" and
    /// "Windows" also accepted, one supported key last. Null when it isn't one.
    /// </summary>
    public static Hotkey? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = HotkeyModifiers.None;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            var modifier = parts[i].ToUpperInvariant() switch
            {
                "CTRL" or "CONTROL" => HotkeyModifiers.Control,
                "ALT" => HotkeyModifiers.Alt,
                "SHIFT" => HotkeyModifiers.Shift,
                "WIN" or "WINDOWS" => HotkeyModifiers.Windows,
                _ => HotkeyModifiers.None,
            };
            if (modifier == HotkeyModifiers.None || modifiers.HasFlag(modifier))
            {
                return null;
            }

            modifiers |= modifier;
        }

        var key = KeyFromName(parts[^1]);
        return key is { } k ? new Hotkey(modifiers, k) : null;
    }

    private static int? KeyFromName(string name)
    {
        if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0]))
        {
            return char.ToUpperInvariant(name[0]);
        }

        if (name.Length is 2 or 3 && name[0] is 'F' or 'f' && int.TryParse(name.AsSpan(1), out var n) && n is >= 1 and <= 24)
        {
            return VkF1 + n - 1;
        }

        foreach (var (key, keyName) in NamedKeys)
        {
            if (string.Equals(keyName, name, StringComparison.OrdinalIgnoreCase))
            {
                return key;
            }
        }

        return null;
    }
}
