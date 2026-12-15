using Tapdeck.Core.Model;
using Tapdeck.Core.Templates;

namespace Tapdeck.Tests;

public class TemplateTests
{
    [Fact]
    public void Ships_the_four_templates_from_the_brief()
    {
        Assert.Equal(["streamer", "developer", "meetings", "music"], TemplateCatalog.All.Select(t => t.Id));
    }

    [Theory]
    [InlineData("streamer")]
    [InlineData("developer")]
    [InlineData("meetings")]
    [InlineData("music")]
    public void Every_template_adds_cleanly_to_the_default_deck(string id)
    {
        var deck = DefaultDeck.Create();
        var template = TemplateCatalog.Find(id)!;

        var result = TemplateApplier.Apply(deck, template, replace: false);

        Assert.Null(result.Error);
        Assert.Empty(DeckValidator.Validate(result.Deck!));
        Assert.Equal("home", result.Deck!.Pages[0].Id);
        Assert.Equal(template.Pages.Count + 1, result.Deck.Pages.Count);
        Assert.NotNull(result.Deck.FindPage(result.FirstPageId!));
        // The original deck is untouched.
        Assert.Single(deck.Pages);
    }

    [Fact]
    public void Applying_twice_gives_fresh_ids_and_folders_point_at_their_own_copy()
    {
        var deck = DefaultDeck.Create();
        var meetings = TemplateCatalog.Find("meetings")!;

        var once = TemplateApplier.Apply(deck, meetings, replace: false).Deck!;
        var twice = TemplateApplier.Apply(once, meetings, replace: false).Deck!;

        Assert.Empty(DeckValidator.Validate(twice));
        var keyIds = twice.AllKeys().Select(x => x.Key.Id).ToList();
        Assert.Equal(keyIds.Count, keyIds.Distinct(StringComparer.Ordinal).Count());
        foreach (var (_, key) in twice.AllKeys().Where(x => x.Key.Action.Type == ActionTypes.Folder))
        {
            Assert.True(twice.FindPage(key.Action.PageId!)!.IsFolder);
        }
    }

    [Fact]
    public void Replace_keeps_the_grid_size_and_only_the_template()
    {
        var deck = DefaultDeck.Create();
        deck.Columns = 4;
        deck.Rows = 5;
        foreach (var page in deck.Pages)
        {
            while (page.Keys.Count < 20)
            {
                page.Keys.Add(null);
            }
        }

        var result = TemplateApplier.Apply(deck, TemplateCatalog.Find("music")!, replace: true);

        var page0 = Assert.Single(result.Deck!.Pages);
        Assert.Equal("Music", page0.Name);
        Assert.Equal(20, page0.Keys.Count);
        Assert.Equal(4, result.Deck.Columns);
    }

    [Fact]
    public void Refuses_a_grid_smaller_than_twelve_keys()
    {
        var deck = DefaultDeck.Create();
        deck.Rows = 3;
        deck.Pages[0].Keys.RemoveRange(9, 3);

        var result = TemplateApplier.Apply(deck, TemplateCatalog.Find("music")!, replace: false);

        Assert.Null(result.Deck);
        Assert.Contains("at least 12", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Lenso_keys_call_its_local_api_and_never_reach_the_phone_as_commands()
    {
        var streamer = TemplateCatalog.Find("streamer")!;
        var lenso = streamer.Pages.Single(p => p.IsFolder);
        var on = lenso.Keys.First(k => k?.Label == "Camera on")!;

        Assert.Equal(ActionTypes.Script, on.Action.Type);
        Assert.Contains("https://localhost:8443/api/cmd", on.Action.Command, StringComparison.Ordinal);
        Assert.Contains("{\\\"action\\\":\\\"start\\\"}", on.Action.Command, StringComparison.Ordinal);
        Assert.DoesNotContain("8443", Tapdeck.Core.Protocol.Outbound.Deck(Tapdeck.Core.Protocol.PhoneView.From(new Deck { Pages = [.. streamer.Pages] })), StringComparison.Ordinal);
    }

    [Fact]
    public void Meeting_folders_use_each_apps_own_shortcuts()
    {
        var meetings = TemplateCatalog.Find("meetings")!;
        var teams = meetings.Pages.Single(p => p.Name == "Teams");
        Assert.Equal("ctrl+shift+m", teams.Keys.First(k => k?.Label == "Teams mute")!.Action.Keys);
        Assert.Equal("back", teams.Keys[0]!.Action.Type);
    }
}
