using System.Runtime.InteropServices;

namespace ChargeWidget;

/// Wide widget that lives inside the taskbar window, to the left of the tray. Draggable along the taskbar.
sealed class Strip : NativeWindow, IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Blend { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint relation);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, IntPtr pos, ref Size size, IntPtr dc, ref Point src, int key, ref Blend blend, int flags);
    [DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr h);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [StructLayout(LayoutKind.Sequential)] struct TrackMouse { public int Size, Flags; public IntPtr Window; public int HoverTime; }
    [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref TrackMouse track);

    readonly System.Windows.Forms.Timer _follow = new() { Interval = 500 };
    IReadOnlyList<Shown> _devices = [];
    IntPtr _taskbar, _tray;
    Rectangle _bounds;      // screen coordinates
    Size _size;
    float _dpi;
    bool _hot, _pressed, _dragging;
    int _pressX, _pressLeft;

    /// Distance between the strip and the tray, in pixels.
    public int Offset;
    public event Action? MenuRequested, Dragged;
    public Rectangle Bounds => _bounds;

    public Strip() => _follow.Tick += (_, _) => { if (Handle == 0) Attach(); else if (!_dragging) Place(); };

    /// (Re)creates the window inside the current taskbar; also used after Explorer restarts.
    public void Attach()
    {
        _follow.Start();
        if (Handle != 0) DestroyHandle();
        _taskbar = FindWindowExW(0, 0, "Shell_TrayWnd", null);
        if (_taskbar == 0) return; // the timer tries again
        _tray = FindWindowExW(_taskbar, 0, "TrayNotifyWnd", null);
        try
        {
            CreateHandle(new CreateParams
            {
                Caption = "ChargeWidget strip",
                Parent = _taskbar,
                Style = unchecked((int)0x54000000),  // child | visible | clipsiblings
                ExStyle = 0x08080000                 // layered | noactivate
            });
        }
        catch (System.ComponentModel.Win32Exception) { return; } // Explorer is restarting; the timer tries again
        _bounds = default;
        _hot = _pressed = _dragging = false;
        Render();
    }

    public void Show(IReadOnlyList<Shown> devices)
    {
        _devices = devices;
        if (Handle == 0) Attach(); else Render();
    }

    void Place(int? wantedLeft = null)
    {
        if (!GetWindowRect(_taskbar, out var bar)) return;
        int right = GetWindowRect(_tray, out var tray) && tray.Left > bar.Left ? tray.Left : bar.Right;
        int limit = right - _size.Width;
        int left = Math.Clamp(wantedLeft ?? limit - Offset, bar.Left, Math.Max(bar.Left, limit));
        if (wantedLeft != null) Offset = limit - left;
        if (GetDpiForWindow(_taskbar) != _dpi) { Render(); return; }
        var place = new Rectangle(left, bar.Top + (bar.Bottom - bar.Top - _size.Height) / 2, _size.Width, _size.Height);
        // The taskbar puts its own content on top when it rebuilds itself, so being topmost is checked too.
        if (place == _bounds && GetWindow(Handle, 3) == 0) return;
        SetWindowPos(Handle, 0, place.X - bar.Left, place.Y - bar.Top, 0, 0, 0x11); // nosize | noactivate
        _bounds = place;
    }

    void Render()
    {
        if (Handle == 0) return;
        _dpi = GetDpiForWindow(_taskbar);
        using var bmp = StripArt.Paint(_devices, _dpi / 96f, Theme.Taskbar, _hot, _pressed);
        _size = bmp.Size;
        using var source = new BitmapDC(bmp);
        var origin = Point.Empty;
        var blend = new Blend { Alpha = 255, Format = 1 };
        if (!UpdateLayeredWindow(Handle, 0, 0, ref _size, source.Handle, ref origin, 0, ref blend, 2)) Log.Write("UpdateLayeredWindow failed");
        if (!_dragging) Place();
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case 0x201: // button down
                _pressed = true; _pressX = Cursor.Position.X; _pressLeft = _bounds.Left;
                SetCapture(Handle);
                Render();
                return;
            case 0x200: // move
                if (!_hot)
                {
                    var track = new TrackMouse { Size = Marshal.SizeOf<TrackMouse>(), Flags = 2, Window = Handle }; // report leaving
                    _hot = TrackMouseEvent(ref track);
                    Render();
                }
                int dx = Cursor.Position.X - _pressX;
                if (_pressed && !_dragging && Math.Abs(dx) > SystemInformation.DragSize.Width) _dragging = true;
                if (_dragging) Place(_pressLeft + dx);
                return;
            case 0x2A3: // mouse left
                _hot = false;
                Render();
                return;
            case 0x202: // button up
                bool click = _pressed && !_dragging, drop = _dragging;
                _pressed = _dragging = false;
                ReleaseCapture();
                Render();
                if (click) MenuRequested?.Invoke();
                if (drop) Dragged?.Invoke();
                return;
            case 0x215: // capture taken away
                _pressed = _dragging = false;
                break;
            case 0x205:
                MenuRequested?.Invoke();
                return;
            case 0x20: // set cursor
                Cursor.Current = Cursors.Default;
                m.Result = 1;
                return;
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        _follow.Dispose();
        if (Handle != 0) DestroyHandle();
    }
}
