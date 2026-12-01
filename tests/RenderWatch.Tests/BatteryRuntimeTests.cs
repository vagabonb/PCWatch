using RenderWatch.App.Services;

namespace RenderWatch.Tests;

public class BatteryRuntimeTests
{
    private static readonly BatteryReading Idle = new(60, BatteryMode.OnBattery, 10, null, 40);

    [Fact]
    public void UsesMeasuredEnergyImmediatelyAndIgnoresOnePowerSpike()
    {
        var estimator = new BatteryRuntimeEstimator();

        Assert.Equal(TimeSpan.FromHours(4), estimator.Update(Idle, 0)?.Remaining);

        var spike = estimator.Update(Idle with { Watts = 60 }, 2_000);
        Assert.Equal(60, spike?.Watts);
        Assert.Equal(TimeSpan.FromHours(4), spike?.Remaining);
        Assert.Equal(TimeSpan.FromHours(4), estimator.Update(Idle, 4_000)?.Remaining);
    }

    [Theory]
    [InlineData(10, 40)]
    [InlineData(40, 10)]
    public void TracksSustainedChangesWithinTwentyFiveSeconds(double before, double after)
    {
        var estimator = new BatteryRuntimeEstimator();
        estimator.Update(Idle with { Watts = before }, 0);

        BatteryReading? reading = null;
        for (int seconds = 2; seconds <= 24; seconds += 2)
        {
            double energyWh = 40 - after * seconds / 3_600;
            reading = estimator.Update(Idle with { Watts = after, EnergyWh = energyWh }, seconds * 1_000L);
        }

        double targetHours = reading!.EnergyWh!.Value / after;
        Assert.InRange(reading.Remaining!.Value.TotalHours, targetHours * 0.9, targetHours * 1.1);
    }

    [Fact]
    public void FallsBackImmediatelyAndIgnoresOneWindowsEstimateSpike()
    {
        var estimator = new BatteryRuntimeEstimator();
        var fallback = Idle with { Watts = null, Remaining = TimeSpan.FromHours(3) };
        estimator.Update(Idle with { Remaining = TimeSpan.FromHours(4) }, 0);

        Assert.Equal(TimeSpan.FromHours(3), estimator.Update(fallback, 2_000)?.Remaining);
        Assert.Equal(TimeSpan.FromHours(3),
            estimator.Update(fallback with { Remaining = TimeSpan.FromHours(1) }, 4_000)?.Remaining);
        Assert.Null(estimator.Update(fallback with { Remaining = null }, 6_000)?.Remaining);
    }

    [Fact]
    public void StartsFreshAfterAcPowerOrLongSamplingGap()
    {
        var estimator = new BatteryRuntimeEstimator();
        estimator.Update(Idle, 0);
        Assert.Null(estimator.Update(Idle with { Mode = BatteryMode.Charging }, 2_000)?.Remaining);

        Assert.Equal(TimeSpan.FromHours(1), estimator.Update(Idle with { Watts = 40 }, 4_000)?.Remaining);
        Assert.Equal(TimeSpan.FromHours(4), estimator.Update(Idle, 24_000)?.Remaining);
    }

    [Fact]
    public void OfflineAcStatusTakesPriorityOverStaleChargingFlag()
    {
        var power = new BatteryMonitor.PowerStatus
        {
            ACLineStatus = 0, BatteryFlag = 8, BatteryLifePercent = 60, BatteryLifeTime = 10_800
        };
        var battery = new BatteryMonitor.NativeBatteryState
        {
            BatteryPresent = 1, AcOnLine = 1, Charging = 1, Rate = 12_000, RemainingCapacity = 40_000
        };

        var reading = BatteryMonitor.Interpret(power, battery);
        Assert.NotNull(reading);
        Assert.Equal(BatteryMode.OnBattery, reading.Mode);
        Assert.Null(reading.Watts);
        Assert.Equal(TimeSpan.FromHours(3), reading.Remaining);
    }
}
