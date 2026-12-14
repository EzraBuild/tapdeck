using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tapdeck.Core.Storage;

/// <summary>PC-side settings. Secrets (the OBS password) are stored encrypted by the Windows app, never in plain text.</summary>
public sealed class Settings
{
    public const int DefaultDeckPort = 47800;

    public int DeckPort { get; set; } = DefaultDeckPort;

    /// <summary>The adapter whose address goes in the QR code. Null picks the best one.</summary>
    public string? AdapterId { get; set; }

    /// <summary>Keep the PC's Wi-Fi awake while a deck is on screen (spike 01).</summary>
    public bool WifiKeepAwake { get; set; } = true;

    public string ObsUrl { get; set; } = "ws://127.0.0.1:4455";

    /// <summary>The OBS password, encrypted with the Windows user's key (DPAPI), base64.</summary>
    public string? ObsPasswordProtected { get; set; }

    public bool StartWithWindows { get; set; } = true;
}

public sealed class SettingsStore
{
    private readonly string _path;
    private readonly object _gate = new();
    private Settings _current;

    public SettingsStore(string dataDir)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDir);
        _path = Path.Combine(dataDir, "settings.json");
        _current = Load(_path);
    }

    public event EventHandler<Settings>? Changed;

    public Settings Current
    {
        get
        {
            lock (_gate)
            {
                return Clone(_current);
            }
        }
    }

    public void Update(Action<Settings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Settings next;
        lock (_gate)
        {
            next = Clone(_current);
            change(next);
            AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(next, SettingsJsonContext.Default.Settings));
            _current = next;
        }

        Changed?.Invoke(this, Clone(next));
    }

    private static Settings Load(string path)
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize(File.ReadAllText(path), SettingsJsonContext.Default.Settings) ?? new Settings()
                : new Settings();
        }
        catch (JsonException)
        {
            File.Copy(path, path + ".corrupt", overwrite: true);
            return new Settings();
        }
    }

    private static Settings Clone(Settings s) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(s, SettingsJsonContext.Default.Settings), SettingsJsonContext.Default.Settings)!;
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(Settings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
