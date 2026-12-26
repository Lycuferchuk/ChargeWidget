using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ChargeWidget;

static class Animation
{
    public static bool Enabled = true;

    /// Calls step with an eased 0..1 value; always finishes with exactly 1.
    public static void Run(Control owner, int milliseconds, Action<double> step, Action? done = null)
    {
        if (!Enabled) { step(1); done?.Invoke(); return; }
        var clock = Stopwatch.StartNew();
        var timer = new System.Windows.Forms.Timer { Interval = 10 };
        timer.Tick += (_, _) =>
        {
            double t = Math.Min(1, clock.Elapsed.TotalMilliseconds / milliseconds);
            if (!owner.IsDisposed) step(1 - Math.Pow(1 - t, 4)); // close to the WinUI "fast out, slow in" curve
            if (t < 1 && !owner.IsDisposed) return;
            timer.Dispose();
            done?.Invoke();
        };
        step(0);
        timer.Start();
    }
}

/// Borderless rounded window with an acrylic background, drawn with per-pixel alpha.
abstract class FluentWindow : Form
{
    [StructLayout(LayoutKind.Sequential)] struct AccentPolicy { public int State, Flags; public uint Color; public int Animation; }
    [StructLayout(LayoutKind.Sequential)] struct AttributeData { public int Attribute; public IntPtr Data; public int Size; }
    [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr h, ref AttributeData data);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);

    protected readonly Theme Theme = Theme.Apps;
    readonly bool _acrylic = Theme.Transparency;
    Rectangle _place;
    int _rise;
    double _slide;
    bool _leaving;

    /// When the window started to close.
    public DateTime LeftAt { get; private set; }

    protected float Zoom => DeviceDpi / 96f;
    protected int S(int v) => (int)Math.Round(v * Zoom);
    protected bool Leaving => _leaving;
    protected override bool ShowWithoutActivation => true;

    /// Topmost is set here because the TopMost property makes Windows Forms ignore ShowWithoutActivation.
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x88; return p; } // topmost | toolwindow
    }

    protected FluentWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; KeyPreview = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque, true);
    }

    protected abstract void Render(Graphics g);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2, dark = Theme.Light ? 0 : 1;
        DwmSetWindowAttribute(Handle, 33, ref round, 4);
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        if (!_acrylic) return;
        // The documented backdrop turns solid in windows without focus, and submenus never have it.
        var policy = new AccentPolicy { State = 4, Color = Theme.Light ? 0xCCF3F3F3 : 0xC4242424 }; // ABGR tint
        int size = Marshal.SizeOf<AccentPolicy>();
        var memory = Marshal.AllocHGlobal(size);
        Marshal.StructureToPtr(policy, memory, false);
        var data = new AttributeData { Attribute = 19, Data = memory, Size = size };
        SetWindowCompositionAttribute(Handle, ref data);
        Marshal.FreeHGlobal(memory);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var bmp = new Bitmap(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height), PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            if (!_acrylic) g.Clear(Theme.Solid);
            Draw.Setup(g);
            Render(g);
        }
        using var source = new BitmapDC(bmp);
        source.CopyTo(e.Graphics); // a plain copy keeps the alpha channel
    }

    protected void MoveTo(Rectangle place) { _place = place; Arrange(); Invalidate(); }
    void Arrange() => Bounds = _place with { Y = _place.Y + (int)Math.Round(S(_rise) * _slide) };

    protected void Appear(int rise, int milliseconds)
    {
        _rise = rise;
        Opacity = 0;
        Show();
        Animation.Run(this, milliseconds, t => { if (_leaving) return; Opacity = t; _slide = 1 - t; Arrange(); });
    }

    protected void Vanish()
    {
        if (_leaving) return;
        _leaving = true;
        LeftAt = DateTime.Now;
        double opacity = Opacity;
        Animation.Run(this, 100, t => Opacity = opacity * (1 - t), Close);
    }
}
