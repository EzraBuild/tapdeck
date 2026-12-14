using System.Text.Json;
using System.Text.Json.Serialization;
using Tapdeck.Core.Model;

namespace Tapdeck.Core.Protocol;

/// <summary>A message from the phone. Unknown or malformed messages parse to null.</summary>
public abstract record Inbound
{
    public const int MaxBytes = 4096;

    public static Inbound? Parse(ReadOnlySpan<byte> json)
    {
        if (json.Length == 0 || json.Length > MaxBytes)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json.ToArray());
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("t", out var t) || t.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            return t.GetString() switch
            {
                "hello" => new HelloMessage(Int(root, "v"), Str(root, "device"), Str(root, "key")),
                "pair" => new PairMessage(Int(root, "v"), Str(root, "code"), Str(root, "name")),
                "press" => Str(root, "k") is { } k ? new PressMessage(k, Int(root, "s")) : null,
                "ping" => new PingMessage(Int(root, "s")),
                "visible" => new VisibleMessage(root.TryGetProperty("on", out var on) && on.ValueKind == JsonValueKind.True),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Str(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int Int(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;
}

public sealed record HelloMessage(int Version, string? Device, string? Key) : Inbound;

public sealed record PairMessage(int Version, string? Code, string? Name) : Inbound;

public sealed record PressMessage(string KeyId, int Seq) : Inbound;

public sealed record PingMessage(int Seq) : Inbound;

public sealed record VisibleMessage(bool On) : Inbound;

/// <summary>Live state of one key. Null fields mean "as configured".</summary>
public sealed record KeyState
{
    /// <summary>Lit: mic muted, OBS live, current scene.</summary>
    public bool? On { get; init; }

    /// <summary>Greyed out, with <see cref="Reason"/> saying why (OBS not running).</summary>
    public bool? Disabled { get; init; }

    public string? Reason { get; init; }

    /// <summary>Replaces the label (track name).</summary>
    public string? Label { get; init; }

    /// <summary>Second line under the label (artist).</summary>
    public string? Sub { get; init; }

    /// <summary>Replaces the icon with an image URL on this PC (album art).</summary>
    public string? Image { get; init; }

    /// <summary>Replaces the built-in icon ("builtin:pause" while music plays).</summary>
    public string? Icon { get; init; }

    /// <summary>The last press failed, and why. Cleared by the next success.</summary>
    public string? Error { get; init; }
}

/// <summary>What the phone needs to draw the deck. No commands, paths or scripts.</summary>
public sealed record PhoneDeck(int Columns, int Rows, IReadOnlyList<PhonePage> Pages);

public sealed record PhonePage(string Id, string Name, bool Folder, IReadOnlyList<PhoneKey?> Keys);

/// <summary>Kind is action, page, folder or back. Target is the page ID for page and folder.</summary>
public sealed record PhoneKey(string Id, string Label, string? Icon, string? Color, string Kind, string? Target);

public sealed record PcInfo(string Name, string? LocalName, int Port);

public static class Outbound
{
    public static string Welcome(string deviceId, PhoneDeck deck, IReadOnlyDictionary<string, KeyState> states, PcInfo pc) =>
        Serialize(new WelcomeOut("welcome", ProtocolInfo.Version, deviceId, deck, states, pc), OutboundJsonContext.Default.WelcomeOut);

    public static string Paired(string deviceId, string key) =>
        Serialize(new PairedOut("paired", deviceId, key), OutboundJsonContext.Default.PairedOut);

    public static string Denied(string reason, string message) =>
        Serialize(new DeniedOut("denied", reason, message), OutboundJsonContext.Default.DeniedOut);

    public static string Ack(int seq, bool ok, string? error) =>
        Serialize(new AckOut("ack", seq, ok, error), OutboundJsonContext.Default.AckOut);

    public static string Pong(int seq) => Serialize(new PongOut("pong", seq), OutboundJsonContext.Default.PongOut);

    public static string Deck(PhoneDeck deck) => Serialize(new DeckOut("deck", deck), OutboundJsonContext.Default.DeckOut);

    public static string States(IReadOnlyDictionary<string, KeyState> states) =>
        Serialize(new StatesOut("state", states), OutboundJsonContext.Default.StatesOut);

    public static string Revoked() => Serialize(new SimpleOut("revoked"), OutboundJsonContext.Default.SimpleOut);

    public static string Navigate(string pageId) => Serialize(new NavigateOut("nav", pageId), OutboundJsonContext.Default.NavigateOut);

    private static string Serialize<T>(T value, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info) =>
        JsonSerializer.Serialize(value, info);
}

/// <summary>Builds the phone's view of a deck.</summary>
public static class PhoneView
{
    public static PhoneDeck From(Deck deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        var pages = deck.Pages.Select(p => new PhonePage(
            p.Id,
            p.Name,
            p.IsFolder,
            Enumerable.Range(0, deck.SlotCount)
                .Select(i => i < p.Keys.Count && p.Keys[i] is { } k ? ToPhone(k) : null)
                .ToList()))
            .ToList();
        return new PhoneDeck(deck.Columns, deck.Rows, pages);
    }

    private static PhoneKey ToPhone(Key key)
    {
        var type = key.Action?.Type ?? ActionTypes.None;
        var kind = type switch
        {
            ActionTypes.Page => "page",
            ActionTypes.Folder => "folder",
            ActionTypes.Back => "back",
            _ => "action",
        };
        var target = kind is "page" or "folder" ? key.Action!.PageId : null;
        return new PhoneKey(key.Id, key.Label, key.Icon, key.Color, kind, target);
    }
}

internal sealed record WelcomeOut(string T, int V, string Device, PhoneDeck Deck, IReadOnlyDictionary<string, KeyState> States, PcInfo Pc);

internal sealed record PairedOut(string T, string Device, string Key);

internal sealed record DeniedOut(string T, string Reason, string Message);

internal sealed record AckOut(string T, int S, bool Ok, string? Error);

internal sealed record PongOut(string T, int S);

internal sealed record DeckOut(string T, PhoneDeck Deck);

internal sealed record StatesOut(string T, IReadOnlyDictionary<string, KeyState> States);

internal sealed record SimpleOut(string T);

internal sealed record NavigateOut(string T, string Page);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(WelcomeOut))]
[JsonSerializable(typeof(PairedOut))]
[JsonSerializable(typeof(DeniedOut))]
[JsonSerializable(typeof(AckOut))]
[JsonSerializable(typeof(PongOut))]
[JsonSerializable(typeof(DeckOut))]
[JsonSerializable(typeof(StatesOut))]
[JsonSerializable(typeof(SimpleOut))]
[JsonSerializable(typeof(NavigateOut))]
internal sealed partial class OutboundJsonContext : JsonSerializerContext;
