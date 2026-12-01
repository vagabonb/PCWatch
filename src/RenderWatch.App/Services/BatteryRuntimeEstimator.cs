namespace RenderWatch.App.Services;

internal sealed class BatteryRuntimeEstimator
{
    private const double SteadyTimeConstantMs = 16_000;
    private const double LoadChangeTimeConstantMs = 5_000;
    private const double RelativeChangeThreshold = 0.20;
    private const long ResetGapMs = 12_000;
    private SmoothedReading _watts;
    private SmoothedReading _windowsSeconds;

    internal BatteryReading? Update(BatteryReading? reading, long now)
    {
        if (reading is not { Mode: BatteryMode.OnBattery })
        {
            _watts = default;
            _windowsSeconds = default;
            return reading;
        }

        double? watts = _watts.Update(reading.Watts, now, minimumChange: 2);
        if (reading.EnergyWh is > 0 and double energy && watts is > 0)
        {
            double estimate = energy / watts.Value * 3_600;
            if (estimate > 0 && estimate < TimeSpan.MaxValue.TotalSeconds)
            {
                _windowsSeconds = default;
                return reading with { Remaining = TimeSpan.FromSeconds(estimate) };
            }
        }

        double? seconds = _windowsSeconds.Update(reading.Remaining?.TotalSeconds, now, minimumChange: 60);
        var remaining = seconds is > 0 ? TimeSpan.FromSeconds(seconds.Value) : (TimeSpan?)null;
        return reading with { Remaining = remaining };
    }

    private struct SmoothedReading
    {
        private long _lastSampleAt;
        private double? _average;
        private double _previous;
        private double _older;

        internal double? Update(double? value, long now, double minimumChange)
        {
            if (value is not > 0 || !double.IsFinite(value.Value)) return null;

            double sample = value.Value;
            long elapsed = now - _lastSampleAt;
            _lastSampleAt = now;
            if (_average is not double previousAverage || elapsed is < 0 or >= ResetGapMs)
            {
                _older = _previous = sample;
                return _average = sample;
            }

            // A median of three rejects single-sample spikes before detecting a sustained change.
            double median = Math.Clamp(sample, Math.Min(_older, _previous), Math.Max(_older, _previous));
            _older = _previous;
            _previous = sample;
            double change = median - previousAverage;
            double threshold = Math.Max(minimumChange, previousAverage * RelativeChangeThreshold);
            double timeConstant = Math.Abs(change) >= threshold ? LoadChangeTimeConstantMs : SteadyTimeConstantMs;
            double weight = 1 - Math.Exp(-elapsed / timeConstant);
            _average = previousAverage + change * weight;
            return _average;
        }
    }
}
