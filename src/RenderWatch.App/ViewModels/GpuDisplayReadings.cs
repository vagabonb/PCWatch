using RenderWatch.Core.Models;

namespace RenderWatch.App.ViewModels;

internal sealed class GpuDisplayReadings
{
    public HardwareMetrics Current { get; private set; } = new();

    public void Observe(HardwareMetrics sample)
    {
        var name = string.IsNullOrWhiteSpace(sample.GpuName) ? null : sample.GpuName;
        if (!string.Equals(Current.GpuName, name, StringComparison.OrdinalIgnoreCase))
            Current = new HardwareMetrics { GpuName = name };

        if (name is null) return;

        Current.GpuUsagePercent = Valid(sample.GpuUsagePercent) ?? Current.GpuUsagePercent;
        if (sample.GpuTemperatureC > 5)
            Current.GpuTemperatureC = Valid(sample.GpuTemperatureC) ?? Current.GpuTemperatureC;
        Current.GpuClockMhz = Valid(sample.GpuClockMhz) ?? Current.GpuClockMhz;
        if (Valid(sample.GpuPowerWatts) is double watts)
        {
            Current.GpuPowerWatts = watts;
            Current.GpuPowerIsIntegrated = sample.GpuPowerIsIntegrated;
        }
        Current.VramUsedGb = Valid(sample.VramUsedGb) ?? Current.VramUsedGb;
        Current.VramAvailableGb = Valid(sample.VramAvailableGb) ?? Current.VramAvailableGb;
        Current.VramTotalGb = Valid(sample.VramTotalGb) ?? Current.VramTotalGb;
        Current.VramUsagePercent = Valid(sample.VramUsagePercent) ?? Current.VramUsagePercent;
    }

    private static double? Valid(double? reading) =>
        reading is double value && double.IsFinite(value) && value >= 0 ? value : null;
}
