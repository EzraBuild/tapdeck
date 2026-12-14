namespace Tapdeck.Core.Server;

/// <summary>Turns uploaded pictures and app icons into small PNG key icons.</summary>
public interface IImageProcessor
{
    /// <summary>A square PNG of at most 256 px, or null with a reason the user can act on.</summary>
    (byte[]? Png, string? Error) Normalize(byte[] input);

    /// <summary>The icon Windows shows for an app or file, as a PNG.</summary>
    (byte[]? Png, string? Error) FromApp(string path);
}

/// <summary>What the editor shows about Windows Firewall, and whether it can fix it.</summary>
public sealed record FirewallView(string Verdict, bool FirewallOn, string Profiles, string Reason, bool CanFix);

/// <summary>Platform hooks the editor uses. All optional, so the server runs anywhere (and in tests).</summary>
public sealed class EditorServices
{
    public IImageProcessor? Images { get; set; }

    /// <summary>Checks whether phones can get through Windows Firewall right now.</summary>
    public Func<FirewallView>? FirewallCheck { get; set; }

    /// <summary>Asks the user (one UAC prompt) to add the allow rule. True when it was added.</summary>
    public Func<bool>? FirewallAllow { get; set; }

    public string Version { get; set; } = typeof(EditorServices).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
}
