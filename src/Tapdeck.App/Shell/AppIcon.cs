using System.Drawing.Drawing2D;

namespace Tapdeck.App.Shell;

/// <summary>Draws the tray icon: a 2x2 grid of rounded keys, one lit in the accent colour.</summary>
internal static class AppIcon
{
    public static Icon Load()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var key = new SolidBrush(Color.FromArgb(0xF2, 0xF2, 0xF2));
            using var lit = new SolidBrush(Color.FromArgb(0x3D, 0xDC, 0x84));
            var cells = new[] { (2, 2), (17, 2), (2, 17), (17, 17) };
            for (var i = 0; i < cells.Length; i++)
            {
                using var path = Rounded(new Rectangle(cells[i].Item1, cells[i].Item2, 13, 13), 3);
                g.FillPath(i == 1 ? lit : key, path);
            }
        }

        var handle = bitmap.GetHicon();
        return Icon.FromHandle(handle);
    }

    private static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
