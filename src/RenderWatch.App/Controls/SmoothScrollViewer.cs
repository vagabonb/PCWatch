using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace RenderWatch.App.Controls;

public sealed class SmoothScrollViewer : ScrollViewer
{
    private const double WheelDeltaPerNotch = 120;
    private const double PixelsPerLine = 18;
    private readonly DispatcherTimer _wheelAnimation;
    private double _targetOffset;

    public SmoothScrollViewer()
    {
        _wheelAnimation = new DispatcherTimer(DispatcherPriority.Input, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _wheelAnimation.Tick += (_, _) => AnimateWheel();
        Unloaded += (_, _) => _wheelAnimation.Stop();
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (e.Handled || e.Delta == 0 || ScrollableHeight <= 0 ||
            (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0) return;

        int lines = SystemParameters.WheelScrollLines;
        if (lines == 0) return;
        double distance = lines < 0 ? ViewportHeight : lines * PixelsPerLine;
        double currentTarget = _wheelAnimation.IsEnabled ? _targetOffset : VerticalOffset;
        double nextTarget = Math.Clamp(currentTarget - e.Delta / WheelDeltaPerNotch * distance, 0, ScrollableHeight);
        if (Math.Abs(nextTarget - currentTarget) < 0.01) return;

        _targetOffset = nextTarget;
        _wheelAnimation.Start();
        e.Handled = true;
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        _wheelAnimation.Stop();
        base.OnPreviewMouseDown(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        _wheelAnimation.Stop();
        base.OnPreviewKeyDown(e);
    }

    protected override void OnManipulationStarting(ManipulationStartingEventArgs e)
    {
        _wheelAnimation.Stop();
        base.OnManipulationStarting(e);
    }

    private void AnimateWheel()
    {
        _targetOffset = Math.Clamp(_targetOffset, 0, ScrollableHeight);
        double remaining = _targetOffset - VerticalOffset;
        if (Math.Abs(remaining) < 0.8)
        {
            ScrollToVerticalOffset(_targetOffset);
            _wheelAnimation.Stop();
            return;
        }

        ScrollToVerticalOffset(VerticalOffset + remaining * 0.42);
    }
}
