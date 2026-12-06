using RenderWatch.App.ViewModels;

namespace RenderWatch.Tests;

public sealed class ContinuousChartHistoryTests
{
    [Fact]
    public void FindsTheLastMeasuredValueBeforeTheVisibleRange()
    {
        var history = new ContinuousChartHistory { double.NaN, 0, double.NaN, 22 };

        Assert.True(double.IsNaN(history.LastSampleBefore(0)));
        Assert.True(double.IsNaN(history.LastSampleBefore(1)));
        Assert.Equal(0, history.LastSampleBefore(3));
    }

    [Fact]
    public void HoldsTheLastTrimmedMeasurementUntilTheHistoryIsCleared()
    {
        var history = new ContinuousChartHistory { 22, double.NaN, double.NaN };
        history.RemoveAt(0);
        history.RemoveAt(0);
        Assert.Equal(22, history.LastSampleBefore(0));
        Assert.True(double.IsNaN(history[0]));

        history.Clear();
        history.Add(double.NaN);
        Assert.True(double.IsNaN(history.LastSampleBefore(0)));
    }
}
