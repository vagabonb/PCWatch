using RenderWatch.App.ViewModels;
using RenderWatch.Core.Models;

namespace RenderWatch.Tests;

public sealed class GpuDisplayReadingTests
{
    [Fact]
    public void KeepsLastReadingsWithoutAddingDataToTheActualSample()
    {
        var readings = new GpuDisplayReadings();
        readings.Observe(new HardwareMetrics
        {
            GpuName = "NVIDIA GeForce RTX",
            GpuUsagePercent = 20,
            GpuTemperatureC = 44,
            GpuClockMhz = 210,
            GpuPowerWatts = 8,
            VramUsedGb = 2,
            VramAvailableGb = 6,
            VramTotalGb = 8,
            VramUsagePercent = 25
        });

        var missed = new HardwareMetrics { GpuName = "nvidia geforce rtx", GpuUsagePercent = double.NaN };
        readings.Observe(missed);

        Assert.Equal("20%", readings.Current.GpuUsageMicro);
        Assert.Equal("44°", readings.Current.GpuTempMicro);
        Assert.Equal(210, readings.Current.GpuClockMhz);
        Assert.Equal(8, readings.Current.GpuPowerWatts);
        Assert.Equal(2, readings.Current.VramUsedGb);
        Assert.Equal(6, readings.Current.VramAvailableGb);
        Assert.Equal(8, readings.Current.VramTotalGb);
        Assert.Equal(25, readings.Current.VramUsagePercent);
        Assert.True(double.IsNaN(missed.GpuUsagePercent!.Value));
        Assert.Null(missed.GpuTemperatureC);
        Assert.Null(missed.VramUsagePercent);

        readings.Observe(new HardwareMetrics
            { GpuName = "NVIDIA GeForce RTX", GpuUsagePercent = 0, GpuTemperatureC = 45 });
        Assert.Equal("0%", readings.Current.GpuUsageMicro);
        Assert.Equal("45°", readings.Current.GpuTempMicro);
        Assert.Equal(25, readings.Current.VramUsagePercent);
    }

    [Fact]
    public void ClearsCachedValuesWhenTheSelectedAdapterChangesOrDisappears()
    {
        var readings = new GpuDisplayReadings();
        readings.Observe(new HardwareMetrics
            { GpuName = "NVIDIA GeForce RTX", GpuTemperatureC = 44, VramTotalGb = 8 });

        readings.Observe(new HardwareMetrics { GpuName = "Intel Iris Xe", GpuUsagePercent = 5 });
        Assert.Equal("Intel Iris Xe", readings.Current.GpuName);
        Assert.Equal("5%", readings.Current.GpuUsageMicro);
        Assert.Null(readings.Current.GpuTemperatureC);
        Assert.Null(readings.Current.VramTotalGb);

        readings.Observe(new HardwareMetrics());
        readings.Observe(new HardwareMetrics { GpuName = "Intel Iris Xe" });
        Assert.Null(readings.Current.GpuUsagePercent);
    }
}
