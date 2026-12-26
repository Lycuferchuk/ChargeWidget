using System.Collections.Concurrent;

namespace ChargeWidget;

enum DeviceKind { Mouse, Keyboard, Headphones, Gamepad, Other }

/// Level == null: the device is known but did not report a charge (asleep, off or unsupported).
record Reading(string Key, string Name, DeviceKind Kind, int? Level, bool Charging, string? Note = null);

static class DeviceReader
{
    static readonly string[] Vendors = ["vid_3837", "vid_046d", "vid_1532", .. Compx.Vendors];
    static readonly ConcurrentDictionary<string, Reading> Answered = new();

    public static async Task<List<Reading>> ReadAllAsync()
    {
        var hid = await Task.Run(() => Hid.Enumerate(Vendors));
        var gamepads = Task.Run(() => Safe(Gamepads.ReadAsync));
        var bluetooth = Task.Run(() => Safe(Bluetooth.ReadAsync));
        var receivers = await Task.WhenAll(
            Task.Run(() => Safe(() => Mchose.ReadAsync(hid))),
            Task.Run(() => Safe(() => Compx.ReadKeyboardsAsync(hid))),
            Task.Run(() => Safe(() => Compx.ReadMiceAsync(hid))),
            Task.Run(() => Safe(() => Logitech.ReadAsync(hid))),
            Task.Run(() => Safe(() => Razer.ReadAsync(hid))));
        var result = receivers.SelectMany(r => r).Concat(await bluetooth).ToList();
        // Windows lists a Bluetooth gamepad in both places.
        if (!result.Any(r => r.Kind == DeviceKind.Gamepad)) result.AddRange(await gamepads);
        return result;
    }

    static async Task<List<Reading>> Safe(Func<Task<List<Reading>>> read)
    {
        try { return await read(); }
        catch (Exception e) { Log.Write(e.ToString()); return []; }
    }

    /// For receivers that cannot tell whether a supported device is paired at all: nothing is listed until
    /// the first answer, and after it silence means that the device sleeps.
    public static Reading? OnceAnswered(string key, Reading? reading)
    {
        if (reading != null) return Answered[key] = reading;
        return Answered.TryGetValue(key, out var last) ? last with { Level = null, Charging = false, Note = null } : null;
    }

    public static DeviceKind KindFromName(string name)
    {
        bool Has(params string[] words) => words.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
        return Has("keyboard", "blackwidow", "deathstalker") ? DeviceKind.Keyboard
            : Has("headset", "headphone", "blackshark", "barracuda", "kraken") ? DeviceKind.Headphones
            : DeviceKind.Mouse;
    }
}
