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
    public bool AutoUpdate { get; set; } = true;
    public string? FailedUpdate { get; set; } // checksum of a release that could not be installed here
    public HashSet<string> Hidden { get; set; } = [];
    public HashSet<int> Promoted { get; set; } = [];

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(System.IO.File.ReadAllText(File)) ?? new(); }
        catch (Exception) { return new(); } // missing or damaged file: defaults
    }
    /// False when the file could not be written, for example in a read-only folder.
    public bool Save()
    {
        try
        {
            // Written aside and then swapped in, so that an interruption cannot leave half a file.
            var fresh = File + ".new";
            using (var stream = System.IO.File.Create(fresh))
            {
                JsonSerializer.Serialize(stream, this);
                stream.Flush(true);
            }
            System.IO.File.Move(fresh, File, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}

record SavedLevel(int Level, DateTime Time);

/// What is shown for a device: the latest reading, or the last good one marked stale.
record Shown(Reading Reading, DateTime Time, bool Stale);
