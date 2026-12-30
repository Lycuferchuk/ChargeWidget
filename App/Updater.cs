using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace ChargeWidget;

enum UpdateResult { UpToDate, Ready, Unreachable, Failed }

record Release(Version Version, Uri Download, string Sha256);

/// Replaces the program with the latest release from GitHub.
/// Only release builds know where to look (see UpdateFeed in the project file); others never update themselves.
static class Updater
{
    static readonly string Feed = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "UpdateFeed")?.Value ?? "";
    static readonly string Program = Environment.ProcessPath!;
    static string Fresh => Program + ".new";
    static string Old => Program + ".old";

    static bool _ready;
    static Version? _broken; // not downloaded again and again by the automatic check

    public static bool Enabled => Feed.Length > 0;
    public static Version Current { get; } = Short(Assembly.GetExecutingAssembly().GetName().Version!);

    static Version Short(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    /// Null when the answer describes no release that can be installed, for example one without a checksum.
    public static Release? Parse(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object || Get(json, "tag_name") is not { } tag || !Version.TryParse(tag.TrimStart('v'), out var version)) return null;
        if (!json.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        foreach (var asset in assets.EnumerateArray())
        {
            if (Get(asset, "name") != "ChargeWidget.exe") continue;
            if (Get(asset, "digest") is not { Length: 71 } digest || !digest.StartsWith("sha256:")) return null;
            return Uri.TryCreate(Get(asset, "browser_download_url"), UriKind.Absolute, out var url) ? new(Short(version), url, digest[7..]) : null;
        }
        return null;
    }

    static string? Get(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// Downloads a newer release next to the program and makes sure it starts here. Install puts it in place.
    public static async Task<UpdateResult> CheckAsync(bool asked)
    {
        Release? release = null;
        try { File.Delete(Old); } // left by the previous update
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the next check tries again
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(15));
            using var http = new HttpClient();
            http.DefaultRequestHeaders.Add("User-Agent", "ChargeWidget"); // GitHub requires one
            byte[] program;
            try
            {
                release = Parse(await http.GetFromJsonAsync<JsonElement>(Feed, limit.Token));
                if (release == null || release.Version <= Current) return UpdateResult.UpToDate;
                if (release.Version == _broken && !asked) return UpdateResult.UpToDate;
                program = await http.GetByteArrayAsync(release.Download, limit.Token);
            }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or JsonException) { return UpdateResult.Unreachable; }

            if (Convert.ToHexString(SHA256.HashData(program)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                await File.WriteAllBytesAsync(Fresh, program);
                if (await StartsAsync(release.Version)) { _ready = true; return UpdateResult.Ready; }
                File.Delete(Fresh);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception) { }
        _broken = release?.Version;
        return UpdateResult.Failed;
    }

    /// Runs the new file with --check: it may need a runtime that is not installed, or be blocked by Windows.
    /// It also has to be the promised version, otherwise it would update itself forever.
    static async Task<bool> StartsAsync(Version version)
    {
        var start = new ProcessStartInfo(Fresh, ["--check", version.ToString()]) { UseShellExecute = false };
        start.Environment["DOTNET_DISABLE_GUI_ERRORS"] = "1";
        using var process = Process.Start(start)!;
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        try { await process.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException) { process.Kill(); await process.WaitForExitAsync(); return false; }
        return process.ExitCode == 0;
    }

    /// The very last step before the process ends. Windows lets a running program be renamed but not overwritten,
    /// and .NET loads the parts of a single-file program from its path on demand, so nothing else may run after this.
    public static void Install()
    {
        if (!_ready) return;
        bool moved = false;
        try
        {
            File.Move(Program, Old, true);
            moved = true;
            File.Move(Fresh, Program);
            Process.Start(Program, "--updated").Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
        {
            if (moved) File.Move(Old, Program, true);
            Process.Start(Program, "--update-failed").Dispose();
        }
    }
}
