namespace Tapdeck.App.Shell;

/// <summary>The Tapdeck icon (2x2 keys, one lit), from tapdeck.ico embedded in the exe.</summary>
internal static class AppIcon
{
    public static Icon Load(int size = 32)
    {
        using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream("Tapdeck.App.tapdeck.ico")
            ?? throw new InvalidOperationException("tapdeck.ico is missing from the build.");
        return new Icon(stream, new Size(size, size));
    }
}
