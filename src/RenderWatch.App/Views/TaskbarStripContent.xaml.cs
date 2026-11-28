using System.Windows;
using System.Windows.Controls;
using RenderWatch.App.ViewModels;

namespace RenderWatch.App.Views;

public partial class TaskbarStripContent : UserControl
{
    public static readonly DependencyProperty UseDarkInkProperty =
        DependencyProperty.Register(nameof(UseDarkInk), typeof(bool), typeof(TaskbarStripContent));

    public bool UseDarkInk
    {
        get => (bool)GetValue(UseDarkInkProperty);
        set => SetValue(UseDarkInkProperty, value);
    }

    public static readonly DependencyProperty UseMicroLayoutProperty =
        DependencyProperty.Register(nameof(UseMicroLayout), typeof(bool), typeof(TaskbarStripContent));

    public bool UseMicroLayout
    {
        get => (bool)GetValue(UseMicroLayoutProperty);
        set => SetValue(UseMicroLayoutProperty, value);
    }

    public static readonly DependencyProperty MetricsProperty =
        DependencyProperty.Register(nameof(Metrics), typeof(DisplayConstructorViewModel.StripMetrics), typeof(TaskbarStripContent));

    public DisplayConstructorViewModel.StripMetrics? Metrics
    {
        get => (DisplayConstructorViewModel.StripMetrics?)GetValue(MetricsProperty);
        set => SetValue(MetricsProperty, value);
    }

    public TaskbarStripContent()
    {
        InitializeComponent();
    }
}
