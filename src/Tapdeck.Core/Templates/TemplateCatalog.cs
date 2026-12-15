using Tapdeck.Core.Model;

namespace Tapdeck.Core.Templates;

/// <summary>A ready-made set of pages. Keys are designed for a 3 x 4 grid (12 slots) or bigger.</summary>
public sealed record Template(string Id, string Name, string Description, string? SetupNote, IReadOnlyList<Page> Pages)
{
    public const int SlotsNeeded = 12;
}

/// <summary>The templates that ship with Tapdeck: Streamer, Developer, Meetings and Music.</summary>
public static class TemplateCatalog
{
    /// <summary>lenso's local scripting API (EzraBuild/lenso): it uses a self-signed certificate, hence -k.</summary>
    private const string LensoApi = "https://localhost:8443/api/cmd";

    public static IReadOnlyList<Template> All { get; } =
    [
        Streamer(),
        Developer(),
        Meetings(),
        Music(),
    ];

    public static Template? Find(string id) => All.FirstOrDefault(t => t.Id == id);

    private static Template Streamer()
    {
        var lenso = LensoFolder("streamer-lenso");
        var page = Page("streamer", "Stream",
            Key("Go live", "live", "#e5484d", new ActionSpec { Type = ActionTypes.Obs, Op = "stream", Mode = "toggle" }),
            Key("Record", "record", "#e5484d", new ActionSpec { Type = ActionTypes.Obs, Op = "record", Mode = "toggle" }),
            Key("Mic", "mic", "#e5484d", new ActionSpec { Type = ActionTypes.Obs, Op = "mute", Source = "Mic/Aux", Mode = "toggle" }),
            Key("Main", "scene", null, new ActionSpec { Type = ActionTypes.Obs, Op = "scene", Scene = "Main" }),
            Key("BRB", "coffee", null, new ActionSpec { Type = ActionTypes.Obs, Op = "scene", Scene = "BRB" }),
            Key("Ending", "door", null, new ActionSpec { Type = ActionTypes.Obs, Op = "scene", Scene = "Ending" }),
            Key("Desktop audio", "speaker", null, new ActionSpec { Type = ActionTypes.Obs, Op = "mute", Source = "Desktop Audio", Mode = "toggle" }),
            Key("Now playing", "music", null, new ActionSpec { Type = ActionTypes.NowPlaying }),
            Key("Camera", "camera", null, new ActionSpec { Type = ActionTypes.Folder, PageId = lenso.Id }),
            Key("Screenshot", "image", null, new ActionSpec { Type = ActionTypes.Hotkey, Keys = "win+shift+s" }),
            Key("Open OBS", "app", null, new ActionSpec { Type = ActionTypes.Open, Target = @"C:\Program Files\obs-studio\bin\64bit\obs64.exe" }),
            Key("Lock PC", "lock", null, new ActionSpec { Type = ActionTypes.Hotkey, Keys = "win+l" }));
        return new Template(
            "streamer",
            "Streamer",
            "Go live, record, switch OBS scenes and mute sources, with lights that follow OBS. Includes a lenso camera folder.",
            "Scene and source names must match yours in OBS: Main, BRB, Ending, Mic/Aux and Desktop Audio. Rename them on the keys if yours differ, and connect OBS in section 03.",
            [page, lenso]);
    }

