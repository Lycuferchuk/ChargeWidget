using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace TrayCharge;

enum DeviceKind { Mouse, Keyboard, Headphones, Gamepad, Other }

/// Level == null: the device is known but did not report a charge (asleep, off or unsupported).
record Reading(string Key, string Name, DeviceKind Kind, int? Level, bool Charging, string? Note = null);

static class DeviceReader
{
    public static async Task<List<Reading>> ReadAllAsync()
    {
        var hid = await Task.Run(() => Hid.Enumerate("vid_3837", "vid_3554"));
        var parts = await Task.WhenAll(
            Task.Run(() => Safe(() => ReadMchoseAsync(hid))),
            Task.Run(() => Safe(() => ReadCompxKeyboardAsync(hid))),
            Task.Run(() => Safe(ReadBluetoothAsync)));
        return parts.SelectMany(p => p).ToList();
    }

    static async Task<List<Reading>> Safe(Func<Task<List<Reading>>> read)
    {
        try { return await read(); }
        catch (Exception e) { Log.Write(e.ToString()); return []; }
    }

    // ---- MCHOSE mice (VID 3837), vendor collection FF01, 65-byte feature report.
    // Status query: report 0x11, command 0x06; everything after the report id is inverted.
    static async Task<List<Reading>> ReadMchoseAsync(List<HidDevice> hid)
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
                    if (ParseMchose(reply) is { } r) { (level, charging) = r; break; }
                }
            }
            result.Add(new("mchose-" + dev.Pid.ToString("X4"), dev.Product, DeviceKind.Mouse, level, charging));
        }
        return result;
    }

    static (int Level, bool Charging)? ParseMchose(byte[] reply)
    {
        byte mask = reply[1] == 0xF9 ? (byte)0xFF : (byte)0;
        byte At(int i) => (byte)(reply[i] ^ mask);
        if (At(1) != 0x06 || (At(2) | At(3) << 8) != 0x3837) return null;
        int flags = At(10), level = At(11);
        bool wireless = (flags & 7) == 1, linked = (flags & 8) != 0;
        if (wireless && !linked || level is < 1 or > 100) return null;
        return (level, At(12) == 1);
    }

    // ---- Compx keyboard receiver 3554:FA09 (AULA, MCHOSE and relatives), collection FF02:0002.
    // Request: report 0x13, command, packet count, last byte is a sum checksum.
    // A sleeping keyboard does not answer at all.
    const byte CompxBattery = 0x4A;

    static async Task<List<Reading>> ReadCompxKeyboardAsync(List<HidDevice> hid)
    {
        var result = new List<Reading>();
        foreach (var dev in hid.Where(d => d is { Vid: 0x3554, Pid: 0xFA09, UsagePage: 0xFF02, Usage: 2, OutputLength: 20 }))
        {
            (int Level, bool Charging)? status = null;
            using var handle = Hid.Open(dev.Path);
            if (!handle.IsInvalid)
            {
                using var stream = new FileStream(handle, FileAccess.ReadWrite, 0, true);
                if (await AskCompxBatteryAsync(stream) is { } reply) status = ParseCompx(reply);
            }
            bool charging = status?.Charging ?? false;
            // On a cable the firmware answers with a placeholder level, so it is not shown.
            result.Add(new("compx-fa09", "Клавіатура 2.4 ГГц", DeviceKind.Keyboard,
                charging ? null : status?.Level, charging, charging ? "Живиться від кабелю" : null));
        }
        return result;
    }

    static async Task<byte[]?> AskCompxBatteryAsync(FileStream stream)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var query = new byte[20];
            query[0] = 0x13; query[1] = CompxBattery; query[2] = (byte)(attempt & 1); // firmwares differ in which they accept
            query[19] = Sum(query);
            using var timeout = new CancellationTokenSource(1300);
            try
            {
                await stream.WriteAsync(query, timeout.Token);
                while (true)
                {
                    var reply = new byte[20];
                    int n = await stream.ReadAsync(reply, timeout.Token);
                    Log.Write("COMPX " + Convert.ToHexString(reply, 0, n));
                    if (n == 20 && IsCompxReply(reply)) return reply;
                }
            }
            catch (OperationCanceledException) { }
        }
        return null;
    }

    static byte Sum(byte[] r) => (byte)r.Take(19).Sum(b => b);

    static bool IsCompxReply(byte[] r) =>
        r[0] == 0x13 && (r[1] & 0x7F) == CompxBattery
        && r.Skip(4).Take(15).Any(b => b != 0)                         // not an echo of the request
        && (r[19] == Sum(r) || r[19] == 0 && r[2] == 1 && r[3] == 0);  // MCHOSE leaves the checksum at 0

    static (int Level, bool Charging)? ParseCompx(byte[] r) =>
        r[5] is >= 1 and <= 100 ? (r[5], r[6] >> 4 == 1) : null;

    // ---- Bluetooth: standard Battery Service, then the level Windows itself keeps for the device.
    const string BatteryProperty = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    const string InstanceProperty = "System.Devices.DeviceInstanceId";

    sealed class BtEntry { public string Name = ""; public DeviceKind Kind = DeviceKind.Other; public bool Connected; public List<int> Levels = []; }

    static async Task<List<Reading>> ReadBluetoothAsync()
    {
        var found = new Dictionary<string, BtEntry>();
        BtEntry Entry(ulong address, string name)
        {
            var key = address.ToString("X12");
            if (!found.TryGetValue(key, out var e)) found[key] = e = new BtEntry { Name = name };
            return e;
        }

        foreach (var info in await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)))
        {
            using var dev = await BluetoothLEDevice.FromIdAsync(info.Id);
            if (dev == null) continue;
            var e = Entry(dev.BluetoothAddress, info.Name);
            e.Kind = FromAppearance(dev.Appearance.RawValue);
            if (dev.ConnectionStatus != BluetoothConnectionStatus.Connected) continue;
            e.Connected = true;
            try { e.Levels = await ReadGattAsync(dev); }
            catch (Exception ex) { Log.Write($"GATT {info.Name}: {ex.Message}"); }
        }
        foreach (var info in await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true)))
        {
            using var dev = await BluetoothDevice.FromIdAsync(info.Id);
            if (dev == null) continue;
            var e = Entry(dev.BluetoothAddress, info.Name);
            e.Connected |= dev.ConnectionStatus == BluetoothConnectionStatus.Connected;
            if (e.Kind == DeviceKind.Other) e.Kind = FromClass(dev.ClassOfDevice);
        }

        if (found.Values.Any(e => e.Connected && e.Levels.Count == 0))
        {
            foreach (var node in await DeviceInformation.FindAllAsync("", [BatteryProperty, InstanceProperty], DeviceInformationKind.Device))
            {
                if (!node.Properties.TryGetValue(BatteryProperty, out var raw) || raw is not byte level || level > 100) continue;
                var id = (node.Properties[InstanceProperty] as string ?? node.Id).ToUpperInvariant();
                foreach (var (address, e) in found)
                    if (e.Connected && e.Levels.Count == 0 && id.Contains(address)) e.Levels.Add(level);
            }
        }

        return found.Where(p => p.Value.Connected).Select(p => new Reading("bt-" + p.Key, p.Value.Name, p.Value.Kind,
            p.Value.Levels.Count > 0 ? p.Value.Levels.Min() : null, false,
            p.Value.Levels.Count == 0 ? "Не повідомляє заряд"
            : p.Value.Levels.Count > 1 ? string.Join(" / ", p.Value.Levels.Select(l => l + "%")) : null)).ToList();
    }

    static async Task<List<int>> ReadGattAsync(BluetoothLEDevice dev)
    {
        var levels = new List<int>();
        var services = await dev.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Uncached);
        foreach (var service in services.Services)
            using (service)
            {
                var chars = await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel);
                foreach (var c in chars.Characteristics)
                {
                    var value = await c.ReadValueAsync(BluetoothCacheMode.Uncached);
                    if (value.Status != GattCommunicationStatus.Success || value.Value.Length == 0) continue;
                    int level = DataReader.FromBuffer(value.Value).ReadByte();
                    if (level is > 0 and <= 100) levels.Add(level); // 0 = that earbud is absent
                }
            }
        return levels;
    }

    static DeviceKind FromAppearance(ushort a) => a switch
    {
        0x03C1 => DeviceKind.Keyboard,
        0x03C2 => DeviceKind.Mouse,
        0x03C3 or 0x03C4 => DeviceKind.Gamepad,
        _ when a >> 6 == 0x25 => DeviceKind.Headphones,
        _ => DeviceKind.Other
    };

    static DeviceKind FromClass(BluetoothClassOfDevice c)
    {
        if (c.MajorClass == BluetoothMajorClass.AudioVideo) return DeviceKind.Headphones;
        if (c.MajorClass != BluetoothMajorClass.Peripheral) return DeviceKind.Other;
        int minor = (int)c.MinorClass;
        if ((minor & 0x20) != 0) return DeviceKind.Mouse;
        if ((minor & 0x10) != 0) return DeviceKind.Keyboard;
        return (minor & 0x0F) is 1 or 2 ? DeviceKind.Gamepad : DeviceKind.Other;
    }
}
