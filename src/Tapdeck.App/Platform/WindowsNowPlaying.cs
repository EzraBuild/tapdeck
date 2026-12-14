using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Tapdeck.Core.State;
using Windows.Media.Control;

namespace Tapdeck.App.Platform;

/// <summary>
/// Reads the current media session from Windows (the same source as the volume flyout): title,
/// artist, playing or paused, and album art saved as a small JPEG for the phone.
/// </summary>
public sealed class WindowsNowPlaying : INowPlaying, IDisposable
{
    private const int ArtSize = 256;
    private const int ArtFilesKept = 24;

    private readonly string _artDir;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private NowPlayingInfo? _current;
    private bool _disposed;

    private WindowsNowPlaying(string artDir, ILogger log)
    {
        _artDir = artDir;
        _log = log;
        Directory.CreateDirectory(artDir);
    }

    public event EventHandler? Changed;

    public NowPlayingInfo? Current => Volatile.Read(ref _current);

    /// <summary>Starts listening. Returns a provider that reports nothing if the media API isn't available.</summary>
    public static async Task<INowPlaying> StartAsync(string artDir, ILogger log)
    {
        var provider = new WindowsNowPlaying(artDir, log);
        try
        {
            provider._manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            provider._manager.CurrentSessionChanged += provider.OnSessionChanged;
            provider.Watch(provider._manager.GetCurrentSession());
            await provider.RefreshAsync();
            return provider;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or InvalidOperationException)
        {
            log.LogWarning(ex, "Windows media controls are not available; now playing is off");
            provider.Dispose();
            return new NoNowPlaying();
        }
    }

    public void Dispose()
    {
        _disposed = true;
        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnSessionChanged;
        }

        Watch(null);
        _refresh.Dispose();
    }

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
    {
        Watch(sender.GetCurrentSession());
        _ = RefreshAsync();
    }

    private void Watch(GlobalSystemMediaTransportControlsSession? session)
    {
        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnMediaChanged;
            _session.PlaybackInfoChanged -= OnPlaybackChanged;
        }

        _session = session;
        if (_session is not null)
        {
            _session.MediaPropertiesChanged += OnMediaChanged;
            _session.PlaybackInfoChanged += OnPlaybackChanged;
        }
    }

    private void OnMediaChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) => _ = RefreshAsync();

    private void OnPlaybackChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args) => _ = RefreshAsync();

    private async Task RefreshAsync()
    {
        if (_disposed)
        {
            return;
        }

        await _refresh.WaitAsync();
        try
        {
            var session = _session;
            NowPlayingInfo? next = null;
            if (session is not null)
            {
                var props = await session.TryGetMediaPropertiesAsync();
                var playing = session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                if (props is not null && !string.IsNullOrWhiteSpace(props.Title))
                {
                    var art = props.Thumbnail is null ? null : await SaveArtAsync(props.Thumbnail);
                    next = new NowPlayingInfo(props.Title.Trim(), string.IsNullOrWhiteSpace(props.Artist) ? null : props.Artist.Trim(), art, playing, session.SourceAppUserModelId);
                }
            }

            if (next != Current)
            {
                Volatile.Write(ref _current, next);
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException)
        {
            _log.LogDebug(ex, "Reading the media session failed");
        }
        finally
        {
            if (!_disposed)
            {
                _refresh.Release();
            }
        }
    }

    /// <summary>Saves the art as a 256 px JPEG named by its content hash, so phones can cache it forever.</summary>
    private async Task<string?> SaveArtAsync(Windows.Storage.Streams.IRandomAccessStreamReference thumbnail)
    {
        try
        {
            using var winrt = await thumbnail.OpenReadAsync();
            using var source = winrt.AsStreamForRead();
            using var buffer = new MemoryStream();
            await source.CopyToAsync(buffer);
            if (buffer.Length == 0 || buffer.Length > 16 * 1024 * 1024)
            {
                return null;
            }

            buffer.Position = 0;
            using var image = Image.FromStream(buffer);
            using var resized = new Bitmap(ArtSize, ArtSize);
            using (var g = Graphics.FromImage(resized))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                // Crop to a centred square, then scale.
                var side = Math.Min(image.Width, image.Height);
                var src = new Rectangle((image.Width - side) / 2, (image.Height - side) / 2, side, side);
                g.DrawImage(image, new Rectangle(0, 0, ArtSize, ArtSize), src, GraphicsUnit.Pixel);
            }

            using var jpeg = new MemoryStream();
            var encoder = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
            using var parameters = new EncoderParameters(1);
            parameters.Param[0] = new EncoderParameter(Encoder.Quality, 85L);
            resized.Save(jpeg, encoder, parameters);
            var bytes = jpeg.ToArray();
            var name = Convert.ToHexString(SHA256.HashData(bytes))[..32].ToLowerInvariant() + ".jpg";
            var path = Path.Combine(_artDir, name);
            if (!File.Exists(path))
            {
                await File.WriteAllBytesAsync(path, bytes);
                Prune();
            }

            return name;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or System.Runtime.InteropServices.ExternalException)
        {
            _log.LogDebug(ex, "Album art could not be read");
            return null;
        }
    }

    private void Prune()
    {
        foreach (var old in new DirectoryInfo(_artDir).GetFiles("*.jpg").OrderByDescending(f => f.LastWriteTimeUtc).Skip(ArtFilesKept))
        {
            try
            {
                old.Delete();
            }
            catch (IOException)
            {
                // In use by a phone download; next prune gets it.
            }
        }
    }
}
