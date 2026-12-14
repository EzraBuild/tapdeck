using Tapdeck.Core.Model;

namespace Tapdeck.Tests;

public class DeckValidatorTests
{
    [Fact]
    public void The_default_deck_is_valid()
    {
        Assert.Empty(DeckValidator.Validate(DefaultDeck.Create()));
    }

    [Fact]
    public void Rejects_duplicate_key_ids_and_bad_colours()
    {
        var deck = DefaultDeck.Create();
        deck.Pages[0].Keys[1]!.Id = deck.Pages[0].Keys[0]!.Id;
        deck.Pages[0].Keys[2]!.Color = "red";

        var errors = DeckValidator.Validate(deck);

        Assert.Contains(errors, e => e.Contains("duplicate ID", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("invalid colour", StringComparison.Ordinal));
    }

    [Fact]
    public void Folder_keys_must_open_a_folder_that_exists()
    {
        var deck = DefaultDeck.Create();
        deck.Pages[0].Keys[11] = new Key { Id = "f", Label = "Folder", Action = new ActionSpec { Type = ActionTypes.Folder, PageId = "home" } };
        Assert.Contains(DeckValidator.Validate(deck), e => e.Contains("must open a folder", StringComparison.Ordinal));

        deck.Pages[0].Keys[11]!.Action.PageId = "missing";
        Assert.Contains(DeckValidator.Validate(deck), e => e.Contains("doesn't exist", StringComparison.Ordinal));

        deck.Pages.Add(new Page { Id = "tools", Name = "Tools", IsFolder = true });
        deck.Pages[0].Keys[11]!.Action.PageId = "tools";
        Assert.Empty(DeckValidator.Validate(deck));
    }

    [Fact]
    public void Macros_cannot_nest_or_navigate_and_delays_are_capped()
    {
        var deck = DefaultDeck.Create();
        deck.Pages[0].Keys[11] = new Key
        {
            Id = "m",
            Label = "Macro",
            Action = new ActionSpec
            {
                Type = ActionTypes.Macro,
                Steps =
                [
                    new MacroStep { Action = new ActionSpec { Type = ActionTypes.Macro, Steps = [new MacroStep { DelayMs = 1 }] } },
                    new MacroStep { Action = new ActionSpec { Type = ActionTypes.Page, PageId = "home" } },
                    new MacroStep { DelayMs = 120_000 },
                ],
            },
        };

        var errors = DeckValidator.Validate(deck);

        Assert.Contains(errors, e => e.Contains("can't contain another macro", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("can't be macro steps", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("delays must be", StringComparison.Ordinal));
    }

    [Fact]
    public void Grid_size_and_key_count_are_checked()
    {
        var deck = DefaultDeck.Create();
        deck.Columns = 8;
        deck.Pages[0].Keys.Add(null);

        var errors = DeckValidator.Validate(deck);

        Assert.Contains(errors, e => e.StartsWith("Columns must be", StringComparison.Ordinal));
    }

    [Fact]
    public void Actions_need_their_fields()
    {
        var deck = DefaultDeck.Create();
        deck.Pages[0].Keys[11] = new Key { Id = "s", Label = "Script", Action = new ActionSpec { Type = ActionTypes.Script } };
        deck.Pages[0].Keys[10] = new Key { Id = "x", Label = "Unknown", Action = new ActionSpec { Type = "launch-missiles" } };

        var errors = DeckValidator.Validate(deck);

        Assert.Contains(errors, e => e.Contains("enter the command", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("unknown action", StringComparison.Ordinal));
    }
}
