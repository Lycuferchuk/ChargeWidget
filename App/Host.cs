using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using static ChargeWidget.Language;

namespace ChargeWidget;

/// Hidden top-level window (broadcasts do not reach message-only ones) that owns the icons.
sealed class Host : Form
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessageW(string name);
    [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);

    readonly Settings _settings = Settings.Load();
    readonly Dictionary<string, Shown> _shown = [];
    readonly List<TrayIcon> _icons = [];
    readonly HashSet<string> _warned = [];
    HashSet<string> _asleep = [];
    readonly System.Windows.Forms.Timer _poll = new();
    readonly System.Windows.Forms.Timer _wake = new() { Interval = 5_000 };
    readonly System.Windows.Forms.Timer _soon = new() { Interval = 2_000 };
    readonly System.Windows.Forms.Timer _update = new() { Interval = 30_000 }; // soon after the start, then every six hours
    readonly int _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    FluentMenu? _menu;
    Strip? _strip;
    bool _busy, _again, _saveFailed, _updating, _updateFailed;
    int _retries;
    DateTime _lastRead;

    /// The updater starts the program with "--updated" or "--update-failed".
    public Host(string? started = null)
    {
        ShowInTaskbar = false;
        _ = Handle;
        Animation.Enabled = _settings.Animate;
        Use(_settings.Language);
        _poll.Interval = Math.Clamp(_settings.PollMinutes, 1, 60) * 60_000;
        _poll.Tick += (_, _) => RefreshDevices();
        _soon.Tick += (_, _) => { _soon.Stop(); RefreshDevices(); };
        _wake.Tick += (_, _) => RetrySleeping();
        _poll.Start();
        SystemEvents.PowerModeChanged += OnPower;
        SystemEvents.UserPreferenceChanged += OnPreference;
        Draw(); // placeholder until the first readings arrive
        RefreshDevices();
        if (!Updater.Enabled) return;
        _update.Tick += (_, _) => { _update.Interval = UpdateInterval; if (_settings.AutoUpdate) Update(false); };
        if (started == "--updated") Notify(Text("ChargeWidget updated", "ChargeWidget оновлено"), Text($"Version {Updater.Current}", $"Версія {Updater.Current}"), false);
        if (started == "--update-failed") { _update.Interval = UpdateInterval; NotifyUpdateFailed(); }
        _update.Start();
    }

    const int UpdateInterval = 6 * 60 * 60_000;

    /// The automatic check is silent unless a new version cannot be installed: being offline is normal.
    async void Update(bool asked)
    {
        if (_updating) return;
        _updating = true;
        try
        {
            switch (await Task.Run(() => Updater.CheckAsync(asked ? null : _settings.FailedUpdate)))
            {
                case UpdateResult.Ready:
                    while (_menu is { IsDisposed: false, Visible: true }) await Task.Delay(1_000); // do not close it under the pointer
                    if (!asked && !_settings.AutoUpdate) break; // switched off in the meantime
                    if (!Updater.InPlace) { NotifyUpdateFailed(); break; }
                    // Noted beforehand: if the swap fails, the old version starts again and must not repeat it.
                    // After a successful one this release is not newer any more, so the note does no harm.
                    _settings.FailedUpdate = Updater.Checksum;
                    SaveSettings();
                    Updater.InstallOnExit = true;
                    Application.Exit(); // Program puts the new version in place and starts it
                    break;
                case UpdateResult.UpToDate when asked:
                    Notify(Text("No updates", "Оновлень немає"), Text($"Version {Updater.Current} is the latest.", $"Версія {Updater.Current} найновіша."), false);
                    break;
                case UpdateResult.Unreachable when asked:
                    Notify(Text("Can't check for updates", "Не вдалося перевірити оновлення"), Text("GitHub did not answer. Check the internet connection.", "GitHub не відповів. Перевірте з'єднання з інтернетом."));
                    break;
                case UpdateResult.Failed:
                    if (Updater.Checksum is { } failed) { _settings.FailedUpdate = failed; SaveSettings(); }
                    if (asked || !_updateFailed) NotifyUpdateFailed();
                    _updateFailed = true;
                    break;
            }
        }
        finally { _updating = false; }
    }

    void NotifyUpdateFailed() => Notify(Text("Update not installed", "Оновлення не встановлено"),
        Text("The current version keeps working. You can download the new one from GitHub.", "Поточна версія працює далі. Нову можна завантажити з GitHub."));

    static bool NeedsRetry(Shown s) => s.Stale && s.Reading.Note == null;

    /// Sleeping devices only answer once they are in use, so ask again soon after input.
    /// Limited, because on some keyboards each request is itself a wake-up.
    void RetrySleeping()
    {
        if (_retries >= 10 || DateTime.Now - _lastRead < TimeSpan.FromSeconds(20)) return;
        var input = new LastInput { Size = 8 };
        if (!GetLastInputInfo(ref input) || unchecked((uint)Environment.TickCount - input.Time) > 5_000) return;
        _retries++;
        RefreshDevices();
    }

    void OnPower(object s, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) BeginInvoke(() => { _retries = 0; RefreshSoon(); }); }
    void OnPreference(object s, UserPreferenceChangedEventArgs e)
    {
        // Theme changes arrive as General; the other categories do not affect the drawing.
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle) BeginInvoke(Draw);
    }
    void RefreshSoon() { _soon.Stop(); _soon.Start(); }

    async void RefreshDevices()
    {
        if (_busy) { _again = true; return; }
        _busy = true;
        try
        {
            var readings = await DeviceReader.ReadAllAsync();
            Remember(readings);
            Draw();
            WarnLow();
            // The retry timer runs only while some device is asleep. The attempts start over whenever a device
            // falls asleep or wakes up, so one that stays off does not use up those of the others.
            var asleep = _shown.Where(p => NeedsRetry(p.Value)).Select(p => p.Key).ToHashSet();
            if (!asleep.SetEquals(_asleep)) _retries = 0;
            _asleep = asleep;
            _wake.Enabled = asleep.Count > 0;
        }
        finally { _busy = false; _lastRead = DateTime.Now; }
        if (_again) { _again = false; RefreshSoon(); }
    }

    void Remember(List<Reading> readings)
    {
        var now = DateTime.Now;
        bool save = false;
        foreach (var gone in _shown.Keys.Except(readings.Select(r => r.Key)).ToList()) _shown.Remove(gone);
        // The disk is touched only when the level changed or the saved time got old.
        void Keep(string key, int level)
        {
            if (_settings.Last.TryGetValue(key, out var old) && old.Level == level && now - old.Time < TimeSpan.FromMinutes(30)) return;
            _settings.Last[key] = new(level, now);
            save = true;
        }
        foreach (var reading in readings)
        {
            var r = reading;
            if (r.Earbuds is { } buds)
            {
                // The case is out of reach most of the time, so its last level stays.
                var caseKey = r.Key + "-case";
                if (buds.Case is { } charge) Keep(caseKey, charge);
                else r = r with { Earbuds = buds with { Case = _settings.Last.GetValueOrDefault(caseKey)?.Level } };
            }
            if (r.Level is { } level)
            {
                _shown[r.Key] = new(r, now, false);
                Keep(r.Key, level);
                continue;
            }
            // No level: asleep, on a cable, or a failed read. The device keeps its last one if it ever had any,
            // and then a note that it does not report its battery would be wrong.
            var last = _shown.TryGetValue(r.Key, out var shown) && shown.Reading.Level is { } known ? new(known, shown.Time)
                : _settings.Last.GetValueOrDefault(r.Key);
            _shown[r.Key] = new(r with { Level = last?.Level, Note = last == null || r.Charging ? r.Note : null }, last?.Time ?? now, !r.Charging);
        }
        if (save) SaveSettings();
    }

    /// Connected devices the user has not switched off in the menu.
    /// Without those that never report a level.
    List<Shown> OnTaskbar() => _shown.Where(p => !_settings.Hidden.Contains(p.Key)).Select(p => p.Value)
        .Where(s => s.Reading.Level != null || s.Reading.Note == null || s.Reading.Charging)
        .OrderBy(s => s.Reading.Kind).ThenBy(s => s.Reading.Name).ToList();

    void Draw()
    {
        if (_settings.Compact) DrawIcons(); else DrawStrip();
    }

    void DrawStrip()
    {
        foreach (var i in _icons) i.Dispose();
        _icons.Clear();
        (_strip ??= CreateStrip()).Show(OnTaskbar());
    }

    Strip CreateStrip()
    {
        var strip = new Strip { Offset = _settings.StripOffset };
        strip.MenuRequested += () => ShowMenu(new Point(strip.Bounds.Left + strip.Bounds.Width / 2, strip.Bounds.Top));
        strip.Dragged += () => { _settings.StripOffset = strip.Offset; SaveSettings(); };
        return strip;
    }

    void DrawIcons()
    {
        _strip?.Dispose();
        _strip = null;
        // Two rows are all that stays readable in one icon, so further devices go to a second one.
        var groups = OnTaskbar().Chunk(2).ToList();
        // Always keep one icon, otherwise there would be no way to reach the menu.
        if (groups.Count == 0) groups.Add([new(new("none", Text("Device battery", "Заряд пристроїв"), DeviceKind.Other, null, false), DateTime.Now, true)]);

        while (_icons.Count > groups.Count) { _icons[^1].Dispose(); _icons.RemoveAt(_icons.Count - 1); }
        while (_icons.Count < groups.Count) _icons.Add(new TrayIcon(Handle, StableId("tray" + _icons.Count)));
        for (int i = 0; i < groups.Count; i++)
        {
            using var bmp = TrayArt.Tray(groups[i], SystemInformation.SmallIconSize.Width, Theme.Taskbar);
            _icons[i].Set(bmp, string.Join("\n", groups[i].Select(s => $"{s.Reading.Name}: {Describe(s)}")));
        }
        PromoteNewIcons();
    }

    static string When(DateTime t) => t.ToString(t.Date == DateTime.Today ? "HH:mm" : "dd.MM HH:mm");

    static string Describe(Shown s)
    {
        var r = s.Reading;
        if (r.Level == null) return r.Note ?? Text("Asleep or off", "Спить або вимкнено");
        var text = r.Level + "%";
        if (r.Charging) text += Text(", charging", ", заряджається");
        if (s.Stale) text += Text($" (asleep, as of {When(s.Time)})", $" (спить, дані за {When(s.Time)})");
        return text;
    }

    /// Levels of the earbuds and their case, as far as they are known.
    static string Parts(EarbudLevels? buds)
    {
        if (buds == null) return "";
        var parts = new[] { (Text("L", "Л"), buds.Left), (Text("R", "П"), buds.Right), (Text("Case", "Кейс"), buds.Case) };
        return string.Concat(parts.Where(p => p.Item2 != null).Select(p => $"  ·  {p.Item1} {p.Item2}%"));
    }

    void WarnLow()
    {
        foreach (var (key, s) in _shown)
        {
            if (s.Stale || s.Reading.Level is not { } level) continue;
            if (level > _settings.LowLevel + 5 || s.Reading.Charging) _warned.Remove(key);
            else if (level <= _settings.LowLevel && !_settings.Hidden.Contains(key) && _warned.Add(key))
                Notify(Text("Low battery", "Низький заряд"), $"{s.Reading.Name}: {level}%");
        }
    }

    /// Notifications need a tray icon; with the strip a temporary one is shown for that time.
    async void Notify(string title, string text, bool warning = true)
    {
        if (_icons.Count > 0) { _icons[0].Notify(title, text, warning); return; }
        using var icon = new TrayIcon(Handle, StableId("notify"));
        using (var bmp = TrayArt.Tray(OnTaskbar().Take(2).ToList(), SystemInformation.SmallIconSize.Width, Theme.Taskbar)) icon.Set(bmp, title);
        icon.Notify(title, text, warning);
        await Task.Delay(10_000);
    }

    static ushort StableId(string key)
    {
        uint h = 2166136261;
        foreach (char c in key) h = (h ^ c) * 16777619;
        return (ushort)(h % 65000 + 1);
    }

    /// Windows 11 puts new icons into the "^" overflow. Move each of ours to the taskbar once;
    /// after that the user's own choice is left alone.
    async void PromoteNewIcons()
    {
        var fresh = _icons.Select(i => (int)i.Id).Where(i => !_settings.Promoted.Contains(i)).ToList();
        if (fresh.Count == 0) return;
        await Task.Delay(1500);
        using var root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings");
        if (root == null) return;
        foreach (var name in root.GetSubKeyNames())
        {
            using var key = root.OpenSubKey(name, true);
            if (key?.GetValue("UID") is not int uid || !fresh.Contains(uid)) continue;
            if (!string.Equals(Path.GetFileName(key.GetValue("ExecutablePath") as string), Path.GetFileName(Environment.ProcessPath), StringComparison.OrdinalIgnoreCase)) continue;
            key.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
            _settings.Promoted.Add(uid);
        }
        SaveSettings();
    }

    void ShowMenu(Point at)
    {
        // A click on the widget while the menu is open has just closed it: do not open it again.
        if (_menu != null && DateTime.Now - _menu.LeftAt < TimeSpan.FromMilliseconds(250)) return;
        _menu?.Dispose();
        var menu = _menu = new FluentMenu();

        menu.Add(Text("Refresh now", "Оновити зараз"), "\uE72C", RefreshDevices);
        menu.AddSeparator();
        menu.AddSubmenu(Text("Devices", "Пристрої"), "\uE772", _shown.OrderBy(p => p.Value.Reading.Kind).Select(p => new Choice(
            p.Value.Reading.Name + Parts(p.Value.Reading.Earbuds), TrayArt.Glyph(p.Value.Reading.Kind), !_settings.Hidden.Contains(p.Key),
            Change(() => { if (!_settings.Hidden.Remove(p.Key)) _settings.Hidden.Add(p.Key); }))));
        menu.AddSubmenu(Text("Refresh interval", "Частота оновлення"), "\uE916", new[] { 1, 5, 15, 30 }.Select(n => new Choice(
            n == 1 ? Text("Every minute", "Щохвилини") : Text($"Every {n} min", $"Кожні {n} хв"), "\uE823", _settings.PollMinutes == n,
            Change(() => { _settings.PollMinutes = n; _poll.Interval = n * 60_000; }))));
        menu.AddSubmenu(Text("Low battery", "Низький заряд"), "\uEA8F", new[] { 0, 10, 20, 30 }.Select(n => new Choice(
            n == 0 ? Text("Don't notify", "Не сповіщати") : Text($"Notify at {n}%", $"Сповіщати на {n}%"), n == 0 ? "\uE7ED" : ((char)(0xE850 + n / 10)).ToString(), _settings.LowLevel == n,
            Change(() => { _settings.LowLevel = n; _warned.Clear(); }))));
        menu.AddSubmenu(Text("Appearance", "Вигляд"), "\uE790", [
            new(Text("Taskbar strip", "Смужка на панелі завдань"), "\uE90E", !_settings.Compact, Change(() => _settings.Compact = false)),
            new(Text("Tray icon", "Значок у треї"), "\uE71D", _settings.Compact, Change(() => _settings.Compact = true)),
            new(Text("Menu animation", "Анімація меню"), "\uE768", _settings.Animate, Change(() => Animation.Enabled = _settings.Animate = !_settings.Animate))]);
        menu.AddSubmenu(Text("Language", "Мова"), "\uE774", new (string? Code, string Name)[]
            { (null, Text("System", "Системна")), ("en", "English"), ("uk", "Українська") }.Select(l => new Choice(
            l.Name, "\uE8C1", _settings.Language == l.Code,
            Change(() => { Use(_settings.Language = l.Code); RefreshDevices(); })))); // device names are translated too
        if (Updater.Enabled) menu.AddSubmenu(Text("App updates", "Оновлення програми"), "\uE896", [
            new(Text("Install automatically", "Встановлювати автоматично"), "\uE895", _settings.AutoUpdate, Change(() => _settings.AutoUpdate = !_settings.AutoUpdate)),
            new(Text("Check and install now", "Перевірити й установити зараз"), "\uE72C", false, () => Update(true))]);
        menu.AddSeparator();
        bool autostart = StartsWithWindows();
        menu.Add(Text("Start with Windows", "Запускати з Windows"), "\uE770", () => SetAutostart(!autostart), autostart);
        menu.Add(Text("Bluetooth settings", "Параметри Bluetooth"), "\uE702", () => Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true })?.Dispose());
        menu.AddSeparator();
        menu.Add(Text("Exit", "Вийти"), "\uE7E8", Application.Exit);

        menu.ShowAt(at);
    }

    Action Change(Action change) => () => { change(); Draw(); SaveSettings(); }; // drawn first: it may remove the icon a notification needs

    /// Tells the user once when saving starts to fail, and again only after it has worked in between.
    void SaveSettings()
    {
        bool failed = !_settings.Save();
        if (failed && !_saveFailed)
            Notify(Text("Settings not saved", "Налаштування не збережено"),
                Text("Can't write settings.json. Check that you can write to the program's folder and that the disk has free space.",
                    "Не вдалося записати settings.json. Перевірте, чи папка програми доступна для запису і чи є вільне місце на диску."));
        _saveFailed = failed;
    }

    static string RunCommand => $"\"{Environment.ProcessPath}\"";

    /// Only an entry for this very file counts: after the program is moved, the old one starts nothing.
    static bool StartsWithWindows()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey);
        return string.Equals(run?.GetValue("ChargeWidget") as string, RunCommand, StringComparison.OrdinalIgnoreCase);
    }

    static void SetAutostart(bool on)
    {
        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) run.SetValue("ChargeWidget", RunCommand);
        else run.DeleteValue("ChargeWidget", false);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == TrayIcon.Callback)
        {
            long w = m.WParam;
            var at = new Point((short)w, (short)(w >> 16));
            if ((m.LParam & 0xFFFF) is 0x400 or 0x401 or 0x7B) ShowMenu(at); // left click, keyboard, right click
            return;
        }
        if (_taskbarCreated != 0 && m.Msg == _taskbarCreated)
        {
            foreach (var i in _icons) i.Forget();
            _strip?.Attach();
            Draw();
        }
        else if (m.Msg == 0x219 && _soon != null) RefreshSoon(); // WM_DEVICECHANGE
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SystemEvents.PowerModeChanged -= OnPower;
            SystemEvents.UserPreferenceChanged -= OnPreference;
            foreach (var i in _icons) i.Dispose();
            _icons.Clear();
            _strip?.Dispose();
            _menu?.Dispose();
            foreach (var t in new[] { _poll, _wake, _soon, _update }) t.Dispose();
        }
        base.Dispose(disposing);
    }
}
