namespace ChargeWidget;

static class Log
{
    public static TextWriter? Out;
    public static void Write(string s) { if (Out is { } o) lock (o) o.WriteLine(s); }
}

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--dump", var file])
        {
            using var w = new StreamWriter(file);
            Log.Out = w;
            foreach (var r in DeviceReader.ReadAllAsync().GetAwaiter().GetResult()) Log.Write(r.ToString());
            return;
        }
        if (args is ["--preview", var png]) { ApplicationConfiguration.Initialize(); Preview.Render(png); return; }
        using var mutex = new Mutex(true, "ChargeWidget.SingleInstance", out bool first);
        if (!first) return;
        ApplicationConfiguration.Initialize();
        using var host = new Host();
        Application.Run();
    }
}
