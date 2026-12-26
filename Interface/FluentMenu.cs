using System.Runtime.InteropServices;

namespace ChargeWidget;

record Choice(string Text, string Glyph, bool Checked, Action Click);

/// Menu with WinUI MenuFlyout metrics. Only the root has focus; submenus are shown without activation.
sealed class FluentMenu(FluentMenu? parent = null) : FluentWindow
{
    sealed record Row(string Text, string Glyph, bool Checked, Action? Click, List<Row>? Children)
    {
        public int Top, Height;
        public bool Separator => Text.Length == 0;
    }

    const int RowHeight = 32, SeparatorHeight = 9, Inset = 4;
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    List<Row> _rows = [];
    int _selected = -1, _open = -1;
    bool _pressed;
    FluentMenu? _child;
    System.Windows.Forms.Timer? _delay;

    public void Add(string text, string glyph, Action click, bool check = false) => _rows.Add(new(text, glyph, check, click, null));
    public void AddSeparator() => _rows.Add(new("", "", false, null, null));
    public void AddSubmenu(string text, string glyph, IEnumerable<Choice> choices)
    {
        var children = choices.Select(c => new Row(c.Text, c.Glyph, c.Checked, c.Click, null)).ToList();
        if (children.Count > 0) _rows.Add(new(text, glyph, false, null, children));
    }

    /// Opens above the given point, centred on it like the taskbar's own menus.
    public void ShowAt(Point at)
    {
        Location = at;
        var size = Measure();
        var area = Screen.FromPoint(at).WorkingArea;
        Place(new Point(at.X - size.Width / 2, at.Y - size.Height), size, area);
        Appear(8, 167);
        Activate();
        SetForegroundWindow(Handle); // otherwise an outside click would not close it
    }

    void Place(Point p, Size size, Rectangle area) => MoveTo(new Rectangle(
        Math.Clamp(p.X, area.Left + S(12), Math.Max(area.Left + S(12), area.Right - size.Width - S(12))),
        Math.Clamp(p.Y, area.Top + S(4), Math.Max(area.Top + S(4), area.Bottom - size.Height - S(12))), size.Width, size.Height));

    Size Measure()
    {
        _ = Handle; // only an existing window knows the scale of its display
        using var g = Graphics.FromHwnd(0);
        using var font = Fonts.Body(Zoom);
        float text = 0;
        int y = S(Inset);
        foreach (var row in _rows)
        {
            row.Top = y;
            row.Height = S(row.Separator ? SeparatorHeight : RowHeight);
            y += row.Height;
            text = Math.Max(text, Draw.Width(g, row.Text, font));
        }
        return new Size((int)Math.Ceiling(text) + S(44 + 52), y + S(Inset));
    }

