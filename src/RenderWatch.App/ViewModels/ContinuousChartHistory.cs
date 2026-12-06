using System.Collections.ObjectModel;

namespace RenderWatch.App.ViewModels;

internal sealed class ContinuousChartHistory : ObservableCollection<double>
{
    private double _lastTrimmedSample = double.NaN;

    internal double LastSampleBefore(int index)
    {
        for (int i = index - 1; i >= 0; i--)
        {
            double sample = this[i];
            if (double.IsFinite(sample)) return sample;
        }

        return _lastTrimmedSample;
    }

    protected override void RemoveItem(int index)
    {
        if (index == 0 && double.IsFinite(this[index]))
            _lastTrimmedSample = this[index];
        base.RemoveItem(index);
    }

    protected override void ClearItems()
    {
        _lastTrimmedSample = double.NaN;
        base.ClearItems();
    }
}
