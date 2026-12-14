using System.Globalization;

namespace Tapdeck.Core.Actions;

[Flags]
public enum Modifiers
{
    None = 0,
    Ctrl = 1,
    Shift = 2,
    Alt = 4,
    Win = 8,
}

/// <summary>A key combination such as Ctrl+Shift+M. <see cref="VirtualKey"/> is a Windows virtual-key code.</summary>
public sealed record Hotkey(Modifiers Modifiers, ushort VirtualKey, string Display)
{
    /// <summary>Win+L cannot be sent as input; Windows reserves it. It is run as "lock the PC" instead.</summary>
    public bool IsLockWorkstation => Modifiers == Modifiers.Win && VirtualKey == 'L';
}

/// <summary>Parses "ctrl+shift+m", "win+l", "f13", "alt+printscreen" into a <see cref="Hotkey"/>.</summary>
public static class HotkeyParser
{
    private static readonly Dictionary<string, Modifiers> ModifierNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"] = Modifiers.Ctrl,
        ["control"] = Modifiers.Ctrl,
        ["shift"] = Modifiers.Shift,
        ["alt"] = Modifiers.Alt,
        ["option"] = Modifiers.Alt,
        ["win"] = Modifiers.Win,
        ["windows"] = Modifiers.Win,
        ["meta"] = Modifiers.Win,
        ["super"] = Modifiers.Win,
        ["cmd"] = Modifiers.Win,
    };

    private static readonly Dictionary<string, ushort> KeyNames = BuildKeyNames();

    public static bool TryParse(string? text, out Hotkey? hotkey, out string? error)
    {
        hotkey = null;
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "No keys set.";
            return false;
        }

        // "ctrl++" means Ctrl and the plus key.
        var parts = text.Trim().Replace("++", "+plus", StringComparison.Ordinal).Split('+', StringSplitOptions.TrimEntries);
        var modifiers = Modifiers.None;
        ushort? key = null;
        var display = new List<string>();
        foreach (var part in parts)
        {
            if (part.Length == 0)
            {
                error = $"\"{text}\" has an empty key.";
                return false;
            }

            if (ModifierNames.TryGetValue(part, out var modifier))
            {
                modifiers |= modifier;
                continue;
            }

            if (key is not null)
            {
                error = $"\"{text}\" has more than one main key.";
                return false;
            }

            if (!TryKey(part, out var vk))
            {
                error = $"Unknown key \"{part}\".";
                return false;
            }

            key = vk;
        }

        if (key is null)
        {
            error = $"\"{text}\" has only modifier keys.";
            return false;
        }

        if (modifiers.HasFlag(Modifiers.Ctrl))
        {
            display.Add("Ctrl");
        }

        if (modifiers.HasFlag(Modifiers.Shift))
        {
            display.Add("Shift");
        }

        if (modifiers.HasFlag(Modifiers.Alt))
        {
            display.Add("Alt");
        }

        if (modifiers.HasFlag(Modifiers.Win))
        {
            display.Add("Win");
        }

        display.Add(NameOf(key.Value));
        hotkey = new Hotkey(modifiers, key.Value, string.Join('+', display));
        return true;
    }

    /// <summary>Virtual keys that need the "extended key" flag so Windows doesn't treat them as numpad keys.</summary>
    public static bool IsExtended(ushort vk) => vk is
        0x21 or 0x22 or 0x23 or 0x24 // page up/down, end, home
        or 0x25 or 0x26 or 0x27 or 0x28 // arrows
        or 0x2C or 0x2D or 0x2E // print screen, insert, delete
        or 0x5B or 0x5C or 0x5D // win keys, apps
        or 0x6F // numpad divide
        or 0x90 // num lock
        or 0xA3 or 0xA5 // right ctrl, right alt
        or >= 0xA6 and <= 0xB7; // browser, volume and media keys

    private static bool TryKey(string name, out ushort vk)
    {
        if (KeyNames.TryGetValue(name, out vk))
        {
            return true;
        }

        if (name.Length == 1)
        {
            var c = char.ToUpperInvariant(name[0]);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                vk = c;
                return true;
            }
        }

        if (name.Length is >= 2 and <= 3 && (name[0] is 'f' or 'F')
            && int.TryParse(name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 24)
        {
            vk = (ushort)(0x70 + n - 1);
            return true;
        }

        return false;
    }

    private static string NameOf(ushort vk)
    {
        if (vk is >= 'A' and <= 'Z' or >= '0' and <= '9')
        {
            return ((char)vk).ToString();
        }

        if (vk is >= 0x70 and <= 0x87)
        {
            return "F" + (vk - 0x70 + 1).ToString(CultureInfo.InvariantCulture);
        }

        var name = KeyNames.FirstOrDefault(kv => kv.Value == vk).Key ?? $"0x{vk:X2}";
        return name.Length <= 1 ? name : char.ToUpperInvariant(name[0]) + name[1..];
    }

    private static Dictionary<string, ushort> BuildKeyNames()
    {
        var d = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
        {
            ["backspace"] = 0x08,
            ["tab"] = 0x09,
            ["enter"] = 0x0D,
            ["return"] = 0x0D,
            ["pause"] = 0x13,
            ["capslock"] = 0x14,
            ["esc"] = 0x1B,
            ["escape"] = 0x1B,
            ["space"] = 0x20,
            ["pageup"] = 0x21,
            ["pagedown"] = 0x22,
            ["end"] = 0x23,
            ["home"] = 0x24,
            ["left"] = 0x25,
            ["up"] = 0x26,
            ["right"] = 0x27,
            ["down"] = 0x28,
            ["printscreen"] = 0x2C,
            ["insert"] = 0x2D,
            ["delete"] = 0x2E,
            ["del"] = 0x2E,
            ["apps"] = 0x5D,
            ["menu"] = 0x5D,
            ["numpad0"] = 0x60,
            ["numpad1"] = 0x61,
            ["numpad2"] = 0x62,
            ["numpad3"] = 0x63,
            ["numpad4"] = 0x64,
            ["numpad5"] = 0x65,
            ["numpad6"] = 0x66,
            ["numpad7"] = 0x67,
            ["numpad8"] = 0x68,
            ["numpad9"] = 0x69,
            ["multiply"] = 0x6A,
            ["add"] = 0x6B,
            ["subtract"] = 0x6D,
            ["decimal"] = 0x6E,
            ["divide"] = 0x6F,
            ["numlock"] = 0x90,
            ["scrolllock"] = 0x91,
            ["volumemute"] = 0xAD,
            ["volumedown"] = 0xAE,
            ["volumeup"] = 0xAF,
            ["nexttrack"] = 0xB0,
            ["prevtrack"] = 0xB1,
            ["stop"] = 0xB2,
            ["playpause"] = 0xB3,
            ["semicolon"] = 0xBA,
            ["plus"] = 0xBB,
            ["equals"] = 0xBB,
            ["comma"] = 0xBC,
            ["minus"] = 0xBD,
            ["period"] = 0xBE,
            ["slash"] = 0xBF,
            ["backquote"] = 0xC0,
            ["bracketleft"] = 0xDB,
            ["backslash"] = 0xDC,
            ["bracketright"] = 0xDD,
            ["quote"] = 0xDE,
        };
        d[";"] = 0xBA;
        d["="] = 0xBB;
        d[","] = 0xBC;
        d["-"] = 0xBD;
        d["."] = 0xBE;
        d["/"] = 0xBF;
        d["`"] = 0xC0;
        d["["] = 0xDB;
        d["\\"] = 0xDC;
        d["]"] = 0xDD;
        d["'"] = 0xDE;
        return d;
    }
}
