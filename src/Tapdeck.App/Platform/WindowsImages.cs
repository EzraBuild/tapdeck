using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Tapdeck.Core.Server;

namespace Tapdeck.App.Platform;

/// <summary>Key icons from pictures and apps, via GDI+. Output is always a PNG of at most 256 px.</summary>
public sealed class WindowsImages : IImageProcessor
{
    private const int Max = 256;

    public (byte[]? Png, string? Error) Normalize(byte[] input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (LooksLikeSvg(input))
        {
            // SVG can carry scripts; a picture format can't.
            return (null, "SVG isn't supported. Use a PNG, JPEG or GIF.");
        }

        try
        {
            using var stream = new MemoryStream(input);
            using var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
            return (ToPng(image), null);
        }
        catch (ArgumentException)
        {
            return (null, "That file isn't a picture Tapdeck can read. Use a PNG, JPEG or GIF.");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return (null, "That picture is damaged or uses a format Windows can't read.");
        }
    }

    public (byte[]? Png, string? Error) FromApp(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var file = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
        if (!File.Exists(file))
        {
            return (null, $"Can't find {Path.GetFileName(file)}.");
        }

        try
        {
            using var icon = Icon.ExtractAssociatedIcon(file);
            if (icon is null)
            {
                return (null, "That app has no icon.");
            }

            using var bitmap = icon.ToBitmap();
            return (ToPng(bitmap), null);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return (null, "Windows couldn't read that app's icon.");
        }
    }

    private static byte[] ToPng(Image image)
    {
        var scale = Math.Min(1.0, (double)Max / Math.Max(image.Width, image.Height));
        var width = Math.Max(1, (int)Math.Round(image.Width * scale));
        var height = Math.Max(1, (int)Math.Round(image.Height * scale));
        using var resized = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(resized))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            g.DrawImage(image, 0, 0, width, height);
        }

        using var output = new MemoryStream();
        resized.Save(output, ImageFormat.Png);
        return output.ToArray();
    }

    private static bool LooksLikeSvg(byte[] input)
    {
        var head = System.Text.Encoding.UTF8.GetString(input, 0, Math.Min(input.Length, 512)).TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        return head.StartsWith("<svg", StringComparison.OrdinalIgnoreCase)
            || (head.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) && head.Contains("<svg", StringComparison.OrdinalIgnoreCase));
    }
}
