using System.Collections.Concurrent;
using System.Text;

namespace ChargeWidget;

/// Logitech devices that speak HID++ 2.0, on a Unifying, Bolt or Lightspeed receiver or on a cable.
/// Long report: 0x11, device index, feature index, function (high nibble) and caller id (low nibble), 16 parameters.
static class Logitech
{
    const ushort Root = 0, NameAndType = 0x0005, LevelStatus = 0x1000, Voltage = 0x1001, UnifiedBattery = 0x1004;

    static readonly byte[] Slots = [0xFF, 1, 2, 3, 4, 5, 6]; // 0xFF is the device itself when it is on a cable
    static uint _requests;
    static readonly ConcurrentDictionary<string, (string Name, DeviceKind Kind)> Names = new();

    public static async Task<List<Reading>> ReadAsync(List<HidDevice> hid)
    {
        var result = new List<Reading>();
        foreach (var dev in hid.Where(d => d.Vid == 0x046D && d.UsagePage >= 0xFF00 && (d.Usage & 0xFF) == 2 && d.OutputLength == 20))
        {
            string Key(byte index) => $"logitech-{dev.Pid:X4}{dev.Copy}-{index}";
            var readings = new Dictionary<byte, Reading?>();
            await DeviceReader.TryAsync<object>("Logitech " + dev.Product, async () =>
            {
                using var channel = HidChannel.Open(dev.Path);
                if (channel == null) return null;
                foreach (var index in await FindAwakeAsync(channel)) readings[index] = await ReadDeviceAsync(channel, index, Key(index), dev.Product);
                return null;
            });
            foreach (var index in Slots)
                if (DeviceReader.OnceAnswered(Key(index), readings.GetValueOrDefault(index)) is { } shown) result.Add(shown);
        }
        return result;
    }

    /// A receiver has up to six devices and stays silent about the absent ones, so all are asked at once.
    static async Task<HashSet<byte>> FindAwakeAsync(HidChannel channel)
    {
        byte address = Address(0);
        foreach (var index in Slots) await channel.WriteAsync(Request(index, 0, address, UnifiedBattery >> 8, UnifiedBattery & 0xFF));
        var awake = new HashSet<byte>();
        await channel.ReadAsync(r => { if (IsReply(r, r.ElementAtOrDefault(1), 0, address)) awake.Add(r[1]); return awake.Count == Slots.Length; }, 600);
        return awake;
    }

    static async Task<Reading?> ReadDeviceAsync(HidChannel channel, byte index, string key, string product)
    {
        (int? Level, bool Charging, bool Complete)? battery = null;
        if (await FeatureAsync(channel, index, UnifiedBattery) is { } unified)
            battery = ParseUnified(await CallAsync(channel, index, unified, 1));
        else if (await FeatureAsync(channel, index, LevelStatus) is { } status)
            battery = ParseLevelStatus(await CallAsync(channel, index, status, 0));
        else if (await FeatureAsync(channel, index, Voltage) is { } voltage)
            battery = ParseVoltage(await CallAsync(channel, index, voltage, 0));
        if (battery is not { } b) return null;

        if (!Names.TryGetValue(key, out var name))
            Names[key] = name = await NameAsync(channel, index) ?? (product, DeviceReader.KindFromName(product));
        return new(key, name.Name, name.Kind, b.Level, b.Charging, Complete: b.Complete);
    }

    static async Task<byte?> FeatureAsync(HidChannel channel, byte index, ushort feature) =>
        await CallAsync(channel, index, (byte)Root, 0, (byte)(feature >> 8), (byte)feature) is { } p && p[0] != 0 ? p[0] : null;

