using System.Runtime.InteropServices;
using Tapdeck.Core.Actions;

namespace Tapdeck.App.Platform;

/// <summary>Keyboard input through SendInput, with a check for elevated windows first (spike 02).</summary>
public sealed partial class WindowsInput : IInputSender
{
    internal const uint InputKeyboard = 1;
    internal const uint KeyEventExtended = 0x0001;
    internal const uint KeyEventKeyUp = 0x0002;
    internal const uint KeyEventUnicode = 0x0004;
    internal const uint KeyEventScanCode = 0x0008;
    private const int MaxInputsPerCall = 200;

    public InputBlock? CheckBlocked()
    {
        var target = Elevation.GetForegroundTarget();
        if (target is null || !target.InputBlocked)
        {
            return null;
        }

        return new InputBlock($"{target.ProcessName} runs as administrator, so Windows won't let Tapdeck type into it. Run Tapdeck as administrator to control it.");
    }

    public ActionResult SendHotkey(Hotkey hotkey)
    {
        ArgumentNullException.ThrowIfNull(hotkey);
        return Send(BuildHotkey(hotkey), $"press {hotkey.Display}");
    }

    public ActionResult TypeText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var inputs = BuildText(text);
        for (var i = 0; i < inputs.Length; i += MaxInputsPerCall)
        {
            var chunk = inputs.AsSpan(i, Math.Min(MaxInputsPerCall, inputs.Length - i)).ToArray();
            var result = Send(chunk, "type the text");
            if (!result.Ok)
            {
                return result;
            }
        }

        return ActionResult.Success;
    }

    public ActionResult SendMedia(MediaKey key)
    {
        ushort vk = key switch
        {
            MediaKey.PlayPause => 0xB3,
            MediaKey.Next => 0xB0,
            MediaKey.Previous => 0xB1,
            _ => 0xB2,
        };
        return Send([Key(vk, down: true), Key(vk, down: false)], "send the media key");
    }

    public ActionResult LockWorkstation() =>
        LockWorkStationNative() ? ActionResult.Success : ActionResult.Fail("Windows refused to lock the PC.");

    /// <summary>Modifiers down in order, the key down and up, then modifiers up in reverse.</summary>
    internal static INPUT[] BuildHotkey(Hotkey hotkey)
    {
        var modifiers = new List<ushort>();
        if (hotkey.Modifiers.HasFlag(Modifiers.Ctrl))
        {
            modifiers.Add(0x11);
        }

        if (hotkey.Modifiers.HasFlag(Modifiers.Shift))
        {
            modifiers.Add(0x10);
        }

        if (hotkey.Modifiers.HasFlag(Modifiers.Alt))
        {
            modifiers.Add(0x12);
        }

        if (hotkey.Modifiers.HasFlag(Modifiers.Win))
        {
            modifiers.Add(0x5B);
        }

        var inputs = new List<INPUT>();
        inputs.AddRange(modifiers.Select(m => Key(m, down: true)));
        inputs.Add(Key(hotkey.VirtualKey, down: true));
        inputs.Add(Key(hotkey.VirtualKey, down: false));
        inputs.AddRange(Enumerable.Reverse(modifiers).Select(m => Key(m, down: false)));
        return [.. inputs];
    }

    /// <summary>Types any text, in any language, as Unicode key events. New lines press Enter.</summary>
    internal static INPUT[] BuildText(string text)
    {
        var inputs = new List<INPUT>(text.Length * 2);
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        foreach (var c in normalized)
        {
            if (c == '\n')
            {
                inputs.Add(Key(0x0D, down: true));
                inputs.Add(Key(0x0D, down: false));
            }
            else if (c == '\t')
            {
                inputs.Add(Key(0x09, down: true));
                inputs.Add(Key(0x09, down: false));
            }
            else
            {
                inputs.Add(Unicode(c, down: true));
                inputs.Add(Unicode(c, down: false));
            }
        }

        return [.. inputs];
    }

    internal static INPUT Key(ushort vk, bool down)
    {
        var flags = down ? 0u : KeyEventKeyUp;
        if (HotkeyParser.IsExtended(vk))
        {
            flags |= KeyEventExtended;
        }

        return new INPUT
        {
            Type = InputKeyboard,
            Union = new InputUnion { Keyboard = new KEYBDINPUT { VirtualKey = vk, ScanCode = (ushort)MapVirtualKey(vk, 0), Flags = flags } },
        };
    }

    private static INPUT Unicode(char c, bool down) => new()
    {
        Type = InputKeyboard,
        Union = new InputUnion { Keyboard = new KEYBDINPUT { VirtualKey = 0, ScanCode = c, Flags = KeyEventUnicode | (down ? 0u : KeyEventKeyUp) } },
    };

    private static ActionResult Send(INPUT[] inputs, string what)
    {
        var sent = SendInputNative((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        return sent == inputs.Length
            ? ActionResult.Success
            : ActionResult.Fail($"Windows blocked Tapdeck from trying to {what}. Another app may be holding the keyboard.");
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct INPUT
    {
        public uint Type;
        public InputUnion Union;
    }

    /// <summary>Sized for MOUSEINPUT, the largest member, so the struct is 40 bytes on x64 as Windows expects.</summary>
    [StructLayout(LayoutKind.Explicit)]
    internal struct InputUnion
    {
        [FieldOffset(0)]
        public KEYBDINPUT Keyboard;

        [FieldOffset(0)]
        public MOUSEINPUT Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KEYBDINPUT
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MOUSEINPUT
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [LibraryImport("user32.dll", EntryPoint = "SendInput", SetLastError = true)]
    private static partial uint SendInputNative(uint count, [In] INPUT[] inputs, int size);

    [LibraryImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static partial uint MapVirtualKey(uint code, uint mapType);

    [LibraryImport("user32.dll", EntryPoint = "LockWorkStation", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool LockWorkStationNative();
}
