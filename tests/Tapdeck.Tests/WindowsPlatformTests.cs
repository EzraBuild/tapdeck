using System.Runtime.InteropServices;
using Tapdeck.App.Platform;
using Tapdeck.Core.Actions;

namespace Tapdeck.Tests;

public class WindowsPlatformTests
{
    [Fact]
    public void The_input_struct_has_the_size_windows_expects()
    {
        Assert.Equal(Environment.Is64BitProcess ? 40 : 28, Marshal.SizeOf<WindowsInput.INPUT>());
    }

    [Fact]
    public void A_hotkey_presses_modifiers_first_and_releases_them_last()
    {
        Assert.True(HotkeyParser.TryParse("ctrl+shift+left", out var hotkey, out _));

        var inputs = WindowsInput.BuildHotkey(hotkey!);

        var sequence = inputs.Select(i => (i.Union.Keyboard.VirtualKey, Up: (i.Union.Keyboard.Flags & WindowsInput.KeyEventKeyUp) != 0)).ToArray();
        Assert.Equal(
            [((ushort)0x11, false), ((ushort)0x10, false), ((ushort)0x25, false), ((ushort)0x25, true), ((ushort)0x10, true), ((ushort)0x11, true)],
            sequence);
        // The arrow is an extended key; without the flag Windows would read it as numpad 4.
        Assert.All(inputs.Where(i => i.Union.Keyboard.VirtualKey == 0x25), i => Assert.True((i.Union.Keyboard.Flags & WindowsInput.KeyEventExtended) != 0));
    }

    [Fact]
    public void Text_is_typed_as_unicode_with_enter_for_new_lines()
    {
        var inputs = WindowsInput.BuildText("hé 😀\r\nok");

        Assert.Equal(2 * 8, inputs.Length); // h é space two UTF-16 halves, enter, o k
        Assert.Equal('h', (char)inputs[0].Union.Keyboard.ScanCode);
        Assert.True((inputs[0].Union.Keyboard.Flags & WindowsInput.KeyEventUnicode) != 0);
        Assert.Equal((ushort)0x0D, inputs[10].Union.Keyboard.VirtualKey);
        Assert.Equal('k', (char)inputs[^1].Union.Keyboard.ScanCode);
    }

    [Theory]
    [InlineData("https://example.com", WindowsLauncher.TargetKind.Url)]
    [InlineData("obsstudio://", WindowsLauncher.TargetKind.Url)]
    [InlineData("ms-settings:sound", WindowsLauncher.TargetKind.Url)]
    [InlineData(@"C:\Program Files\obs-studio\bin\64bit\obs64.exe", WindowsLauncher.TargetKind.Path)]
    [InlineData(@"\\server\share\file.txt", WindowsLauncher.TargetKind.Path)]
    [InlineData(@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", WindowsLauncher.TargetKind.Shell)]
    public void Classifies_what_to_open(string target, WindowsLauncher.TargetKind kind)
    {
        Assert.Equal(kind, WindowsLauncher.Classify(target));
    }

    [Fact]
    public void Opening_a_missing_app_says_so_without_starting_anything()
    {
        var result = new WindowsLauncher().Open(@"C:\Nope\NotInstalled\app.exe", null);
        Assert.Equal("Can't find app.exe. Is it installed, or was it moved?", result.Error);
    }

    [Fact]
    public async Task A_script_that_succeeds_is_ok()
    {
        var result = await new ScriptRunner().RunAsync(new ScriptRequest("echo hello", "cmd", null, TimeSpan.FromSeconds(20), false), CancellationToken.None);
        Assert.True(result.Ok, result.Error);
    }

    [Fact]
    public async Task A_failing_script_shows_its_exit_code_and_last_error_line()
    {
        var result = await new ScriptRunner().RunAsync(new ScriptRequest("echo first & echo something broke 1>&2 & exit 3", "cmd", null, TimeSpan.FromSeconds(20), false), CancellationToken.None);
        Assert.Equal("Exited with code 3: something broke", result.Error);
    }

    [Fact]
    public async Task PowerShell_scripts_run_too()
    {
        var result = await new ScriptRunner().RunAsync(new ScriptRequest("Write-Error 'nope'; exit 2", "powershell", null, TimeSpan.FromSeconds(30), false), CancellationToken.None);
        Assert.StartsWith("Exited with code 2", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_script_that_hangs_is_stopped_at_the_timeout()
    {
        var started = DateTime.UtcNow;
        var result = await new ScriptRunner().RunAsync(new ScriptRequest("ping -n 30 127.0.0.1 >nul", "cmd", null, TimeSpan.FromSeconds(1), false), CancellationToken.None);
        Assert.Equal("Stopped after 1 seconds without finishing.", result.Error);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task A_missing_working_folder_is_reported()
    {
        var result = await new ScriptRunner().RunAsync(new ScriptRequest("echo hi", "cmd", @"C:\does\not\exist", TimeSpan.FromSeconds(5), false), CancellationToken.None);
        Assert.Equal(@"The folder C:\does\not\exist doesn't exist.", result.Error);
    }

    [Fact]
    public void Core_audio_reads_without_changing_anything()
    {
        // CI runners may have no audio devices: that must read as "none", not crash.
        using var audio = new CoreAudio(Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        var muted = audio.GetMuted(AudioDevice.Speaker);
        var volume = audio.GetVolume(AudioDevice.Speaker);
        Assert.Equal(muted is null, volume is null);
        if (volume is not null)
        {
            Assert.InRange(volume.Value, 0, 100);
        }
    }
}