    protected override void Render(Graphics g)
    {
        float k = Zoom;
        int width = ClientSize.Width;
        using var font = Fonts.Body(k);
        using var icons = Fonts.Icon(k);
        using var marks = Fonts.Icon(k, 12);
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (row.Separator)
            {
                using var line = new SolidBrush(Theme.Divider);
                g.FillRectangle(line, 0, row.Top + row.Height / 2, width, 1);
                continue;
            }
            if (i == _selected || i == _open)
                Draw.Fill(g, new RectangleF(S(4), row.Top + S(1), width - S(8), row.Height - S(2)), 4 * k, _pressed && i == _selected ? Theme.SubtlePressed : Theme.SubtleHover);
            Draw.Text(g, row.Glyph, icons, Theme.TextPrimary, new RectangleF(S(14), row.Top, S(20), row.Height), Draw.Center);
            Draw.Text(g, row.Text, font, Theme.TextPrimary, new RectangleF(S(44), row.Top, width - S(44 + 36), row.Height), Draw.Left);
            string mark = row.Children != null ? "\uE974" : row.Checked ? "\uE73E" : "";
            Draw.Text(g, mark, marks, row.Children != null ? Theme.TextSecondary : Theme.TextPrimary, new RectangleF(width - S(32), row.Top, S(16), row.Height), Draw.Center);
        }
    }

    // ---- selection and submenus

    void Select(int index)
    {
        if (index == _selected) return;
        _selected = index;
        Invalidate();
    }

    void OpenChild(int index, bool selectFirst)
    {
        if (_open != index)
        {
            CloseChild();
            var row = _rows[index];
            if (row.Children == null) return;
            _open = index;
            _child = new FluentMenu(this) { _rows = row.Children, Owner = this };
            _child.Location = Location;
            var size = _child.Measure();
            var area = Screen.FromControl(this).WorkingArea;
            int x = Right - S(4);
            if (x + size.Width > area.Right - S(12)) x = Left - size.Width + S(4);
            _child.Place(new Point(x, Top + row.Top - S(Inset)), size, area);
            _child.Appear(4, 167);
            Invalidate();
        }
        if (selectFirst) _child?.Select(0);
    }

    void CloseChild()
    {
        var child = _child;
        _child = null;
        _open = -1;
        child?.Vanish();
        Invalidate();
    }

    void CloseAll()
    {
        if (parent != null) { parent.CloseAll(); return; }
        CloseChild();
        Vanish();
    }

    void Run(int index)
    {
        if (index < 0 || Leaving) return;
        var row = _rows[index];
        if (row.Children != null) { OpenChild(index, false); return; }
        if (row.Click == null) return;
        CloseAll();
        row.Click();
    }

    // ---- mouse

    int Hit(Point p) => _rows.FindIndex(r => !r.Separator && p.Y >= r.Top && p.Y < r.Top + r.Height);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        parent?.KeepChild();
        int hit = Hit(e.Location);
        if (hit == _selected) return;
        Select(hit);
        if (hit < 0) return;
        // A short delay lets the pointer cut across other rows on its way to an open submenu.
        if (_delay == null)
        {
            _delay = new() { Interval = 180 };
            _delay.Tick += (_, _) => { _delay.Stop(); if (_selected >= 0 && !Leaving) OpenChild(_selected, false); };
        }
        _delay.Stop();
        _delay.Start();
    }

    void KeepChild() { _delay?.Stop(); Select(_open); }

    protected override void OnMouseLeave(EventArgs e) { if (_child == null) Select(-1); _pressed = false; }
    protected override void OnMouseDown(MouseEventArgs e) { _pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); Run(Hit(e.Location)); }

    // ---- keyboard, always received by the root

    protected override void OnKeyDown(KeyEventArgs e) { e.Handled = true; Navigate(e.KeyCode); }
    protected override bool IsInputKey(Keys key) => true;
    protected override bool ProcessDialogKey(Keys key) => false;

    void Navigate(Keys key)
    {
        if (_child is { _selected: >= 0 } child)
        {
            if (key is Keys.Left or Keys.Escape) CloseChild(); else child.Navigate(key);
            return;
        }
        switch (key)
        {
            case Keys.Down: Step(1); break;
            case Keys.Up: Step(-1); break;
            case Keys.Right when _selected >= 0 && _rows[_selected].Children != null: OpenChild(_selected, true); break;
            case Keys.Enter or Keys.Space when _selected >= 0:
                if (_rows[_selected].Children != null) OpenChild(_selected, true); else Run(_selected);
                break;
            case Keys.Escape: CloseAll(); break;
        }
    }

    void Step(int direction)
    {
        CloseChild();
        int i = _selected < 0 && direction < 0 ? 0 : _selected;
        do i = (i + direction + _rows.Count) % _rows.Count; while (_rows[i].Separator);
        Select(i);
    }

    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (parent == null) CloseAll(); }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21 && parent != null) { m.Result = 3; return; } // a click in a submenu must not take focus from the root
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _delay?.Dispose();
        base.Dispose(disposing);
    }
}
