namespace RenderWatch.App.Services;

internal sealed class BatteryRuntimeEstimator
{
    private const double TimeConstantMs = 30_000;
    private const long ResetGapMs = 90_000;
    private SmoothedReading _watts;
    private SmoothedReading _windowsSeconds;

    internal BatteryReading? Update(BatteryReading? reading, long now)
    {
        if (reading is { Mode: BatteryMode.Charging or BatteryMode.PluggedIn })
        {
            _watts = default;
            _windowsSeconds = default;
        }
        if (reading is not { Mode: BatteryMode.OnBattery }) return reading;

        double? watts = _watts.Update(reading.Watts, now);
        double? windowsSeconds = _windowsSeconds.Update(reading.Remaining?.TotalSeconds, now);
        double? seconds = reading.Remaining is { TotalSeconds: > 0 } ? windowsSeconds : null;
        if (reading.EnergyWh is > 0 && watts is > 0)
        {
            double estimate = reading.EnergyWh.Value / watts.Value * 3_600;
            if (double.IsFinite(estimate) && estimate < TimeSpan.MaxValue.TotalSeconds) seconds = estimate;
        }

        var remaining = seconds is > 0 ? TimeSpan.FromSeconds(seconds.Value) : (TimeSpan?)null;
        return reading with { Remaining = remaining };
    }

    private struct SmoothedReading
    {
        private long _lastSampleAt;
        private double? _average;

        internal double? Update(double? value, long now)
        {
            long elapsed = now - _lastSampleAt;
            if (elapsed is < 0 or >= ResetGapMs) _average = null;
            if (value is not > 0 || !double.IsFinite(value.Value)) return _average;

            double weight = 1 - Math.Exp(-elapsed / TimeConstantMs);
            _average = _average is double previous ? previous + (value.Value - previous) * weight : value;
            _lastSampleAt = now;
            return _average;
        }
    }
}
