using System.Reflection;
using System.Runtime.InteropServices;

namespace ChargeWidget;

/// Review only: drives the real Host with scripted readings and captures the real screen.
static class Preview
{
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    public static List<Reading> Script = [];
    static Reading Mouse(int level, bool charging) => new("m", "MCHOSE A7 V2 Ultra+", DeviceKind.Mouse, level, charging);
    static Reading Keys(int level) => new("k", "MX Keys", DeviceKind.Keyboard, level, false);

    public static void Render(string folder)
    {
        bool both = folder.EndsWith("both");
        Script = [Mouse(99, true), Keys(67)];
        var host = new Host();
        object? Call(string name, params object[] args) => typeof(Host).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(host, args);
        void Shot(string name)
        {
            var area = Screen.PrimaryScreen!.Bounds;
            using var bmp = new Bitmap(area.Width, area.Height);
            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
            bmp.Save(Path.Combine(folder, name + ".png"));
        }
        async void Run()
        {
            await Task.Delay(4000);
            Shot("1-charging");
            Script = [Mouse(100, false), Keys(both ? 20 : 67)];
            Call("RefreshDevices");
            for (int i = 0; i < 4; i++) { await Task.Delay(i == 0 ? 1500 : 3000); Shot("2-full-" + i); }
            await Task.Delay(4000);
            if (!both)
            {
                var area = Screen.PrimaryScreen!.WorkingArea;
                Call("ShowMenu", new Point(area.Width / 2, area.Bottom));
                await Task.Delay(1200);
                Shot("3-menu");
            }
            Application.Exit();
        }
        Run();
        Application.Run();
    }
}
