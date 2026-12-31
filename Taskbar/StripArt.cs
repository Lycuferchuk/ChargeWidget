using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace ChargeWidget;

/// Draws the contents of the taskbar strip: an icon with a percentage for every device.
static class StripArt
{
    public static Bitmap Paint(IReadOnlyList<Shown> devices, float scale, Theme theme, bool hot, bool pressed)
    {
        using var icons = Fonts.Icon(scale);
        using var font = Fonts.Body(scale, 13);

        var parts = new List<(string Text, Font Font, Color Color, float X)>();
        var marks = new List<Action<Graphics>>();
        float x = 8 * scale;
        using (var g = Graphics.FromHwnd(0))
        {
            void Add(string text, Font f, Color c, float gapAfter)
            {
                parts.Add((text, f, c, x));
                x += Draw.Width(g, text, f) + gapAfter * scale;
            }
            if (devices.Count == 0) Add("\uE702", icons, theme.TextPrimary, 0);
            for (int i = 0; i < devices.Count; i++)
            {
                if (i > 0) x += 12 * scale;
                var r = devices[i].Reading;
                var ink = r.Charging ? theme.TextPrimary : theme.Level(r, theme.TextPrimary);
                float icon = (float)Math.Round(x);
                if (r.Charging) marks.Add(g => Bolt(g, icon + 9 * scale, scale, theme.Success));
                else if (devices[i].Stale) marks.Add(g => Sleep(g, icon, scale, ink));
                Add(TrayArt.Glyph(r.Kind), icons, ink, 6);
                if (r.Level != null || !r.Charging) Add(r.Level is { } level ? level + "%" : "–", font, ink, 0);
            }
        }

        var bmp = new Bitmap((int)Math.Ceiling(x + 8 * scale), (int)Math.Round(40 * scale), PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(1, 128, 128, 128)); // fully transparent pixels would not receive the mouse
            Draw.Setup(g);
            if (hot) Plate(g, bmp.Size, scale, theme, pressed);
        }
        // The content has its own layer, so that a mark can cut into an icon without cutting the plate.
        using var layer = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(layer))
        {
            Draw.Setup(g);
            // Whole pixels keep the thin strokes sharp. The second pass makes up for GDI+ smoothing, which
            // leaves one pixel wide lines grey next to the taskbar's own icons.
            g.PixelOffsetMode = PixelOffsetMode.None;
            foreach (var p in parts)
                for (int pass = 0; pass < 2; pass++)
                    Draw.Text(g, p.Text, p.Font, p.Color, new RectangleF((float)Math.Round(p.X), 0, bmp.Width, bmp.Height), Draw.Left);
            foreach (var mark in marks) mark(g);
        }
        using (var g = Graphics.FromImage(bmp)) g.DrawImageUnscaled(layer, 0, 0);
        return bmp;
    }

    /// The same plate as under the neighbouring taskbar buttons.
    static void Plate(Graphics g, Size size, float k, Theme theme, bool pressed)
    {
        var plate = new RectangleF(PointF.Empty, size);
        // The dark hover is measured from the taskbar. It is a step lower than there, because
        // the almost transparent background under the plate adds one.
        var fill = theme.Light ? Color.FromArgb(pressed ? 90 : 160, 255, 255, 255) : pressed ? theme.SubtlePressed : Color.FromArgb(13, 255, 255, 255);
        Draw.Fill(g, plate, 4 * k, fill);

        float line = theme.Light ? 1 : Math.Max(1, (float)Math.Round(k));
        var edge = RectangleF.Inflate(plate, -line / 2, -line / 2);
        using var path = Draw.Round(edge, 4 * k - line / 2);
        if (theme.Light)
        {
            using var outline = new Pen(theme.Divider, line);
            g.DrawPath(outline, path);
            return;
        }
        // On a dark taskbar only the top edge is lit, and the light fades out where the corners turn down.
        var lit = Color.FromArgb(12, 255, 255, 255);
        var unlit = Color.FromArgb(0, 255, 255, 255);
        using var light = new LinearGradientBrush(plate, lit, unlit, LinearGradientMode.Vertical)
        {
            InterpolationColors = new ColorBlend
            {
                Colors = [lit, lit, unlit, unlit],
                Positions = [0, line / plate.Height, 2 * line / plate.Height, 1]
            }
        };
        using var pen = new Pen(light, line);
        g.DrawPath(pen, path);
    }

    /// Two letters z in the upper right corner of the device icon, with the icon's lines cut away around them.
    static void Sleep(Graphics g, float x, float k, Color color)
    {
        PointF[] Z(float left, float top, float size) =>
        [
            new(x + left * k, top * k), new(x + (left + size) * k, top * k),
            new(x + left * k, (top + size) * k), new(x + (left + size) * k, (top + size) * k)
        ];
        PointF[][] letters = [Z(9, 13, 3), Z(13, 7, 4)];
        using var none = new SolidBrush(Color.Transparent);
        g.CompositingMode = CompositingMode.SourceCopy;
        foreach (var z in letters)
            g.FillRectangle(none, z[0].X - 2 * k, z[0].Y - 2 * k, z[3].X - z[0].X + 4 * k, z[3].Y - z[0].Y + 3.5f * k);
        g.CompositingMode = CompositingMode.SourceOver;
        using var pen = new Pen(color, 1.25f * k);
        foreach (var z in letters) g.DrawLines(pen, z);
    }

    /// Bolt in the lower right corner of the device icon, with the icon's lines cut away around it.
    static void Bolt(Graphics g, float x, float k, Color color)
    {
        PointF[] shape = [new(5, 0), new(0, 7), new(3, 7), new(2, 12), new(7.5f, 4.5f), new(4.3f, 4.5f)];
        var points = shape.Select(p => new PointF(x + p.X * k, (18 + p.Y) * k)).ToArray();
        using var gap = new Pen(Color.Transparent, 3.5f * k) { LineJoin = LineJoin.Round };
        using var none = new SolidBrush(Color.Transparent);
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawPolygon(gap, points);
        g.FillPolygon(none, points);
        g.CompositingMode = CompositingMode.SourceOver;
        using var brush = new SolidBrush(color);
        g.FillPolygon(brush, points);
    }
}
