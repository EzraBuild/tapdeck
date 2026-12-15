using Microsoft.Extensions.Logging;
using Velopack;
using Velopack.Sources;

namespace Tapdeck.App.Shell;

/// <summary>
/// Checks for updates at start and every 6 hours, downloads them in the background and offers a
/// restart. Without a restart, the update is applied the next time Tapdeck starts.
/// </summary>
internal sealed class Updater : IDisposable
{
    /// <summary>Releases live on GitHub. Set TAPDECK_UPDATE_URL to a folder or URL to test other feeds.</summary>
    public const string DefaultSource = "https://github.com/EzraBuild/tapdeck";

    private static readonly TimeSpan Every = TimeSpan.FromHours(6);
    private readonly ILogger _log;
    private readonly UpdateManager? _manager;
    private readonly System.Threading.Timer _timer;
    private UpdateInfo? _ready;
    private int _checking;

    public Updater(ILogger log)
    {
        _log = log;
        var feed = Environment.GetEnvironmentVariable("TAPDECK_UPDATE_URL");
        try
        {
            _manager = string.IsNullOrWhiteSpace(feed)
                ? new UpdateManager(new GithubSource(DefaultSource, accessToken: null, prerelease: false))
                : new UpdateManager(feed);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException)
        {
            _log.LogWarning(ex, "Update feed {Feed} is not usable", feed);
        }

        _timer = new System.Threading.Timer(_ => _ = CheckAsync(), null, TimeSpan.FromSeconds(20), Every);
    }

    /// <summary>Raised when an update is downloaded and ready to install.</summary>
    public event EventHandler<string>? Ready;

    public bool IsInstalled => _manager?.IsInstalled == true;

    public string? ReadyVersion => _ready?.TargetFullRelease.Version.ToString();

    public string CurrentVersion => _manager?.CurrentVersion?.ToString() ?? typeof(Updater).Assembly.GetName().Version?.ToString(3) ?? "dev";

    /// <summary>Returns a sentence for the tray: what happened.</summary>
    public async Task<string> CheckAsync()
    {
        if (_manager is null || !_manager.IsInstalled)
        {
            return "Updates work in the installed app only.";
        }

        if (Interlocked.Exchange(ref _checking, 1) == 1)
        {
            return "Already checking for updates.";
        }

        try
        {
            var update = await _manager.CheckForUpdatesAsync();
            if (update is null)
            {
                return $"Tapdeck {CurrentVersion} is up to date.";
            }

            await _manager.DownloadUpdatesAsync(update);
            _ready = update;
            var version = update.TargetFullRelease.Version.ToString();
            Ready?.Invoke(this, version);
            return $"Tapdeck {version} is ready. Restart to install it.";
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or UnauthorizedAccessException or TaskCanceledException)
        {
            // Offline, GitHub rate limit, or no releases yet. Quietly try again later.
            _log.LogInformation("Update check failed: {Message}", ex.Message);
            return "Couldn't check for updates. Tapdeck will try again later.";
        }
        finally
        {
            Volatile.Write(ref _checking, 0);
        }
    }

    /// <summary>Installs the downloaded update and starts the new version.</summary>
    public void RestartToUpdate()
    {
        if (_manager is not null && _ready is not null)
        {
            _manager.ApplyUpdatesAndRestart(_ready);
        }
    }

    public void Dispose() => _timer.Dispose();
}
