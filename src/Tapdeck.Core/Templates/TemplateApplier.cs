using System.Security.Cryptography;
using Tapdeck.Core.Model;
using Tapdeck.Core.Storage;

namespace Tapdeck.Core.Templates;

public sealed record ApplyResult(Deck? Deck, string? FirstPageId, string? Error);

/// <summary>Adds a template to a deck (as new pages) or replaces the deck with it.</summary>
public static class TemplateApplier
{
    public static ApplyResult Apply(Deck deck, Template template, bool replace)
    {
        ArgumentNullException.ThrowIfNull(deck);
        ArgumentNullException.ThrowIfNull(template);
        if (deck.SlotCount < Template.SlotsNeeded)
        {
            return new ApplyResult(null, null, $"Templates need at least {Template.SlotsNeeded} keys per page. Make the grid bigger (3 \u00d7 4 or more) first.");
        }

        // Work on copies: fresh IDs for every page and key, and folder links remapped to them.
        var copy = Clone(deck);
        var pages = template.Pages.Select(p => ClonePage(p)).ToList();
        var pageIds = pages.ToDictionary(p => p.Id, _ => NewId("p"), StringComparer.Ordinal);
        foreach (var page in pages)
        {
            page.Id = pageIds[page.Id];
            for (var i = 0; i < page.Keys.Count; i++)
            {
                if (page.Keys[i] is not { } key)
                {
                    continue;
                }

                key.Id = NewId("k");
                if (key.Action.PageId is { } target && pageIds.TryGetValue(target, out var mapped))
                {
                    key.Action.PageId = mapped;
                }
            }

            while (page.Keys.Count < copy.SlotCount)
            {
                page.Keys.Add(null);
            }
        }

        var top = pages.Where(p => !p.IsFolder).ToList();
        var folders = pages.Where(p => p.IsFolder).ToList();
        if (replace)
        {
            copy.Pages = [.. top, .. folders];
        }
        else
        {
            var existingTop = copy.Pages.Where(p => !p.IsFolder).ToList();
            var existingFolders = copy.Pages.Where(p => p.IsFolder).ToList();
            copy.Pages = [.. existingTop, .. top, .. existingFolders, .. folders];
        }

        var errors = DeckValidator.Validate(copy);
        return errors.Count == 0
            ? new ApplyResult(copy, top.FirstOrDefault()?.Id, null)
            : new ApplyResult(null, null, string.Join(" ", errors));
    }

    private static Deck Clone(Deck deck) => DeckStore.Deserialize(DeckStore.Serialize(deck))!;

    private static Page ClonePage(Page page)
    {
        var holder = new Deck { Columns = 5, Rows = 6, Pages = [page] };
        return Clone(holder).Pages[0];
    }

    private static string NewId(string prefix) =>
        prefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToLowerInvariant();
}