    private static Template Developer()
    {
        const string repo = @"%USERPROFILE%\code\my-project";
        var page = Page("developer", "Dev",
            Key("git pull", "pull", "#4ea8f2", Script("git pull --ff-only", repo)),
            Key("git status", "branch", null, Script("git status", repo, window: true)),
            Key("Run tests", "test", "#3ddc84", Script("npm test", repo, window: true)),
            Key("Open repo", "code", null, Script("code .", repo)),
            Key("Repo folder", "folder", null, new ActionSpec { Type = ActionTypes.Open, Target = repo }),
            Key("Terminal", "terminal", null, new ActionSpec { Type = ActionTypes.Open, Target = "wt.exe", Args = $"-d \"{repo}\"" }),
            Key("Commands", "keyboard", null, new ActionSpec { Type = ActionTypes.Hotkey, Keys = "ctrl+shift+p" }),
            Key("Find in files", "search", null, new ActionSpec { Type = ActionTypes.Hotkey, Keys = "ctrl+shift+f" }),
            Key("Format", "sparkles", null, new ActionSpec { Type = ActionTypes.Hotkey, Keys = "shift+alt+f" }),
            Key("Task Manager", "monitor", null, new ActionSpec { Type = ActionTypes.Hotkey, Keys = "ctrl+shift+esc" }),
            Key("Screenshot", "image", null, new ActionSpec { Type = ActionTypes.Hotkey, Keys = "win+shift+s" }),
            Key("Lock PC", "lock", null, new ActionSpec { Type = ActionTypes.Hotkey, Keys = "win+l" }));
        return new Template(
            "developer",
            "Developer",
            "git pull, git status, run tests, open the repo in VS Code or a terminal, plus editor shortcuts.",
            @"Set your project folder on the git, tests and repo keys: they point at %USERPROFILE%\code\my-project until you do.",
            [page]);
    }

    private static Template Meetings()
    {
        var teams = AppFolder("meet-teams", "Teams", "ctrl+shift+m", "ctrl+shift+o", "ctrl+shift+k", "ctrl+shift+h");
        var zoom = AppFolder("meet-zoom", "Zoom", "alt+a", "alt+v", "alt+y", "alt+q");
        var meet = AppFolder("meet-meet", "Meet", "ctrl+d", "ctrl+e", "ctrl+alt+h", null);
        var lenso = LensoFolder("meetings-lenso");
        var page = Page("meetings", "Meetings",
            Key("Mute", "mic", "#e5484d", new ActionSpec { Type = ActionTypes.Audio, Device = "mic", Op = "toggle" }),
            Key("Sound", "speaker", null, new ActionSpec { Type = ActionTypes.Audio, Device = "speaker", Op = "toggle" }),
            Key("Call mute", "hand", null, new ActionSpec { Type = ActionTypes.Hotkey, Keys = "win+alt+k" }),
            Key("Teams", "chat", "#a78bfa", new ActionSpec { Type = ActionTypes.Folder, PageId = teams.Id }),
            Key("Zoom", "video", "#4ea8f2", new ActionSpec { Type = ActionTypes.Folder, PageId = zoom.Id }),
            Key("Meet", "video", "#3ddc84", new ActionSpec { Type = ActionTypes.Folder, PageId = meet.Id }),
            Key("Volume down", "volume-down", null, new ActionSpec { Type = ActionTypes.Audio, Device = "speaker", Op = "down", Step = 5 }),
            Key("Volume up", "volume-up", null, new ActionSpec { Type = ActionTypes.Audio, Device = "speaker", Op = "up", Step = 5 }),
            Key("Camera", "camera", null, new ActionSpec { Type = ActionTypes.Folder, PageId = lenso.Id }),
            Key("Calendar", "calendar", null, new ActionSpec { Type = ActionTypes.Open, Target = "https://calendar.google.com" }),
            Key("Be right back", "type", null, new ActionSpec { Type = ActionTypes.Text, Text = "Be right back, 2 minutes." }),
            Key("Lock PC", "lock", null, new ActionSpec { Type = ActionTypes.Hotkey, Keys = "win+l" }));
        return new Template(
            "meetings",
            "Meetings",
            "Mute every meeting app at once, plus camera, raise hand and leave for Teams, Zoom and Meet. Works with Hush: it watches the same microphone.",
            "Mute works in every app because it mutes the microphone itself; Hush's bar shows it too. The Teams, Zoom and Meet keys use each app's own shortcuts, so that app's window must be in front.",
            [page, teams, zoom, meet, lenso]);
    }

