using Windows.Gaming.Input;
using Windows.System.Power;

namespace ChargeWidget;

record Gamepad(Reading Reading, bool Bluetooth);

/// Wireless gamepads, through the battery report that Windows keeps for them.
static class Gamepads
{
    static bool _started;

    public static async Task<List<Gamepad>> ReadAsync()
    {
        var pads = RawGameController.RawGameControllers;
        if (!_started)
        {
            _started = true;
            await Task.Delay(500); // Windows fills the list in the background after the first request
            pads = RawGameController.RawGameControllers;
        }
        var bluetooth = Hid.Paths().Where(IsBluetooth).ToList();
        var result = new List<Gamepad>();
        foreach (var pad in pads)
            if (await DeviceReader.TryAsync("Gamepad", () => Task.FromResult(Read(pad))) is { } reading)
                result.Add(new(reading, bluetooth.Any(path => IsModel(path, pad.HardwareVendorId, pad.HardwareProductId))));
        return result;
    }

    static Reading? Read(RawGameController pad)
    {
        if (!pad.IsWireless || pad.TryGetBatteryReport() is not { } battery || battery.Status == BatteryStatus.NotPresent) return null;
        if (Percent(battery.RemainingCapacityInMilliwattHours, battery.FullChargeCapacityInMilliwattHours) is not { } level) return null;
        return new("gamepad-" + pad.NonRoamableId, pad.DisplayName, DeviceKind.Gamepad, level, battery.Status == BatteryStatus.Charging);
    }

    // Paths of Bluetooth HID devices start with the id of the classic or the low energy HID service.
    static bool IsBluetooth(string path) =>
        path.Contains("{00001124-", StringComparison.OrdinalIgnoreCase) || path.Contains("{00001812-", StringComparison.OrdinalIgnoreCase);

    /// Such a path has the vendor with a prefix for its source: "vid&02045e_pid&0b13".
    internal static bool IsModel(string path, ushort vendor, ushort product) =>
        path.Contains($"{vendor:x4}_pid&{product:x4}", StringComparison.OrdinalIgnoreCase);

    /// Windows lists a Bluetooth gamepad among the Bluetooth devices and among the gamepads. Each such pair becomes
    /// one entry, with the level from whichever side knows it; all other gamepads are added.
    internal static List<Reading> Merge(List<Reading> bluetooth, List<Gamepad> gamepads)
    {
        var result = bluetooth.ToList();
        var free = bluetooth.Where(r => r.Kind == DeviceKind.Gamepad).ToList();
        foreach (var pad in gamepads.OrderByDescending(p => p.Bluetooth))
        {
            var twin = free.FirstOrDefault(r => r.Name == pad.Reading.Name) ?? (pad.Bluetooth ? free.FirstOrDefault() : null);
            if (twin == null) { result.Add(pad.Reading); continue; }
            free.Remove(twin);
            if (twin.Level == null) result[result.IndexOf(twin)] = twin with { Level = pad.Reading.Level, Charging = pad.Reading.Charging, Note = null };
        }
        return result;
    }

    internal static int? Percent(int? remaining, int? full) =>
        remaining is >= 0 && full is > 0 ? Math.Clamp((int)Math.Round(remaining.Value * 100.0 / full.Value), 1, 100) : null;
}
