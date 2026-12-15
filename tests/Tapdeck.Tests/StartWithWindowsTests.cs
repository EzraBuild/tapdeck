using Tapdeck.App.Platform;

namespace Tapdeck.Tests;

public class StartWithWindowsTests
{
    [Fact]
    public void Only_an_installed_copy_counts_as_installed()
    {
        using var dir = new TempDir();
        var current = Directory.CreateDirectory(Path.Combine(dir.Path, "current")).FullName;
        var exe = Path.Combine(current, "Tapdeck.exe");
        File.WriteAllText(exe, "");

        Assert.False(StartWithWindows.IsInstalled(exe)); // no Update.exe next to current\
        File.WriteAllText(Path.Combine(dir.Path, "Update.exe"), "");
        Assert.True(StartWithWindows.IsInstalled(exe));
        Assert.False(StartWithWindows.IsInstalled(@"C:\src\tapdeck\bin\Debug\Tapdeck.exe"));
        Assert.False(StartWithWindows.IsInstalled(null));
    }

    [Fact]
    public void Starts_through_the_launcher_that_survives_updates()
    {
        using var dir = new TempDir();
        var current = Directory.CreateDirectory(Path.Combine(dir.Path, "current")).FullName;
        var exe = Path.Combine(current, "Tapdeck.exe");
        Assert.Equal($"\"{exe}\" --startup", StartWithWindows.CommandFor(exe));

        var launcher = Path.Combine(dir.Path, "Tapdeck.exe");
        File.WriteAllText(launcher, "");
        Assert.Equal($"\"{launcher}\" --startup", StartWithWindows.CommandFor(exe));
    }
}
