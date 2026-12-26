using Microsoft.Win32.SafeHandles;

namespace ChargeWidget;

/// Razer mice (VID 1532): a 90-byte message in feature report 0, so every offset below is one higher.
/// Message: status, transaction id, 2 bytes packets left, protocol, data size, class, command, 80 arguments, checksum, 0.
static class Razer
{
    const byte PowerClass = 0x07, BatteryLevel = 0x80, ChargingStatus = 0x84;
    const byte Busy = 1, Done = 2;

    public static async Task<List<Reading>> ReadAsync(List<HidDevice> hid)
    {
        var result = new List<Reading>();
        foreach (var group in hid.Where(d => d.Vid == 0x1532 && d.FeatureLength == 91).GroupBy(d => (d.Pid, d.Copy)))
        {
            var key = $"razer-{group.Key.Pid:X4}{group.Key.Copy}";
            Reading? reading = null;
            foreach (var dev in group)
                if ((reading = await ReadDeviceAsync(dev, key)) != null) break;
            if (DeviceReader.OnceAnswered(key, reading) is { } shown) result.Add(shown);
        }
        return result;
    }

    static async Task<Reading?> ReadDeviceAsync(HidDevice dev, string key)
    {
        using var handle = Hid.OpenShared(dev.Path);
        if (handle.IsInvalid) return null;
        foreach (byte transaction in new byte[] { 0x1F, 0x3F, 0xFF }) // depends on the model
        {
            // 0 comes from devices without a battery.
            if (await AskAsync(handle, transaction, BatteryLevel) is not { } level || level == 0) continue;
            bool charging = await AskAsync(handle, transaction, ChargingStatus) == 1;
            return new(key, dev.Product, DeviceReader.KindFromName(dev.Product), Percent(level), charging);
        }
        return null;
    }

    static async Task<byte?> AskAsync(SafeFileHandle handle, byte transaction, byte command)
    {
        if (!Hid.SetFeature(handle, Request(transaction, command))) return null;
        for (int poll = 0; poll < 5; poll++)
        {
            await Task.Delay(40);
            var reply = new byte[91];
            if (!Hid.GetFeature(handle, reply)) return null;
            Log.Write("RAZER " + Convert.ToHexString(reply, 0, 12));
            if (reply[1] is not (0 or Busy)) return Parse(reply, transaction, command);
        }
        return null;
    }

    internal static byte[] Request(byte transaction, byte command)
    {
        var report = new byte[91];
        report[2] = transaction;
        report[6] = 2; // data size
        report[7] = PowerClass;
        report[8] = command;
        report[89] = Checksum(report);
        return report;
    }

    static byte Checksum(byte[] report) => report[3..89].Aggregate((byte)0, (sum, b) => (byte)(sum ^ b));

    internal static byte? Parse(byte[] r, byte transaction, byte command) =>
        r[1] == Done && r[2] == transaction && r[7] == PowerClass && r[8] == command && r[89] == Checksum(r) ? r[10] : null;

    internal static int Percent(byte level) => Math.Max(1, (int)Math.Round(level * 100 / 255.0));
}
