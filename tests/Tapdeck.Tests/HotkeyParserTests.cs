using Tapdeck.Core.Actions;

namespace Tapdeck.Tests;

public class HotkeyParserTests
{
    [Theory]
    [InlineData("ctrl+shift+m", Modifiers.Ctrl | Modifiers.Shift, (ushort)'M', "Ctrl+Shift+M")]
    [InlineData("Win+L", Modifiers.Win, (ushort)'L', "Win+L")]
    [InlineData("alt+f4", Modifiers.Alt, (ushort)0x73, "Alt+F4")]
    [InlineData("f13", Modifiers.None, (ushort)0x7C, "F13")]
    [InlineData("ctrl+alt+delete", Modifiers.Ctrl | Modifiers.Alt, (ushort)0x2E, "Ctrl+Alt+Delete")]
    [InlineData(" ctrl + space ", Modifiers.Ctrl, (ushort)0x20, "Ctrl+Space")]
    [InlineData("ctrl++", Modifiers.Ctrl, (ushort)0xBB, "Ctrl+Plus")]
    [InlineData("cmd+shift+4", Modifiers.Win | Modifiers.Shift, (ushort)'4', "Shift+Win+4")]
    [InlineData("playpause", Modifiers.None, (ushort)0xB3, "Playpause")]
    [InlineData("ctrl+/", Modifiers.Ctrl, (ushort)0xBF, "Ctrl+Slash")]
    public void Parses_common_hotkeys(string text, Modifiers modifiers, ushort vk, string display)
    {
        Assert.True(HotkeyParser.TryParse(text, out var hotkey, out var error), error);
        Assert.Equal(modifiers, hotkey!.Modifiers);
        Assert.Equal(vk, hotkey.VirtualKey);
        Assert.Equal(display, hotkey.Display);
    }

    [Theory]
    [InlineData("", "No keys set.")]
    [InlineData("ctrl+shift", "only modifier keys")]
    [InlineData("ctrl+a+b", "more than one main key")]
    [InlineData("ctrl+banana", "Unknown key \"banana\"")]
    [InlineData("f25", "Unknown key \"f25\"")]
    public void Explains_bad_hotkeys(string text, string expected)
    {
        Assert.False(HotkeyParser.TryParse(text, out _, out var error));
        Assert.Contains(expected, error, StringComparison.Ordinal);
    }

    [Fact]
    public void Win_L_is_recognised_as_lock()
    {
        Assert.True(HotkeyParser.TryParse("win+l", out var hotkey, out _));
        Assert.True(hotkey!.IsLockWorkstation);
        Assert.True(HotkeyParser.TryParse("ctrl+win+l", out var other, out _));
        Assert.False(other!.IsLockWorkstation);
    }

    [Theory]
    [InlineData((ushort)0x25, true)]
    [InlineData((ushort)0x2E, true)]
    [InlineData((ushort)0xB3, true)]
    [InlineData((ushort)'A', false)]
    [InlineData((ushort)0x0D, false)]
    public void Knows_extended_keys(ushort vk, bool extended)
    {
        Assert.Equal(extended, HotkeyParser.IsExtended(vk));
    }
}
