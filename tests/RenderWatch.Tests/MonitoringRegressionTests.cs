using RenderWatch.App.Services;
using RenderWatch.App.ViewModels;
using RenderWatch.Core.Hardware;
using RenderWatch.Core.Models;

namespace RenderWatch.Tests;

public sealed class MonitoringRegressionTests
{
    [Theory]
    [InlineData(false, 70, 105)]
    [InlineData(true, 20, 55)]
    public void PowerKeepsTheSameGpuAcrossMissingSamples(bool integrated, double total, double charging)
    {
        var gpu = new GpuDisplayReadings();
        var sample = new HardwareMetrics
        {
            CpuPowerWatts = 20, GpuName = "GPU A", GpuPowerWatts = 50, GpuPowerIsIntegrated = integrated
        };
        gpu.Observe(sample);
        Assert.Equal(total, SystemPowerReading.Calculate(sample, gpu.Current, null).Watts);

        var gap = new HardwareMetrics { CpuPowerWatts = 20, GpuName = "GPU A" };
        gpu.Observe(gap);
        Assert.Equal(total, SystemPowerReading.Calculate(gap, gpu.Current, null).Watts);
        var battery = new BatteryReading(51, BatteryMode.Charging, 35, null);
        Assert.Equal(charging, SystemPowerReading.Calculate(gap, gpu.Current, battery).Watts);
        Assert.Null(gap.GpuPowerWatts);
        Assert.Equal(35, SystemPowerReading.Calculate(gap, gpu.Current, battery with { Mode = BatteryMode.OnBattery }).Watts);
        gap.PowerSupplyOutputWatts = 91;
        Assert.Equal(91, SystemPowerReading.Calculate(gap, gpu.Current, null).Watts);
        gap.PowerSupplyOutputWatts = null;
        gap.GpuName = "GPU B";
        gpu.Observe(gap);
        Assert.Equal(20, SystemPowerReading.Calculate(gap, gpu.Current, null).Watts);
    }

    [Fact]
    public void EstimatedPowerIsNeverPresentedAsMeasured()
    {
        var sample = new HardwareMetrics { CpuPowerWatts = 31.7, CpuPowerIsEstimated = true };
        Assert.Equal("Недоступно", sample.CpuPowerDisplay);
        Assert.Null(SystemPowerReading.Calculate(sample, new HardwareMetrics(), null).Watts);
    }

    [Fact]
    public void LowLoadDoesNotOverrideReportedClock()
    {
        var result = new HardwareMetrics();
        var source = new HardwareMetrics
        {
            GpuName = "NVIDIA", GpuClockMhz = 2175, GpuPowerWatts = 3, GpuUsagePercent = 0
        };
        Assert.True(CompositeHardwareMonitor.MergeGpuReadings(result, source, true));
        Assert.Equal(2175, result.GpuClockMhz);
    }

    [Fact]
    public void DummyAcpiReadingsBackOffLikeEmptyResultsAndRecover()
    {
        var fallback = new AcpiTemperatureFallback();
        int calls = 0;
        List<(string, double, bool)> Probe()
        {
            calls++;
            return [("CPU", 28, true), ("ambient", 25, false)];
        }

        Assert.Null(fallback.Read(0, Probe));
        Assert.Null(fallback.Read(100, Probe));
        Assert.Null(fallback.Read(60_099, Probe));
        Assert.Equal(2, calls);
        foreach (long time in new[] { 60_100, 120_100, 180_100, 480_099 })
            Assert.Null(fallback.Read(time, Probe));
        Assert.Equal(5, calls);
        Assert.Equal(51, fallback.Read(480_100, () => [("CPU", 51, true), ("board", 70, false)]));
        Assert.Null(fallback.Read(480_200, Probe));
        Assert.Equal(42, fallback.Read(480_300, () => [("CPU", 42, true)]));
    }
}
