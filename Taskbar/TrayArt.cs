using System.Drawing.Drawing2D;

namespace ChargeWidget;

static class TrayArt
{
    public static string Glyph(DeviceKind k) => k switch
    {
        DeviceKind.Mouse => "\uE962",
        DeviceKind.Keyboard => "\uE92E",
        DeviceKind.Headphones => "\uE7F6",
        DeviceKind.Gamepad => "\uE7FC",
        _ => "\uE702"
    };

    // A tray icon is only 16x16 at 100% scale, too small for font rendering of a glyph and a number
    // side by side, so both are drawn from hand-made pixel maps on a 16x16 grid.
    static readonly string[] MouseMap = [".###.", "#.#.#", "#.#.#", "#...#", "#...#", "#...#", ".###."];
    static readonly string[] KeyboardMap = [".....", "#.#.#", ".....", "#.#.#", ".....", "#####", "....."];
    static readonly string[] HeadphonesMap = [".###.", "#...#", "#...#", "##.##", "##.##", "##.##", "....."];
    static readonly string[] GamepadMap = [".....", ".###.", "#####", "#.#.#", "#####", "#...#", "....."];
    static readonly string[] BluetoothMap = ["..#..", "#.##.", ".###.", "..#..", ".###.", "#.##.", "..#.."];
    static readonly string[] HundredMap = [".#.###.###", "##.#.#.#.#", ".#.#.#.#.#", ".#.#.#.#.#", ".#.#.#.#.#", ".#.#.#.#.#", ".#.###.###"];
    static readonly string[] UnknownMap = ["....", "....", "....", "####", "....", "....", "...."];
    static readonly string[] BoltMap = ["...#", "..#.", ".##.", "####", ".##.", ".#..", "#..."];
    static readonly string[][] Digits =
    [
        [".##.", "#..#", "#..#", "#..#", "#..#", "#..#", ".##."],
        ["..#.", ".##.", "..#.", "..#.", "..#.", "..#.", ".###"],
        [".##.", "#..#", "...#", "..#.", ".#..", "#...", "####"],
        ["###.", "...#", "...#", ".##.", "...#", "...#", "###."],
        ["...#", "..##", ".#.#", "#..#", "####", "...#", "...#"],
        ["####", "#...", "###.", "...#", "...#", "#..#", ".##."],
        [".##.", "#...", "#...", "###.", "#..#", "#..#", ".##."],
        ["####", "...#", "...#", "..#.", "..#.", ".#..", ".#.."],
        [".##.", "#..#", "#..#", ".##.", "#..#", "#..#", ".##."],
        [".##.", "#..#", "#..#", ".###", "...#", "...#", ".##."],
    ];

    /// One icon for up to two devices: a row per device with its symbol (coloured when low or charging) and percentage.
    public static Bitmap Tray(IReadOnlyList<Shown> devices, int size, Theme theme)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.ScaleTransform(size / 16f, size / 16f);
        for (int i = 0; i < devices.Count; i++)
        {
            var r = devices[i].Reading;
            int y = devices.Count == 1 ? 4 : i * 9;
            var ink = devices[i].Stale ? theme.TextSecondary : theme.TextPrimary;
            using var symbol = new SolidBrush(theme.Level(r, ink));
            using var text = new SolidBrush(ink);
            Pixels(g, r.Kind switch
            {
                DeviceKind.Mouse => MouseMap,
                DeviceKind.Keyboard => KeyboardMap,
                DeviceKind.Headphones => HeadphonesMap,
                DeviceKind.Gamepad => GamepadMap,
                _ => BluetoothMap
            }, symbol, 0, y);
            if (r.Level is not { } level) Pixels(g, r.Charging ? BoltMap : UnknownMap, r.Charging ? symbol : text, 9, y);
            else if (level >= 100) Pixels(g, HundredMap, text, 6, y);
            else
            {
                if (level >= 10) Pixels(g, Digits[level / 10], text, 7, y);
                Pixels(g, Digits[level % 10], text, 12, y);
            }
        }
        return bmp;
    }

    static void Pixels(Graphics g, string[] map, Brush brush, int x, int y)
    {
        for (int row = 0; row < map.Length; row++)
            for (int col = 0; col < map[row].Length; col++)
                if (map[row][col] == '#') g.FillRectangle(brush, x + col, y + row, 1, 1);
    }
}
