using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;
using static ChargeWidget.Language;

namespace ChargeWidget;

/// Bluetooth devices: the standard Battery Service, then Samsung's channel, then the level Windows itself keeps for the device.
static class Bluetooth
{
    const string BatteryProperty = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    const string InstanceProperty = "System.Devices.DeviceInstanceId";

    sealed class BtEntry { public string Name = ""; public DeviceKind Kind = DeviceKind.Other; public bool Connected; public List<int> Levels = []; public EarbudLevels? Earbuds; }

    public static async Task<List<Reading>> ReadAsync()
    {
        var found = new Dictionary<string, BtEntry>();
        BtEntry Entry(ulong address, string name)
        {
            var key = address.ToString("X12");
            if (!found.TryGetValue(key, out var e)) found[key] = e = new BtEntry { Name = name };
            return e;
        }

        foreach (var info in await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)))
            await DeviceReader.TryAsync<object>(info.Name, async () =>
            {
                using var dev = await BluetoothLEDevice.FromIdAsync(info.Id);
                if (dev == null) return null;
                var e = Entry(dev.BluetoothAddress, info.Name);
                e.Kind = FromAppearance(dev.Appearance.RawValue);
                if (dev.ConnectionStatus != BluetoothConnectionStatus.Connected) return null;
                e.Connected = true;
                e.Levels = await ReadGattAsync(dev);
                return null;
            });
        foreach (var info in await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true)))
            await DeviceReader.TryAsync<object>(info.Name, async () =>
            {
                using var dev = await BluetoothDevice.FromIdAsync(info.Id);
                if (dev == null) return null;
                var e = Entry(dev.BluetoothAddress, info.Name);
                e.Connected |= dev.ConnectionStatus == BluetoothConnectionStatus.Connected;
                if (e.Kind == DeviceKind.Other) e.Kind = FromClass(dev.ClassOfDevice);
                if (e.Connected && e.Levels.Count == 0 && await GalaxyBuds.ReadAsync(dev) is { } buds)
                {
                    e.Earbuds = buds;
                    e.Levels = new[] { buds.Left, buds.Right }.OfType<int>().ToList();
                }
                return null;
            });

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
            p.Value.Levels.Count == 0 ? Text("Does not report its battery", "Не повідомляє заряд")
            : p.Value.Levels.Count > 1 ? string.Join(" / ", p.Value.Levels.Select(l => l + "%")) : null, p.Value.Earbuds)).ToList();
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
