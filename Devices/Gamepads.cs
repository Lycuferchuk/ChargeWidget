using Windows.Gaming.Input;
using Windows.System.Power;

namespace ChargeWidget;

/// Wireless gamepads, through the battery report that Windows keeps for them.
static class Gamepads
{
    static bool _started;

    public static async Task<List<Reading>> ReadAsync()
    {
        var pads = RawGameController.RawGameControllers;
        if (!_started)
        {
            _started = true;
            await Task.Delay(500); // Windows fills the list in the background after the first request
            pads = RawGameController.RawGameControllers;
        }
        var result = new List<Reading>();
        foreach (var pad in pads.Where(p => p.IsWireless))
        {
            var battery = pad.TryGetBatteryReport();
            if (battery == null || battery.Status == BatteryStatus.NotPresent) continue;
            if (Percent(battery.RemainingCapacityInMilliwattHours, battery.FullChargeCapacityInMilliwattHours) is not { } level) continue;
            result.Add(new("gamepad-" + pad.NonRoamableId, pad.DisplayName, DeviceKind.Gamepad, level, battery.Status == BatteryStatus.Charging));
        }
        return result;
    }

    internal static int? Percent(int? remaining, int? full) =>
        remaining is >= 0 && full is > 0 ? Math.Clamp((int)Math.Round(remaining.Value * 100.0 / full.Value), 1, 100) : null;
}
