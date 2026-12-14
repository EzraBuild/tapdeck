using Tapdeck.Core.Model;

namespace Tapdeck.Core.Actions;

public sealed record ActionResult(bool Ok, string? Error = null)
{
    public static readonly ActionResult Success = new(true);

    public static ActionResult Fail(string error) => new(false, error);
}

/// <summary>Runs what a key is set to do. Implemented on Windows by the action engine.</summary>
public interface IActionRunner
{
    Task<ActionResult> RunAsync(Key key, CancellationToken cancellationToken);
}

/// <summary>Used before the action engine exists, and in tests that only care about the protocol.</summary>
public sealed class RecordingActionRunner : IActionRunner
{
    private readonly List<string> _pressed = [];

    public IReadOnlyList<string> Pressed
    {
        get
        {
            lock (_pressed)
            {
                return _pressed.ToList();
            }
        }
    }

    public Func<Key, ActionResult> Result { get; set; } = _ => ActionResult.Success;

    public Task<ActionResult> RunAsync(Key key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        lock (_pressed)
        {
            _pressed.Add(key.Id);
        }

        return Task.FromResult(Result(key));
    }
}