    private static Template Music()
    {
        var page = Page("music", "Music",
            Key("Now playing", "music", null, new ActionSpec { Type = ActionTypes.NowPlaying }),
            Key("Previous", "previous", null, new ActionSpec { Type = ActionTypes.Media, Media = "previous" }),
            Key("Play", "play", null, new ActionSpec { Type = ActionTypes.Media, Media = "playpause" }),
            Key("Next", "next", null, new ActionSpec { Type = ActionTypes.Media, Media = "next" }),
            Key("Volume down", "volume-down", null, new ActionSpec { Type = ActionTypes.Audio, Device = "speaker", Op = "down", Step = 5 }),
            Key("Volume up", "volume-up", null, new ActionSpec { Type = ActionTypes.Audio, Device = "speaker", Op = "up", Step = 5 }),
            Key("Mute", "speaker", null, new ActionSpec { Type = ActionTypes.Audio, Device = "speaker", Op = "toggle" }),
            Key("Stop", "stop", null, new ActionSpec { Type = ActionTypes.Media, Media = "stop" }),
            Key("Quiet", "moon", null, new ActionSpec { Type = ActionTypes.Audio, Device = "speaker", Op = "set", Level = 15 }),
            Key("Spotify", "headphones", "#3ddc84", new ActionSpec { Type = ActionTypes.Open, Target = "spotify:" }),
            Key("Sound settings", "settings", null, new ActionSpec { Type = ActionTypes.Open, Target = "ms-settings:sound" }),
            Key("Loud", "sun", null, new ActionSpec { Type = ActionTypes.Audio, Device = "speaker", Op = "set", Level = 70 }));
        return new Template("music", "Music", "Now playing with album art, play and skip, volume steps and presets.", null, [page]);
    }

    /// <summary>Camera controls for lenso (iPhone as a webcam), through its scripting API.</summary>
    private static Page LensoFolder(string id)
    {
        ActionSpec Lenso(string json) => Script($"curl -k -s -f -X POST {LensoApi} -H \"Content-Type: application/json\" -d \"{json.Replace("\"", "\\\"", StringComparison.Ordinal)}\"", null);
        return Page(id, "Camera", true,
            Key("Back", "back", null, new ActionSpec { Type = ActionTypes.Back }),
            Key("Camera on", "video", "#3ddc84", Lenso("{\"action\":\"start\"}")),
            Key("Camera off", "video-off", "#e5484d", Lenso("{\"action\":\"stop\"}")),
            Key("Wide", "camera", null, Lenso("{\"camera\":\"wide\"}")),
            Key("Ultrawide", "camera", null, Lenso("{\"camera\":\"ultrawide\"}")),
            Key("Tele", "camera", null, Lenso("{\"camera\":\"tele\"}")),
            Key("Front", "camera", null, Lenso("{\"camera\":\"front\"}")),
            Key("Zoom 1x", "search", null, Lenso("{\"zoom\":1}")),
            Key("Zoom 2x", "search", null, Lenso("{\"zoom\":2}")));
    }

    /// <summary>A folder with one meeting app's own shortcuts. That app's window must be in front.</summary>
    private static Page AppFolder(string id, string app, string mute, string camera, string hand, string? leave)
    {
        var keys = new List<Key?>
        {
            Key("Back", "back", null, new ActionSpec { Type = ActionTypes.Back }),
            Key($"{app} mute", "mic", null, new ActionSpec { Type = ActionTypes.Hotkey, Keys = mute }),
            Key($"{app} camera", "video", null, new ActionSpec { Type = ActionTypes.Hotkey, Keys = camera }),
            Key("Raise hand", "hand", null, new ActionSpec { Type = ActionTypes.Hotkey, Keys = hand }),
        };
        if (leave is not null)
        {
            keys.Add(Key("Leave", "leave-call", "#e5484d", new ActionSpec { Type = ActionTypes.Hotkey, Keys = leave }));
        }

        return Page(id, app, true, [.. keys]);
    }

    private static ActionSpec Script(string command, string? workingDir, bool window = false) =>
        new() { Type = ActionTypes.Script, Command = command, Shell = "cmd", WorkingDir = workingDir, Mode = window ? "window" : null };

    private static Page Page(string id, string name, params Key?[] keys) => Page(id, name, false, keys);

    private static Page Page(string id, string name, bool folder, params Key?[] keys)
    {
        var page = new Page { Id = id, Name = name, IsFolder = folder };
        page.Keys.AddRange(keys);
        return page;
    }

    private static Key Key(string label, string icon, string? color, ActionSpec action) =>
        new() { Id = "t", Label = label, Icon = "builtin:" + icon, Color = color, Action = action };
}
