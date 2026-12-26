using System.Drawing.Drawing2D;

namespace ChargeWidget;

static class Preview
{
    /// Renders icons and the strip with sample data, to check drawing without touching the taskbar.
    public static void Render(string file)
    {
        Shown[] samples = [
            new(new("a", "MCHOSE A7 V2 Ultra+", DeviceKind.Mouse, 93, false), DateTime.Now, false),
            new(new("b", "Клавіатура 2.4 ГГц", DeviceKind.Keyboard, 34, false), DateTime.Now, true),
            new(new("c", "Buds2 Pro", DeviceKind.Headphones, 15, false, "15% / 40%"), DateTime.Now, false),
            new(new("d", "Геймпад", DeviceKind.Gamepad, 100, true), DateTime.Now, false),
            new(new("e", "Клавіатура", DeviceKind.Keyboard, null, false), DateTime.Now, true)];
        static Shown Charging(Shown s) => s with { Reading = s.Reading with { Charging = true }, Stale = false };
        static Shown Asleep(Shown s) => s with { Stale = true };
        using var sheet = new Bitmap(760, 540);
        using var g = Graphics.FromImage(sheet);
        g.Clear(Color.FromArgb(28, 28, 28));
        g.FillRectangle(Brushes.WhiteSmoke, 380, 0, 380, 400);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        Shown[][] sets = [[samples[0], samples[1]], [samples[0], samples[3]], [samples[2], samples[4]], [samples[2]]];
        for (int i = 0; i < sets.Length; i++)
            for (int v = 0; v < 4; v++)
            {
                int size = v % 2 == 0 ? 16 : 24;
                using var icon = TrayArt.Tray(sets[i], size, new Theme(v > 1));
                g.DrawImage(icon, 10 + v * 190, 8 + i * 98, 96, 96);
                g.DrawImage(icon, 130 + v * 190, 40 + i * 98, size, size);
            }
        foreach (bool light in new[] { false, true })
        {
            using var strip = StripArt.Paint([Charging(samples[0]), Asleep(samples[0]), Asleep(samples[1]), Asleep(samples[2]), Asleep(samples[3] with { Reading = samples[3].Reading with { Charging = false } })], 1, new Theme(light), true, false);
            g.FillRectangle(light ? Brushes.WhiteSmoke : Brushes.Black, 350, light ? 480 : 420, 400, 48);
            g.DrawImage(strip, 356, light ? 486 : 426, strip.Width, strip.Height);
        }
        sheet.Save(file);
    }
}
