using System.Windows;
using System.Windows.Controls;

namespace RenderWatch.App.Controls;

public sealed class MetricStripPanel : StackPanel
{
    private const int BlocksPerRow = 4;
    private const double MinimumRowHeight = 26;

    public static readonly DependencyProperty WrapBlocksProperty = DependencyProperty.Register(
        nameof(WrapBlocks), typeof(bool), typeof(MetricStripPanel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public bool WrapBlocks
    {
        get => (bool)GetValue(WrapBlocksProperty);
        set => SetValue(WrapBlocksProperty, value);
    }

    private IEnumerable<UIElement[]> VisibleRows() => InternalChildren.Cast<UIElement>()
        .Where(child => child.Visibility != Visibility.Collapsed)
        .Chunk(BlocksPerRow);

    private static double RowHeight(UIElement[] row) => Math.Max(MinimumRowHeight, row.Max(child => child.DesiredSize.Height));

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!WrapBlocks) return base.MeasureOverride(availableSize);

        double width = 0;
        double height = 0;
        foreach (var row in VisibleRows())
        {
            foreach (var child in row) child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            width = Math.Max(width, row.Sum(child => child.DesiredSize.Width));
            height += RowHeight(row);
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (!WrapBlocks) return base.ArrangeOverride(finalSize);

        double y = 0;
        foreach (var row in VisibleRows())
        {
            double height = RowHeight(row);
            double x = 0;
            foreach (var child in row)
            {
                double width = child.DesiredSize.Width;
                child.Arrange(new Rect(x, y, width, height));
                x += width;
            }
            y += height;
        }
        return finalSize;
    }
}
