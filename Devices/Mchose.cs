namespace ChargeWidget;

/// MCHOSE mice (VID 3837), vendor collection FF01, 65-byte feature report.
/// Status query: report 0x11, command 0x06; everything after the report id is inverted.
static class Mchose
{
    public static async Task<List<Reading>> ReadAsync(List<HidDevice> hid)
    {
        var result = new List<Reading>();
        foreach (var dev in hid.Where(d => d.Vid == 0x3837 && d.UsagePage == 0xFF01 && d.FeatureLength == 65))
        {
            int? level = null; bool charging = false;
            using var handle = Hid.Open(dev.Path);
            for (int attempt = 0; attempt < 3 && level == null && !handle.IsInvalid; attempt++)
            {
                var query = new byte[65];
                Array.Fill(query, (byte)0xFF);
                query[0] = 0x11;
                query[1] = 0x06 ^ 0xFF;
                if (!Hid.SetFeature(handle, query)) { Log.Write("MCHOSE: SetFeature failed"); break; }

                for (int poll = 0; poll < 6; poll++)
                {
                    await Task.Delay(75);
                    var reply = new byte[65];
                    reply[0] = 0x11;
                    if (!Hid.GetFeature(handle, reply)) continue;
                    Log.Write("MCHOSE " + Convert.ToHexString(reply, 0, 16));
                    if (Parse(reply) is { } r) { (level, charging) = r; break; }
                }
            }
            result.Add(new("mchose-" + dev.Pid.ToString("X4"), dev.Product, DeviceKind.Mouse, level, charging));
        }
        return result;
    }

    internal static (int Level, bool Charging)? Parse(byte[] reply)
    {
        byte mask = reply[1] == 0xF9 ? (byte)0xFF : (byte)0;
        byte At(int i) => (byte)(reply[i] ^ mask);
        if (At(1) != 0x06 || (At(2) | At(3) << 8) != 0x3837) return null;
        int flags = At(10), level = At(11);
        bool wireless = (flags & 7) == 1, linked = (flags & 8) != 0;
        if (wireless && !linked || level is < 1 or > 100) return null;
        return (level, At(12) == 1);
    }
}
