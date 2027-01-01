using System.Runtime.InteropServices;

namespace ChargeWidget;

/// Shell_NotifyIcon with a caller-chosen id: Windows remembers the position the user
/// dragged an icon to by exe path + id, and WinForms' NotifyIcon does not keep ids stable.
sealed class TrayIcon(IntPtr window, ushort id) : IDisposable
{
    public const int Callback = 0x8001;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Data
    {
        public int Size; public IntPtr Window; public uint Id, Flags, CallbackMessage; public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags; public Guid Guid; public IntPtr BalloonIcon;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(int message, ref Data data);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

    IntPtr _icon; bool _added;
    public ushort Id => id;

    Data Make(uint flags) => new() { Size = Marshal.SizeOf<Data>(), Window = window, Id = id, Flags = flags, CallbackMessage = Callback, Icon = _icon, Tip = "", Info = "", InfoTitle = "", Version = 4 };

    public void Set(Bitmap image, string tip)
    {
        var old = _icon;
        _icon = image.GetHicon();
        var d = Make(0x87); // message | icon | tip | showtip
        d.Tip = tip.Length > 127 ? tip[..127] : tip;
        if (!_added || !Shell_NotifyIconW(1, ref d))
        {
            _added = Shell_NotifyIconW(0, ref d);
            Shell_NotifyIconW(4, ref d);
        }
        if (old != 0) DestroyIcon(old);
    }

    public void Notify(string title, string text, bool warning)
    {
        var d = Make(0x10);
        d.InfoTitle = title; d.Info = text; d.InfoFlags = warning ? 2u : 1u;
        Shell_NotifyIconW(1, ref d);
    }

    /// Explorer restarted and forgot every icon.
    public void Forget() => _added = false;

    public void Dispose()
    {
        var d = Make(0);
        if (_added) Shell_NotifyIconW(2, ref d);
        if (_icon != 0) DestroyIcon(_icon);
        _icon = 0; _added = false;
    }
}
