using System.Globalization;
using System.Text.Json;
using Tapdeck.Core.Model;

namespace Tapdeck.Core.Storage;

/// <summary>What happened when the deck was loaded, so the app can tell the user.</summary>
public enum DeckLoadOutcome
{
    Loaded,
    CreatedDefault,
    RecoveredFromBackup,
    CorruptNoBackup,
}

/// <summary>
/// Loads and saves deck.json. Every save keeps the previous file in backups/, so a corrupted
/// deck is replaced by the newest backup that still parses, and the bad file is kept for inspection.
/// </summary>
public sealed class DeckStore
{
    public const int BackupsKept = 20;
    private readonly string _path;
    private readonly string _backupDir;
    private readonly TimeProvider _time;
    private readonly object _gate = new();

    public DeckStore(string dataDir, TimeProvider? time = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDir);
        _path = Path.Combine(dataDir, "deck.json");
        _backupDir = Path.Combine(dataDir, "backups");
        _time = time ?? TimeProvider.System;
    }

    public string FilePath => _path;

    public string BackupDirectory => _backupDir;

    public (Deck Deck, DeckLoadOutcome Outcome, string? CorruptCopy) Load(Func<Deck> createDefault)
    {
        ArgumentNullException.ThrowIfNull(createDefault);
        lock (_gate)
        {
            if (!File.Exists(_path))
            {
                var fresh = createDefault();
                SaveLocked(fresh, backup: false);
                return (fresh, DeckLoadOutcome.CreatedDefault, null);
            }

            if (TryRead(_path, out var deck))
            {
                return (deck!, DeckLoadOutcome.Loaded, null);
            }

            var corruptCopy = Path.Combine(Path.GetDirectoryName(_path)!, $"deck.corrupt-{Stamp()}.json");
            File.Copy(_path, corruptCopy, overwrite: true);
            foreach (var backup in Backups())
            {
                if (TryRead(backup, out var restored))
                {
                    SaveLocked(restored!, backup: false);
                    return (restored!, DeckLoadOutcome.RecoveredFromBackup, corruptCopy);
                }
            }

            var fallback = createDefault();
            SaveLocked(fallback, backup: false);
            return (fallback, DeckLoadOutcome.CorruptNoBackup, corruptCopy);
        }
    }

    public void Save(Deck deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        lock (_gate)
        {
            SaveLocked(deck, backup: true);
        }
    }

    /// <summary>Backups, newest first.</summary>
    public IReadOnlyList<string> Backups() =>
        Directory.Exists(_backupDir)
            ? Directory.GetFiles(_backupDir, "deck-*.json").OrderByDescending(f => f, StringComparer.Ordinal).ToList()
            : [];

    public static string Serialize(Deck deck) => JsonSerializer.Serialize(deck, DeckJsonContext.Default.Deck);

    public static Deck? Deserialize(string json) => JsonSerializer.Deserialize(json, DeckJsonContext.Default.Deck);

    private void SaveLocked(Deck deck, bool backup)
    {
        if (backup && File.Exists(_path))
        {
            Directory.CreateDirectory(_backupDir);
            File.Copy(_path, Path.Combine(_backupDir, $"deck-{Stamp()}.json"), overwrite: true);
            foreach (var old in Backups().Skip(BackupsKept))
            {
                File.Delete(old);
            }
        }

        AtomicFile.WriteAllText(_path, Serialize(deck));
    }

    private static bool TryRead(string path, out Deck? deck)
    {
        deck = null;
        try
        {
            deck = Deserialize(File.ReadAllText(path));
            return deck is not null && DeckValidator.Validate(deck).Count == 0;
        }
        catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException)
        {
            return false;
        }
    }

    private string Stamp() => _time.GetUtcNow().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
}
