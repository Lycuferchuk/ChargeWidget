using System.Drawing;

namespace ChargeWidget.Tests;

public class StripArtTests
{
    // Average of red, green and blue in a screenshot of the hovered "Show hidden icons" button
    // on a dark taskbar at 100% scale. The screenshot has noise of about two units.
    static readonly Color Taskbar = Color.FromArgb(23, 14, 12);
    const int Bare = 16, Filled = 30, Lit = 40, Noise = 5;
    static readonly int[][] Corner =
    [
        [17, 17, 27, 33, 41, 42],
        [15, 32, 35, 31, 29, 31],
        [26, 31, 31, 30, 27, 32],
        [26, 30, 29, 29, 29, 30],
        [29, 29, 30, 29, 29, 32],
        [28, 29, 29, 30, 29, 31]
    ];

    static Bitmap Hovered()
    {
        using var strip = StripArt.Paint([], 1, new Theme(false), true, false);
        var shot = new Bitmap(strip.Width, strip.Height);
        using var g = Graphics.FromImage(shot);
        g.Clear(Taskbar);
        g.DrawImageUnscaled(strip, 0, 0);
        return shot;
    }

    static int Grey(Bitmap shot, int x, int y)
    {
        var c = shot.GetPixel(x, y);
        return (c.R + c.G + c.B) / 3;
    }

    [Fact]
    public void Dark_hover_is_lit_along_the_top_edge_only()
    {
        using var shot = Hovered();
        int right = shot.Width - 1, bottom = shot.Height - 1, middle = shot.Height / 2;

        Assert.InRange(Grey(shot, 8, 0), Lit - 2, Lit + 2);
        foreach (var (x, y) in new[] { (8, 1), (8, bottom), (0, middle), (right, middle), (1, middle) })
            Assert.InRange(Grey(shot, x, y), Filled - 2, Filled + 2);
        Assert.InRange(Grey(shot, 0, bottom), Bare - 2, Bare + 2);
    }

    [Fact]
    public void Dark_hover_corner_matches_the_taskbar()
    {
        using var shot = Hovered();
        for (int y = 0; y < Corner.Length; y++)
            for (int x = 0; x < Corner[y].Length; x++)
                Assert.True(Math.Abs(Grey(shot, x, y) - Corner[y][x]) <= Noise, $"({x}, {y}): {Grey(shot, x, y)} instead of {Corner[y][x]}");
    }
}
