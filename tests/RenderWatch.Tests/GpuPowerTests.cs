using RenderWatch.Core.Hardware;

namespace RenderWatch.Tests;

public sealed class GpuPowerTests
{
    [Theory]
    [InlineData(575d, 99d, false, 575d)]
    [InlineData(590d, 0d, false, 590d)]
    [InlineData(590d, 99d, true, 590d)]
    [InlineData(220d, 99d, true, 220d)]
    [InlineData(590d, 0d, true, null)]
    [InlineData(590d, null, true, null)]
    [InlineData(0d, 0d, true, 0d)]
    [InlineData(-1d, 20d, false, null)]
    [InlineData(double.NaN, 20d, false, null)]
    public void KeepsRealPowerAndRejectsKnownMobileIdleGlitch(double watts, double? load, bool mobile, double? expected)
    {
        Assert.Equal(expected, GpuPowerReading.Normalize(watts, load, mobile));
    }
}