    static async Task<(string, DeviceKind)?> NameAsync(HidChannel channel, byte index)
    {
        if (await FeatureAsync(channel, index, NameAndType) is not { } feature) return null;
        if (await CallAsync(channel, index, feature, 0) is not { } count) return null;
        var name = new List<byte>();
        while (name.Count < count[0])
        {
            if (await CallAsync(channel, index, feature, 1, (byte)name.Count) is not { } part) return null;
            name.AddRange(part.Take(count[0] - name.Count));
        }
        var type = await CallAsync(channel, index, feature, 2);
        return (Encoding.UTF8.GetString([.. name]).TrimEnd('\0'), type?[0] switch
        {
            0 or 2 => DeviceKind.Keyboard,
            3 or 4 or 5 => DeviceKind.Mouse,
            8 => DeviceKind.Headphones,
            _ => DeviceKind.Other
        });
    }

    /// The parameters of the reply, or null for an error or no answer.
    static async Task<byte[]?> CallAsync(HidChannel channel, byte index, byte feature, int function, params byte[] parameters)
    {
        byte address = Address(function);
        var reply = await channel.AskAsync(Request(index, feature, address, parameters),
            r => IsReply(r, index, feature, address) || IsError(r, index, feature, address), 500);
        return reply == null || reply[2] == 0xFF ? null : reply[4..];
    }

    internal static byte[] Request(byte index, byte feature, byte address, params byte[] parameters)
    {
        var report = new byte[20];
        report[0] = 0x11; report[1] = index; report[2] = feature; report[3] = address;
        parameters.CopyTo(report, 4);
        return report;
    }

    /// The caller id changes with every request, so that a late reply is not taken for the answer to the next one.
    static byte Address(int function) => (byte)(function << 4 | 8 | (int)(Interlocked.Increment(ref _requests) & 7));

    internal static bool IsReply(byte[] r, byte index, byte feature, byte address) =>
        r.Length == 20 && r[0] == 0x11 && r[1] == index && r[2] == feature && r[3] == address;

    internal static bool IsError(byte[] r, byte index, byte feature, byte address) =>
        r.Length == 20 && r[0] == 0x11 && r[1] == index && r[2] == 0xFF && r[3] == feature && r[4] == address;

    // Each of these gives the level, whether the device is charging and whether it has finished. A finished one counts
    // as 100%, because the level it sends then may be a little lower or missing.

    internal static (int?, bool, bool)? ParseUnified(byte[]? p)
    {
        if (p == null) return null;
        // Simple devices send only a rough level: critical, low, good or full.
        int level = p[0] > 0 ? p[0] : (p[1] & 8) != 0 ? 100 : (p[1] & 4) != 0 ? 50 : (p[1] & 2) != 0 ? 20 : (p[1] & 1) != 0 ? 5 : 0;
        bool charging = p[2] is 1 or 2, complete = p[2] == 3;
        if (p[0] == 0 && level == 100 && charging) level = 99; // "full" begins well before the end of the charge
        return (complete ? 100 : Valid(level), charging, complete);
    }

    internal static (int?, bool, bool)? ParseLevelStatus(byte[]? p) =>
        p == null ? null : (p[2] == 3 ? 100 : Valid(p[0]), p[2] is 1 or 2 or 4, p[2] == 3); // many send level 0 on a cable

    internal static (int?, bool, bool)? ParseVoltage(byte[]? p)
    {
        if (p == null) return null;
        bool cable = (p[2] & 0x80) != 0, charging = cable && (p[2] & 7) == 0, complete = cable && (p[2] & 7) == 1;
        return (complete ? 100 : charging ? null : FromMillivolts(p[0] << 8 | p[1]), charging, complete); // the voltage is raised while charging
    }

    /// Approximate discharge curve of a lithium cell.
    static int? FromMillivolts(int mv)
    {
        if (mv is < 3000 or > 4500) return null;
        (int Mv, int Level)[] curve = [(3500, 1), (3700, 20), (3800, 50), (3950, 75), (4180, 100)];
        if (mv <= curve[0].Mv) return curve[0].Level;
        for (int i = 1; i < curve.Length; i++)
            if (mv <= curve[i].Mv)
            {
                var (a, b) = (curve[i - 1], curve[i]);
                return a.Level + (b.Level - a.Level) * (mv - a.Mv) / (b.Mv - a.Mv);
            }
        return 100;
    }

    static int? Valid(int level) => level is >= 1 and <= 100 ? level : null;
}
