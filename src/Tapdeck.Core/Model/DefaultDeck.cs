namespace Tapdeck.Core.Model;

/// <summary>The deck a new install starts with. Templates (issue #10) add more.</summary>
public static class DefaultDeck
{
    public static Deck Create()
    {
        var deck = new Deck { Columns = 3, Rows = 4 };
        var home = new Page { Id = "home", Name = "Home" };
        home.Keys.AddRange(
        [
            Key("mic", "Mic", "builtin:mic", "#e5484d", new ActionSpec { Type = ActionTypes.Audio, Device = "mic", Op = "toggle" }),
            Key("speaker", "Sound", "builtin:speaker", null, new ActionSpec { Type = ActionTypes.Audio, Device = "speaker", Op = "toggle" }),
            Key("nowplaying", "Now playing", "builtin:music", null, new ActionSpec { Type = ActionTypes.NowPlaying }),
            Key("prev", "Previous", "builtin:previous", null, new ActionSpec { Type = ActionTypes.Media, Media = "previous" }),
            Key("playpause", "Play", "builtin:play", null, new ActionSpec { Type = ActionTypes.Media, Media = "playpause" }),
            Key("next", "Next", "builtin:next", null, new ActionSpec { Type = ActionTypes.Media, Media = "next" }),
            Key("voldown", "Volume down", "builtin:volume-down", null, new ActionSpec { Type = ActionTypes.Audio, Device = "speaker", Op = "down", Step = 5 }),
            Key("volup", "Volume up", "builtin:volume-up", null, new ActionSpec { Type = ActionTypes.Audio, Device = "speaker", Op = "up", Step = 5 }),
            Key("lock", "Lock PC", "builtin:lock", null, new ActionSpec { Type = ActionTypes.Hotkey, Keys = "win+l" }),
        ]);
        while (home.Keys.Count < deck.SlotCount)
        {
            home.Keys.Add(null);
        }

        deck.Pages.Add(home);
        return deck;
    }

    private static Key Key(string id, string label, string icon, string? color, ActionSpec action) =>
        new() { Id = id, Label = label, Icon = icon, Color = color, Action = action };
}
