using System.Text.Json.Serialization;

namespace Tapdeck.Core.Model;

/// <summary>The whole deck as saved on the PC. Commands live here and never leave the PC.</summary>
public sealed class Deck
{
    public const int CurrentVersion = 1;
    public const int MinColumns = 3;
    public const int MaxColumns = 5;
    public const int MinRows = 3;
    public const int MaxRows = 6;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>Columns on a phone held upright.</summary>
    public int Columns { get; set; } = 3;

    public int Rows { get; set; } = 4;

    /// <summary>Top-level pages first, in order; folders after them. The first page is home.</summary>
    public List<Page> Pages { get; set; } = [];

    public int SlotCount => Columns * Rows;

    public Page? FindPage(string id) => Pages.Find(p => p.Id == id);

    public IEnumerable<(Page Page, Key Key)> AllKeys() =>
        Pages.SelectMany(p => p.Keys.Where(k => k is not null).Select(k => (p, k!)));

    public Key? FindKey(string id) => AllKeys().Select(x => x.Key).FirstOrDefault(k => k.Id == id);
}

public sealed class Page
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    /// <summary>Folders are pages opened from a folder key. They are not shown in the page dots.</summary>
    public bool IsFolder { get; set; }

    /// <summary>One entry per slot, row by row. Null is an empty slot.</summary>
    public List<Key?> Keys { get; set; } = [];
}

public sealed class Key
{
    public string Id { get; set; } = "";

    public string Label { get; set; } = "";

    /// <summary>"builtin:mic", "image:&lt;sha256&gt;.png" or null for a text-only key.</summary>
    public string? Icon { get; set; }

    /// <summary>Key colour as #rrggbb. Null uses the theme's key colour.</summary>
    public string? Color { get; set; }

    public ActionSpec Action { get; set; } = new();
}

/// <summary>
/// What a key does. One flat shape for every action type so the editor can switch types without losing fields.
/// Only the fields for <see cref="Type"/> are used.
/// </summary>
public sealed class ActionSpec
{
    public string Type { get; set; } = ActionTypes.None;

    /// <summary>hotkey: "ctrl+shift+m".</summary>
    public string? Keys { get; set; }

    /// <summary>open: a path to an app, file or folder, or a URL.</summary>
    public string? Target { get; set; }

    /// <summary>open: arguments for an app.</summary>
    public string? Args { get; set; }

    /// <summary>media: playpause, next, previous, stop.</summary>
    public string? Media { get; set; }

    /// <summary>audio: mic or speaker.</summary>
    public string? Device { get; set; }

    /// <summary>audio: toggle, mute, unmute, up, down, set. obs: scene, stream, record, mute.</summary>
    public string? Op { get; set; }

    /// <summary>audio up/down step in percent.</summary>
    public int? Step { get; set; }

    /// <summary>audio set level in percent.</summary>
    public int? Level { get; set; }

    /// <summary>text: the snippet to type.</summary>
    public string? Text { get; set; }

    /// <summary>script: the command line, run by <see cref="Shell"/>.</summary>
    public string? Command { get; set; }

    /// <summary>script: cmd or powershell.</summary>
    public string? Shell { get; set; }

    public string? WorkingDir { get; set; }

    public int? TimeoutSec { get; set; }

    /// <summary>macro: steps run in order.</summary>
    public List<MacroStep>? Steps { get; set; }

    /// <summary>page and folder: the page to show.</summary>
    public string? PageId { get; set; }

    /// <summary>obs scene: the scene name. obs mute: the input name.</summary>
    public string? Scene { get; set; }

    public string? Source { get; set; }

    /// <summary>obs stream/record/mute: toggle, start or stop.</summary>
    public string? Mode { get; set; }
}

public sealed class MacroStep
{
    /// <summary>Wait this long before running <see cref="Action"/> (or as a step on its own).</summary>
    public int DelayMs { get; set; }

    public ActionSpec? Action { get; set; }
}

public static class ActionTypes
{
    public const string None = "none";
    public const string Hotkey = "hotkey";
    public const string Open = "open";
    public const string Media = "media";
    public const string Audio = "audio";
    public const string Text = "text";
    public const string Script = "script";
    public const string Macro = "macro";
    public const string Page = "page";
    public const string Folder = "folder";
    public const string Back = "back";
    public const string Obs = "obs";
    public const string NowPlaying = "nowplaying";

    /// <summary>Types the phone handles itself, without a round trip.</summary>
    public static bool IsNavigation(string type) => type is Page or Folder or Back;

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        None, Hotkey, Open, Media, Audio, Text, Script, Macro, Page, Folder, Back, Obs, NowPlaying,
    };
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = true)]
[JsonSerializable(typeof(Deck))]
internal sealed partial class DeckJsonContext : JsonSerializerContext;
