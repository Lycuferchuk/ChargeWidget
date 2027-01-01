using System.Collections.Concurrent;

namespace ChargeWidget;

enum DeviceKind { Mouse, Keyboard, Headphones, Gamepad, Other }

/// Level == null: the device is known but did not report a charge (asleep, off or unsupported).
/// Complete: the device itself says that it has finished charging. Few do; it is false for the others.
record Reading(string Key, string Name, DeviceKind Kind, int? Level, bool Charging, string? Note = null, EarbudLevels? Earbuds = null, bool Complete = false);

/// Levels of the parts of a pair of earbuds; null = unknown at the moment.
record EarbudLevels(int? Left, int? Right, int? Case);

static class DeviceReader
{
    static readonly string[] Vendors = ["vid_3837", "vid_046d", "vid_1532", .. Compx.Vendors];
    static readonly ConcurrentDictionary<string, Reading> Answered = new();

    static readonly Source<List<HidDevice>> Receivers = new(() => Task.FromResult(Hid.Enumerate(Vendors)));
    static List<HidDevice> _hid = [];
    static readonly Source<List<Reading>>[] Readers =
    [
        new(() => Mchose.ReadAsync(_hid)), new(() => Compx.ReadKeyboardsAsync(_hid)), new(() => Compx.ReadMiceAsync(_hid)),
        new(() => Logitech.ReadAsync(_hid)), new(() => Razer.ReadAsync(_hid))
    ];
    static readonly Source<List<Reading>> BluetoothDevices = new(Bluetooth.ReadAsync);
    static readonly Source<List<Gamepad>> WindowsGamepads = new(Gamepads.ReadAsync);

    public static async Task<List<Reading>> ReadAllAsync()
    {
        var limit = TimeSpan.FromSeconds(20);
        var bluetooth = BluetoothDevices.ReadAsync(limit, Asleep);
        var gamepads = WindowsGamepads.ReadAsync(limit, last => last);
        _hid = await Receivers.ReadAsync(limit, last => last);
        var result = (await Task.WhenAll(Readers.Select(r => r.ReadAsync(limit, Asleep)))).SelectMany(r => r).ToList();
        result.AddRange(Gamepads.Merge(await bluetooth, await gamepads));
        return result;
    }

    /// What is known about devices that could not be asked this time.
    static List<Reading> Asleep(List<Reading> last) => last.Select(r => r with { Level = null, Charging = false, Complete = false, Note = null }).ToList();

    /// Runs one step for one device, so that its failure does not affect the others.
    public static async Task<T?> TryAsync<T>(string what, Func<Task<T?>> step)
    {
        try { return await step(); }
        catch (Exception e) { Log.Write($"{what}: {e.Message}"); return default; }
    }

    /// For receivers that cannot tell whether a supported device is paired at all: nothing is listed until
    /// the first answer, and after it silence means that the device sleeps.
    public static Reading? OnceAnswered(string key, Reading? reading)
    {
        if (reading != null) return Answered[key] = reading;
        return Answered.TryGetValue(key, out var last) ? last with { Level = null, Charging = false, Complete = false, Note = null } : null;
    }

    public static DeviceKind KindFromName(string name)
    {
        bool Has(params string[] words) => words.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
        return Has("keyboard", "blackwidow", "deathstalker") ? DeviceKind.Keyboard
            : Has("headset", "headphone", "blackshark", "barracuda", "kraken") ? DeviceKind.Headphones
            : DeviceKind.Mouse;
    }
}

/// A reader that may fail or hang. In that case the caller gets its previous result, adjusted by the fallback,
/// and a hung reader is not started a second time.
sealed class Source<T>(Func<Task<T>> read) where T : new()
{
    Task<T>? _running;
    T _last = new();

    public async Task<T> ReadAsync(TimeSpan limit, Func<T, T> fallback)
    {
        if (_running is { IsCompleted: false }) return fallback(_last);
        try
        {
            _running = Task.Run(read);
            return _last = await _running.WaitAsync(limit);
        }
        catch (Exception e) { Log.Write(e.ToString()); return fallback(_last); }
    }
}
