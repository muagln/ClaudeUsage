using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace ClaudeUsageTray;

/// <summary>Draws a number (and a small fill bar) into a tray icon.</summary>
internal static class IconRenderer
{
    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    public static Color ColorFor(double percent) => percent switch
    {
        >= 90 => Color.FromArgb(0xF0, 0x50, 0x50), // red
        >= 70 => Color.FromArgb(0xF5, 0xB0, 0x30), // amber
        _ => Color.FromArgb(0xFF, 0xFF, 0xFF),     // white
    };

    /// <param name="text">Usually the percentage, e.g. "42"; "!" on error, "…" while loading.</param>
    /// <param name="percent">0–100 for the bar at the bottom, or null for no bar.</param>
    public static Icon Render(string text, double? percent, Color color)
    {
        // The tray uses the small-icon size, which scales with the display DPI (16, 20, 24, 32 …).
        int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            int barH = percent.HasValue ? Math.Max(2, size / 8) : 0;

            // Number: as big as fits.
            var textRect = new RectangleF(-1, 0, size + 2, size - barH);
            using (var font = FitFont(g, text, textRect.Size))
            using (var brush = new SolidBrush(color))
            using (var sf = new StringFormat(StringFormat.GenericTypographic)
                   { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                g.DrawString(text, font, brush, textRect, sf);
            }

            // Bar: grey track + coloured fill.
            if (percent is double p)
            {
                int y = size - barH;
                using var track = new SolidBrush(Color.FromArgb(110, 128, 128, 128));
                using var fill = new SolidBrush(color);
                g.FillRectangle(track, 0, y, size, barH);
                g.FillRectangle(fill, 0, y, (float)(size * Math.Clamp(p, 0, 100) / 100.0), barH);
            }
        }

        IntPtr h = bmp.GetHicon();
        try { return (Icon)Icon.FromHandle(h).Clone(); }
        finally { DestroyIcon(h); }
    }

    private static Font FitFont(Graphics g, string text, SizeF box)
    {
        float em = box.Height * 1.05f;
        while (true)
        {
            var f = new Font("Segoe UI", em, FontStyle.Bold, GraphicsUnit.Pixel);
            var s = g.MeasureString(text, f, PointF.Empty, StringFormat.GenericTypographic);
            if ((s.Width <= box.Width && s.Height <= box.Height * 1.25f) || em <= 6) return f;
            f.Dispose();
            em -= 0.5f;
        }
    }
}
