namespace Tapdeck.Core.State;

/// <summary>What's playing on the PC right now, from any app that reports to Windows' media controls. ArtFile is the album art's file name in the art folder, or null.</summary>
public sealed record NowPlayingInfo(string Title, string? Artist, string? ArtFile, bool Playing, string? App);

public interface INowPlaying
{
    NowPlayingInfo? Current { get; }

    event EventHandler? Changed;
}

/// <summary>Used where there is no media session API (tests, older Windows).</summary>
public sealed class NoNowPlaying : INowPlaying
{
    public NowPlayingInfo? Current => null;

    public event EventHandler? Changed
    {
        add { }
        remove { }
    }
}
