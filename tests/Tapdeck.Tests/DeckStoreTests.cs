using Tapdeck.Core.Model;
using Tapdeck.Core.Storage;

namespace Tapdeck.Tests;

public class DeckStoreTests
{
    [Fact]
    public void Creates_the_default_deck_on_first_run()
    {
        using var dir = new TempDir();
        var store = new DeckStore(dir.Path, new ManualTime());

        var (deck, outcome, _) = store.Load(DefaultDeck.Create);

        Assert.Equal(DeckLoadOutcome.CreatedDefault, outcome);
        Assert.Equal("home", deck.Pages[0].Id);
        Assert.True(File.Exists(store.FilePath));
    }

    [Fact]
    public void Every_save_keeps_a_backup_of_the_previous_deck()
    {
        using var dir = new TempDir();
        var time = new ManualTime();
        var store = new DeckStore(dir.Path, time);
        var (deck, _, _) = store.Load(DefaultDeck.Create);

        deck.Pages[0].Name = "Second";
        time.Advance(TimeSpan.FromSeconds(1));
        store.Save(deck);

        var backup = Assert.Single(store.Backups());
        Assert.Contains("\"Home\"", File.ReadAllText(backup), StringComparison.Ordinal);
    }

    [Fact]
    public void Recovers_from_the_newest_good_backup_when_the_deck_is_corrupt()
    {
        using var dir = new TempDir();
        var time = new ManualTime();
        var store = new DeckStore(dir.Path, time);
        var (deck, _, _) = store.Load(DefaultDeck.Create);
        deck.Pages[0].Name = "Good";
        time.Advance(TimeSpan.FromSeconds(1));
        store.Save(deck);
        time.Advance(TimeSpan.FromSeconds(1));
        store.Save(deck); // the backup taken now holds "Good"
        File.WriteAllText(store.FilePath, "{\"version\":1,\"pages\":[{\"id\":"); // power cut mid-write

        var (loaded, outcome, corruptCopy) = new DeckStore(dir.Path, time).Load(DefaultDeck.Create);

        Assert.Equal(DeckLoadOutcome.RecoveredFromBackup, outcome);
        Assert.Equal("Good", loaded.Pages[0].Name);
        Assert.True(File.Exists(corruptCopy));
    }

    [Fact]
    public void Falls_back_to_the_default_deck_when_nothing_can_be_read()
    {
        using var dir = new TempDir();
        File.WriteAllText(Path.Combine(dir.Path, "deck.json"), "garbage");

        var (deck, outcome, corruptCopy) = new DeckStore(dir.Path, new ManualTime()).Load(DefaultDeck.Create);

        Assert.Equal(DeckLoadOutcome.CorruptNoBackup, outcome);
        Assert.Equal("home", deck.Pages[0].Id);
        Assert.Equal("garbage", File.ReadAllText(corruptCopy!));
    }

    [Fact]
    public void Keeps_at_most_twenty_backups()
    {
        using var dir = new TempDir();
        var time = new ManualTime();
        var store = new DeckStore(dir.Path, time);
        var (deck, _, _) = store.Load(DefaultDeck.Create);
        for (var i = 0; i < 25; i++)
        {
            time.Advance(TimeSpan.FromSeconds(1));
            store.Save(deck);
        }

        Assert.Equal(DeckStore.BackupsKept, store.Backups().Count);
    }

    [Fact]
    public void A_deck_that_fails_validation_counts_as_corrupt()
    {
        using var dir = new TempDir();
        File.WriteAllText(Path.Combine(dir.Path, "deck.json"), "{\"version\":1,\"columns\":9,\"rows\":4,\"pages\":[]}");

        var (_, outcome, _) = new DeckStore(dir.Path, new ManualTime()).Load(DefaultDeck.Create);

        Assert.Equal(DeckLoadOutcome.CorruptNoBackup, outcome);
    }
}
