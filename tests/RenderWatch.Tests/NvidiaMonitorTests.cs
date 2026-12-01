using RenderWatch.Core.Hardware;
using RenderWatch.Core.Models;
using static RenderWatch.Core.Hardware.NvmlMonitor.NvmlReturn;

namespace RenderWatch.Tests;

public sealed class NvidiaMonitorTests
{
    [Theory]
    [InlineData((int)GpuIsLost)]
    [InlineData((int)ResetRequired)]
    [InlineData((int)DriverNotLoaded)]
    [InlineData((int)NvmlMonitor.NvmlReturn.Timeout)]
    public async Task ReopensTheAdapterAfterRecoverableDriverFailure(int failure)
    {
        long now = 0;
        int opened = 0;
        int reads = 0;
        using var monitor = new NvmlMonitor(
            () => { opened++; return Success; },
            metrics =>
            {
                if (++reads == 2) return (NvmlMonitor.NvmlReturn)failure;
                metrics.GpuTemperatureC = 44;
                return Success;
            }, () => { }, () => now);

        await monitor.InitializeAsync();
        Assert.Equal(44, (await monitor.GetMetricsAsync()).GpuTemperatureC);

        now = 500;
        Assert.Null((await monitor.GetMetricsAsync()).GpuTemperatureC);
        Assert.False(monitor.IsAvailable);
        Assert.Null((await monitor.GetMetricsAsync()).GpuTemperatureC);
        Assert.Equal(2, reads);

        now = 4_000;
        Assert.Equal(44, (await monitor.GetMetricsAsync()).GpuTemperatureC);
        Assert.Equal(2, opened);
    }

    [Fact]
    public void SkipsDuplicateNvidiaPollingOnlyWhenAllReadingsAreAvailable()
    {
        var metrics = new HardwareMetrics
        {
            GpuUsagePercent = 0,
            GpuTemperatureC = 31,
            GpuClockMhz = 210,
            GpuPowerWatts = 8,
            VramUsedGb = 2,
            VramTotalGb = 12,
            VramAvailableGb = 10,
            VramUsagePercent = 16.7
        };
        metrics.Fans.Add(new FanMetric { Rpm = 0, Percent = 0 });

        Assert.False(CompositeHardwareMonitor.NeedsNvidiaFallback(metrics, false));
        metrics.Fans[0].Rpm = null;
        Assert.True(CompositeHardwareMonitor.NeedsNvidiaFallback(metrics, false));
        Assert.False(CompositeHardwareMonitor.NeedsNvidiaFallback(null, true));
    }

    [Theory]
    [InlineData("AMD Radeon Graphics", false)]
    [InlineData("NVIDIA GeForce RTX", true)]
    public void DoesNotCombineReadingsFromOtherOrAmbiguousAdapters(string fallbackName, bool ambiguous)
    {
        var target = new HardwareMetrics { GpuName = "NVIDIA GeForce RTX", GpuUsagePercent = 0 };
        var fallback = new HardwareMetrics
        {
            GpuName = fallbackName, GpuNameIsAmbiguous = ambiguous, GpuTemperatureC = 53, VramUsedGb = 2
        };

        Assert.False(CompositeHardwareMonitor.MergeGpuReadings(target, fallback, isMobileNvidia: true));
        Assert.Null(target.GpuTemperatureC);
        Assert.Null(target.VramUsedGb);
        Assert.Equal(0d, target.GpuUsagePercent);
    }

    [Fact]
    public void SameAdapterCanSupplyMissingReadingsWithoutReplacingPrimaryValues()
    {
        var target = new HardwareMetrics { GpuName = "NVIDIA GeForce RTX", GpuUsagePercent = 0, VramTotalGb = 8 };
        var fallback = new HardwareMetrics
        {
            GpuName = "NVIDIA GeForce RTX", GpuUsagePercent = 22, GpuTemperatureC = 53,
            VramUsedGb = 2, VramAvailableGb = 6, VramUsagePercent = 25
        };

        Assert.True(CompositeHardwareMonitor.MergeGpuReadings(target, fallback, isMobileNvidia: true));
        Assert.Equal(0d, target.GpuUsagePercent);
        Assert.Equal(53d, target.GpuTemperatureC);
        Assert.Equal(2d, target.VramUsedGb);
        Assert.Equal(8d, target.VramTotalGb);
    }

    [Fact]
    public void AllowsIntegratedGraphicsToTakeOverWhenNvidiaReportsNoSensors()
    {
        var target = new HardwareMetrics();
        var nvidia = new HardwareMetrics { GpuName = "NVIDIA GeForce RTX" };
        var integrated = new HardwareMetrics { GpuName = "AMD Radeon Graphics", GpuUsagePercent = 12 };

        Assert.False(CompositeHardwareMonitor.MergeGpuReadings(target, nvidia, isMobileNvidia: true));
        Assert.True(CompositeHardwareMonitor.MergeGpuReadings(target, integrated, isMobileNvidia: false));
        Assert.Equal("AMD Radeon Graphics", target.GpuName);
        Assert.Equal(12d, target.GpuUsagePercent);
    }
}
