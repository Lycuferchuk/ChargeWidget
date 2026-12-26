using static ChargeWidget.Language;

namespace ChargeWidget;

/// 2.4 GHz receivers built on Compx chips, sold under many brands. Vendor collection FF02:0002.
static class Compx
{
    public static readonly string[] Vendors = ["vid_3554", "vid_373b", "vid_3710", "vid_3770", "vid_33e4", "vid_3662"];

    static bool IsVendorCollection(HidDevice d, int length) => d is { UsagePage: 0xFF02, Usage: 2 } && d.OutputLength == length;

    // ---- Keyboards on the receiver 3554:FA09 (AULA, MCHOSE and relatives).
    // Request: report 0x13, command, packet count, last byte is a sum checksum.
    const byte KeyboardBattery = 0x4A;

    public static async Task<List<Reading>> ReadKeyboardsAsync(List<HidDevice> hid)
    {
        var result = new List<Reading>();
        foreach (var dev in hid.Where(d => d is { Vid: 0x3554, Pid: 0xFA09 } && IsVendorCollection(d, 20)))
        {
            var status = await DeviceReader.TryAsync("Compx keyboard", () => AskKeyboardAsync(dev));
            bool charging = status?.Charging ?? false;
            // On a cable the firmware answers with a placeholder level, so it is not shown.
            result.Add(new("compx-fa09" + dev.Copy, Text("2.4 GHz keyboard", "Клавіатура 2.4 ГГц"), DeviceKind.Keyboard,
                charging ? null : status?.Level, charging, charging ? Text("Powered by cable", "Живиться від кабелю") : null));
        }
        return result;
    }

    static async Task<(int Level, bool Charging)?> AskKeyboardAsync(HidDevice dev)
    {
        using var channel = HidChannel.Open(dev.Path);
        for (int attempt = 0; attempt < 3 && channel != null; attempt++)
        {
            var query = new byte[20];
            query[0] = 0x13; query[1] = KeyboardBattery; query[2] = (byte)(attempt & 1); // firmwares differ in which they accept
            query[19] = Sum(query);
            if (await channel.AskAsync(query, IsKeyboardReply, 1300) is { } reply) return ParseKeyboard(reply);
        }
        return null;
    }

    static byte Sum(byte[] r) => (byte)r.Take(19).Sum(b => b);

    internal static bool IsKeyboardReply(byte[] r) =>
        r.Length == 20 && r[0] == 0x13 && (r[1] & 0x7F) == KeyboardBattery
        && r.Skip(4).Take(15).Any(b => b != 0)                         // not an echo of the request
        && (r[19] == Sum(r) || r[19] == 0 && r[2] == 1 && r[3] == 0);  // MCHOSE leaves the checksum at 0

    internal static (int Level, bool Charging)? ParseKeyboard(byte[] r) =>
        r[5] is >= 1 and <= 100 ? (r[5], r[6] >> 4 == 1) : null;

    // ---- Mice: 17-byte report 0x08, command 0x04. The bytes of a whole report add up to 0x55.
    public static async Task<List<Reading>> ReadMiceAsync(List<HidDevice> hid)
    {
        var result = new List<Reading>();
        foreach (var dev in hid.Where(d => IsVendorCollection(d, 17)).DistinctBy(d => (d.Vid, d.Pid, d.Copy)))
        {
            var key = $"compx-{dev.Vid:X4}-{dev.Pid:X4}{dev.Copy}";
            var reading = await DeviceReader.TryAsync(key, async () =>
            {
                using var channel = HidChannel.Open(dev.Path);
                if (channel == null || await channel.AskAsync(MouseQuery(), IsMouseReply, 1000) is not { } reply) return null;
                return new Reading(key, dev.Product.Length > 0 ? dev.Product : Text("2.4 GHz mouse", "Миша 2.4 ГГц"), DeviceKind.Mouse, reply[6], reply[7] == 1);
            });
            if (DeviceReader.OnceAnswered(key, reading) is { } shown) result.Add(shown);
        }
        return result;
    }

    internal static byte[] MouseQuery()
    {
        var query = new byte[17];
        query[0] = 0x08; query[1] = 0x04;
        query[16] = 0x55 - 0x08 - 0x04;
        return query;
    }

    internal static bool IsMouseReply(byte[] r) =>
        r.Length == 17 && r[0] == 0x08 && r[1] == 0x04 && r[2] == 0 && (byte)r.Sum(b => b) == 0x55
        && r[5] != 0                    // payload length; 0 in an echo of the request
        && r[6] is >= 1 and <= 100;
}
