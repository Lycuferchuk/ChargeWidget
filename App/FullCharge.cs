namespace ChargeWidget;

/// Notices the moment when a device on charge reaches 100%.
sealed class FullCharge
{
    const int Full = 100, Used = 95;

    /// Devices that have not been full since they were last used, and whether they were charging at the latest level.
    readonly Dictionary<string, bool> _filling = [];
    readonly HashSet<string> _full = [];

    /// The devices that have become full since the previous readings.
    /// One that is already full when first seen is not among them.
    public List<Reading> Update(List<Reading> readings)
    {
        foreach (var gone in _filling.Keys.Concat(_full).Except(readings.Select(r => r.Key)).ToList())
        {
            _filling.Remove(gone);
            _full.Remove(gone);
        }
        return readings.Where(BecameFull).ToList();
    }

    bool BecameFull(Reading r)
    {
        if (r.Level is not { } level)
        {
            // Asleep, or charging without a level. The latter may still end with a clear "complete", but must not count
            // as charging: a level of 100% after it may also mean that a full device was unplugged.
            if (r.Charging && !_full.Contains(r.Key)) _filling.TryAdd(r.Key, false);
            return false;
        }
        if (level >= Full)
        {
            _full.Add(r.Key);
            // Some devices stop reporting that they charge once they are full.
            return _filling.Remove(r.Key, out bool wasCharging) && (r.Charging || r.Complete || wasCharging);
        }
        // On a cable a full battery may drop a little and fill up again; that is not news.
        if (level <= Used) _full.Remove(r.Key);
        if (!_full.Contains(r.Key)) _filling[r.Key] = r.Charging;
        return false;
    }
}
