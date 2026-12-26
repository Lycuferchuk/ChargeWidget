using System.Text.Json;

namespace ChargeWidget;

class Settings
{
    static readonly string File = Path.Combine(AppContext.BaseDirectory, "settings.json");
    public int PollMinutes { get; set; } = 5;
    public int LowLevel { get; set; } = 20; // 0 = no notifications
    public bool Compact { get; set; } // false = wide strip, true = small icon among the tray icons
    public int StripOffset { get; set; }
    public Dictionary<string, SavedLevel> Last { get; set; } = []; // so a sleeping device keeps its level after a restart
    public string? Language { get; set; } // "uk", "en", null = as in Windows
    public bool Animate { get; set; } = true;
    public HashSet<string> Hidden { get; set; } = [];
    public HashSet<int> Promoted { get; set; } = [];

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(System.IO.File.ReadAllText(File)) ?? new(); }
        catch (Exception) { return new(); } // missing or damaged file: defaults
    }
    public void Save()
    {
        try { System.IO.File.WriteAllText(File, JsonSerializer.Serialize(this)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

record SavedLevel(int Level, DateTime Time);

/// What is shown for a device: the latest reading, or the last good one marked stale.
record Shown(Reading Reading, DateTime Time, bool Stale);
