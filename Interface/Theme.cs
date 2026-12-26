using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Microsoft.Win32;

namespace ChargeWidget;

/// WinUI 3 theme resources used by the widget (names follow the WinUI ones).
sealed class Theme(bool light)
{
    static Color C(uint argb) => Color.FromArgb(unchecked((int)argb));

    public readonly bool Light = light;
    public readonly Color TextPrimary = C(light ? 0xE4000000u : 0xFFFFFFFFu);
    public readonly Color TextSecondary = C(light ? 0x9E000000u : 0xC5FFFFFFu);
    public readonly Color SubtleHover = C(light ? 0x0A000000u : 0x10FFFFFFu);
    public readonly Color SubtlePressed = C(light ? 0x06000000u : 0x0AFFFFFFu);
    public readonly Color Divider = C(light ? 0x0F000000u : 0x15FFFFFFu);
    public readonly Color Solid = C(light ? 0xFFF9F9F9u : 0xFF2C2C2Cu);
    public readonly Color Critical = C(light ? 0xFFC42B1Cu : 0xFFFF99A4u);
    public readonly Color Success = C(light ? 0xFF0F7B0Fu : 0xFF6CCB5Fu);

    /// Neutral unless there is something to act on: a low battery or charging.
    public Color Level(Reading r, Color neutral) => r.Charging ? Success : r.Level <= 20 ? Critical : neutral;

    const string Key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    static bool On(string value) => Registry.GetValue(Key, value, 0) is 1;
    public static Theme Apps => new(On("AppsUseLightTheme"));
    public static Theme Taskbar => new(On("SystemUsesLightTheme"));
    public static bool Transparency => On("EnableTransparency");
}

/// Type ramp and icon font. Sizes are in pixels at 100% scale.
static class Fonts
{
    static readonly HashSet<string> Installed = new InstalledFontCollection().Families.Select(f => f.Name).ToHashSet();
    static string Pick(string preferred, string fallback) => Installed.Contains(preferred) ? preferred : fallback;

    static readonly string Icons = Pick("Segoe Fluent Icons", "Segoe MDL2 Assets");
    static readonly string Text = Pick("Segoe UI Variable Text", "Segoe UI");

    static Font Make(string family, float size, float scale) => new(family, size * scale, GraphicsUnit.Pixel);
    public static Font Body(float scale, float size = 14) => Make(Text, size, scale);
    public static Font Icon(float scale, float size = 16) => Make(Icons, size, scale);
}

static class Draw
{
    public static readonly StringFormat Left = Format(StringAlignment.Near), Center = Format(StringAlignment.Center);
    static StringFormat Format(StringAlignment a) => new(StringFormat.GenericTypographic)
    {
        Alignment = a, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter,
        FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces
    };

    public static void Setup(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; // ClearType needs an opaque background
    }

    public static void Text(Graphics g, string text, Font font, Color color, RectangleF box, StringFormat format)
    {
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, box, format);
    }

    public static float Width(Graphics g, string text, Font font) => g.MeasureString(text, font, PointF.Empty, Left).Width;

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Fill(Graphics g, RectangleF r, float radius, Color fill)
    {
        using var path = Round(r, radius);
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
    }
}
