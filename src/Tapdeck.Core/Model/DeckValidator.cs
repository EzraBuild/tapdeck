using System.Text.RegularExpressions;

namespace Tapdeck.Core.Model;

/// <summary>Checks a deck before it is saved or loaded. Returns plain-language problems, empty when valid.</summary>
public static partial class DeckValidator
{
    public const int MaxLabelLength = 40;
    public const int MaxTextLength = 4000;
    public const int MaxMacroSteps = 50;
    public const int MaxDelayMs = 60_000;
    public const int MaxPages = 100;

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex ColorPattern();

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex IdPattern();

    public static IReadOnlyList<string> Validate(Deck deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        var errors = new List<string>();
        if (deck.Version != Deck.CurrentVersion)
        {
            errors.Add($"Unsupported deck version {deck.Version}.");
        }

        if (deck.Columns is < Deck.MinColumns or > Deck.MaxColumns)
        {
            errors.Add($"Columns must be {Deck.MinColumns} to {Deck.MaxColumns}.");
        }

        if (deck.Rows is < Deck.MinRows or > Deck.MaxRows)
        {
            errors.Add($"Rows must be {Deck.MinRows} to {Deck.MaxRows}.");
        }

        if (deck.Pages is null || deck.Pages.Count == 0)
        {
            errors.Add("The deck needs at least one page.");
            return errors;
        }

        if (deck.Pages.Count > MaxPages)
        {
            errors.Add($"A deck can have at most {MaxPages} pages and folders.");
        }

        if (deck.Pages[0].IsFolder)
        {
            errors.Add("The first page cannot be a folder.");
        }

        var pageIds = new HashSet<string>(StringComparer.Ordinal);
        var keyIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in deck.Pages)
        {
            if (page.Id is null || !IdPattern().IsMatch(page.Id) || !pageIds.Add(page.Id))
            {
                errors.Add($"Page \"{page.Name}\" has a missing or duplicate ID.");
            }

            if (page.Keys is null || page.Keys.Count > deck.SlotCount)
            {
                errors.Add($"Page \"{page.Name}\" has more keys than the grid holds.");
                continue;
            }

            foreach (var key in page.Keys)
            {
                if (key is null)
                {
                    continue;
                }

                if (key.Id is null || !IdPattern().IsMatch(key.Id) || !keyIds.Add(key.Id))
                {
                    errors.Add($"Key \"{key.Label}\" on page \"{page.Name}\" has a missing or duplicate ID.");
                }

                if (key.Label is null || key.Label.Length > MaxLabelLength)
                {
                    errors.Add($"Key labels can be at most {MaxLabelLength} characters (\"{key.Label}\").");
                }

                if (key.Color is not null && !ColorPattern().IsMatch(key.Color))
                {
                    errors.Add($"Key \"{key.Label}\" has an invalid colour \"{key.Color}\".");
                }

                ValidateAction(key.Action, $"Key \"{key.Label}\"", errors, allowMacro: true);
            }
        }

        foreach (var (_, key) in deck.AllKeys())
        {
            var action = key.Action;
            if (action?.Type is ActionTypes.Page or ActionTypes.Folder)
            {
                var target = action.PageId is null ? null : deck.FindPage(action.PageId);
                if (target is null)
                {
                    errors.Add($"Key \"{key.Label}\" points to a page that doesn't exist.");
                }
                else if (action.Type == ActionTypes.Folder != target.IsFolder)
                {
                    errors.Add($"Key \"{key.Label}\" must open a {(action.Type == ActionTypes.Folder ? "folder" : "page")}.");
                }
            }
        }

        return errors;
    }

    private static void ValidateAction(ActionSpec? action, string owner, List<string> errors, bool allowMacro)
    {
        if (action is null || action.Type is null || !ActionTypes.All.Contains(action.Type))
        {
            errors.Add($"{owner} has an unknown action.");
            return;
        }

        switch (action.Type)
        {
            case ActionTypes.Hotkey when string.IsNullOrWhiteSpace(action.Keys):
                errors.Add($"{owner}: choose the keys for the hotkey.");
                break;
            case ActionTypes.Open when string.IsNullOrWhiteSpace(action.Target):
                errors.Add($"{owner}: choose what to open.");
                break;
            case ActionTypes.Text when string.IsNullOrEmpty(action.Text) || action.Text.Length > MaxTextLength:
                errors.Add($"{owner}: the text must be 1 to {MaxTextLength} characters.");
                break;
            case ActionTypes.Script when string.IsNullOrWhiteSpace(action.Command):
                errors.Add($"{owner}: enter the command to run.");
                break;
            case ActionTypes.Macro:
                if (!allowMacro)
                {
                    errors.Add($"{owner}: a macro can't contain another macro.");
                    break;
                }

                if (action.Steps is null || action.Steps.Count == 0 || action.Steps.Count > MaxMacroSteps)
                {
                    errors.Add($"{owner}: a macro needs 1 to {MaxMacroSteps} steps.");
                    break;
                }

                foreach (var step in action.Steps)
                {
                    if (step.DelayMs is < 0 or > MaxDelayMs)
                    {
                        errors.Add($"{owner}: delays must be 0 to {MaxDelayMs / 1000} seconds.");
                    }

                    if (step.Action is not null)
                    {
                        if (ActionTypes.IsNavigation(step.Action.Type))
                        {
                            errors.Add($"{owner}: page and folder keys can't be macro steps.");
                        }
                        else
                        {
                            ValidateAction(step.Action, owner, errors, allowMacro: false);
                        }
                    }
                }

                break;
        }
    }
}
