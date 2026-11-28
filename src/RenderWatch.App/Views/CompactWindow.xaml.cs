using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using RenderWatch.App.ViewModels;
using RenderWatch.Core.Models;

namespace RenderWatch.App.Views;

public partial class CompactWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly Action _requestClose;
    private Point _dragStart;
    private bool _shuttingDown;

    public CompactWindow(MainViewModel viewModel, Action requestClose)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _requestClose = requestClose;
        DataContext = viewModel;
    }

    internal void ShowAt(WindowPlacement anchor, WindowPlacement? saved)
    {
        Width = Math.Min(CompactChartStrip.CardWidth, SystemParameters.WorkArea.Width);
        MaxHeight = SystemParameters.WorkArea.Height;
        Measure(new Size(Width, MaxHeight));

        var left = saved is { Left: var x } && double.IsFinite(x) ? x : anchor.Left;
        var top = saved is { Top: var y } && double.IsFinite(y) ? y : anchor.Top;
        Left = Math.Clamp(left, SystemParameters.VirtualScreenLeft - Width + 80,
            SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 80);
        Top = Math.Clamp(top, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenTop + Math.Max(0, SystemParameters.VirtualScreenHeight - DesiredSize.Height));
        WindowState = WindowState.Normal;
        Show();
    }

    internal WindowPlacement CapturePlacement()
    {
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        return new WindowPlacement { Left = bounds.Left, Top = bounds.Top, Width = bounds.Width, Height = bounds.Height };
    }

    private void OnToggleTopmostClicked(object sender, RoutedEventArgs e) =>
        _viewModel.Constructor.CompactAlwaysOnTop = !_viewModel.Constructor.CompactAlwaysOnTop;

    private void OnExpandClicked(object sender, RoutedEventArgs e) => _viewModel.IsCompactMode = false;

    private void OnCompactHeaderMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(this);
        OnCompactContentMouseDown(sender, e);
    }

    private void OnCompactHeaderMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        Point current = e.GetPosition(this);
        if (Math.Abs(current.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        try { DragMove(); } catch (InvalidOperationException) { }
    }

    private void OnCompactContentMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2) return;
        _viewModel.IsCompactMode = false;
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _viewModel.IsCompactMode = false;
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_shuttingDown || e.Cancel) return;
        e.Cancel = true;
        _ = Dispatcher.BeginInvoke(_requestClose);
    }

    internal void CloseForShutdown()
    {
        _shuttingDown = true;
        Close();
    }
}
