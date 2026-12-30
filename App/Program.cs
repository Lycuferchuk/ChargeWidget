namespace ChargeWidget;

static class Log
{
    public static TextWriter? Out;
    public static void Write(string s) { if (Out is { } o) lock (o) o.WriteLine(s); }
}

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--dump", var file])
        {
            using var w = new StreamWriter(file);
            Log.Out = w;
            foreach (var r in DeviceReader.ReadAllAsync().GetAwaiter().GetResult()) Log.Write(r.ToString());
            return 0;
        }
        if (args is ["--check", var version]) return version == Updater.Current.ToString() ? 0 : 1; // asked by the updater
        if (args is ["--preview", var png]) { ApplicationConfiguration.Initialize(); Preview.Render(png); return 0; }
        using (new Mutex(true, "ChargeWidget.SingleInstance", out bool first))
        {
            if (!first) return 0;
            ApplicationConfiguration.Initialize();
            using var host = new Host(args.FirstOrDefault());
            Application.Run();
        }
        Updater.Install(); // after the mutex is gone, because it starts the new version
        return 0;
    }
}
