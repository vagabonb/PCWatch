using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using RenderWatch.App.Services;
using RenderWatch.App.ViewModels;
using RenderWatch.Core.Models;

namespace RenderWatch.App.Views;

public partial class NotchWindow : Window
{
    internal const double ExpandedWidth = 468;
    private readonly DispatcherTimer _desktopTimer;
    private readonly NotchTelemetry _telemetry;
    private readonly MainViewModel _viewModel;
    private readonly Action _restore;
    private readonly Action _hideToTray;
    private readonly Func<DesktopWindows.Display, bool> _isFullscreen;
    private nint _anchor;
    private bool _expanded;
    private DesktopWindows.PixelPoint? _pressPosition;
    private NotchPlacement? _dragPlacement;

    private NotchPlacement? Placement => _dragPlacement ?? _viewModel.GetWindowLayout().Notch;

    public NotchWindow(MainViewModel viewModel, Action restore, Action hideToTray)
        : this(viewModel, restore, hideToTray, DesktopWindows.IsForegroundFullscreen)
    {
    }

    internal NotchWindow(MainViewModel viewModel, Action restore, Action hideToTray,
        Func<DesktopWindows.Display, bool> isFullscreen)
    {
        InitializeComponent();
        DataContext = viewModel;
        _viewModel = viewModel;
        _telemetry = viewModel.Notch;
        _restore = restore;
        _hideToTray = hideToTray;
        _isFullscreen = isFullscreen;
        int index = 0;
        foreach (var option in viewModel.Constructor.NotchMetrics)
        {
            var item = new MenuItem { Header = option.Title, Tag = option.Metric, IsCheckable = true };
            item.Click += OnRingMetricClicked;
            HeaderButton.ContextMenu.Items.Insert(index++, item);
        }
        _desktopTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(400)
        };
        _desktopTimer.Tick += (_, _) => UpdateDesktop();
        SizeChanged += (_, _) => Align();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Align));
        Deactivated += (_, _) => SetExpanded(false);
    }

    public void ShowOnMonitorOf(Window anchor)
    {
        _anchor = new WindowInteropHelper(anchor).EnsureHandle();
        new WindowInteropHelper(this).EnsureHandle();
        _desktopTimer.Start();
        UpdateDesktop();
    }

    public void Stop()
    {
        _desktopTimer.Stop();
        SetExpanded(false);
        CloseHeaderMenu();
        Hide();
    }

    private void UpdateDesktop()
    {
        _telemetry.ExpireAlerts();
        if (ReadDisplay() is not { } display) return;
        bool fullscreen = _isFullscreen(display);
        if (fullscreen && !_viewModel.Constructor.NotchAlwaysOnTop)
        {
            if (IsVisible)
            {
                SetExpanded(false);
                CloseHeaderMenu();
                Hide();
            }
            return;
        }

        if (!IsVisible)
        {
            Align();
            Show();
        }
        Align();
        if (fullscreen) DesktopWindows.RaiseTopmost(new WindowInteropHelper(this).Handle);
    }

    private DesktopWindows.Display? ReadDisplay() => Placement is { } position
        ? DesktopWindows.ReadDisplayAt(new(position.MonitorX, position.MonitorY)) ?? DesktopWindows.ReadDisplay(_anchor)
        : DesktopWindows.ReadDisplay(_anchor);

    private void Align()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == 0 || ReadDisplay() is not { } display) return;

        var placement = Placement;
        var edge = placement?.Edge ?? NotchEdge.Top;
        var dock = edge switch
        {
            NotchEdge.Left => Dock.Left,
            NotchEdge.Right => Dock.Right,
            _ => Dock.Top
        };
        if (DockPanel.GetDock(HeaderButton) != dock)
        {
            DockPanel.SetDock(HeaderButton, dock);
            NotchShapeHeader.IsVertical = dock != Dock.Top;
            HeaderButton.VerticalAlignment = dock == Dock.Top ? VerticalAlignment.Stretch : VerticalAlignment.Center;
            Details.Margin = dock switch
            {
                Dock.Left => new Thickness(7, 0, 0, 0),
                Dock.Right => new Thickness(0, 0, 7, 0),
                _ => new Thickness(0, 7, 0, 0)
            };
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        var layout = _viewModel.Constructor.NotchShape;
        var area = display.WorkArea;
        double headerWidth = NotchHeader.WidthFor(layout, NotchShapeHeader.IsVertical);
        double expandedWidth = dock == Dock.Top ? ExpandedWidth : ExpandedWidth + headerWidth + 7;
        double width = Math.Min(_expanded ? expandedWidth : headerWidth, Math.Max(1, area.Width / dpi.DpiScaleX - 12));
        double maxHeight = Math.Max(1, area.Height / dpi.DpiScaleY - 12);
        if (Width != width) Width = width;
        if (MaxHeight != maxHeight) MaxHeight = maxHeight;
        if (DesktopWindows.ReadWindowBounds(handle) is not { } bounds) return;

        int inset = (int)Math.Round(NotchHeader.TopInsetFor(layout) * (dock == Dock.Top ? dpi.DpiScaleY : dpi.DpiScaleX));
        double offset = placement is { Offset: var value } && double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0.5;
        int x = dock switch
        {
            Dock.Left => area.Left + inset,
            Dock.Right => area.Right - bounds.Width - inset,
            _ => area.Left + (int)Math.Round(area.Width * offset) - bounds.Width / 2
        };
        int y = dock == Dock.Top
            ? area.Top + inset
            : area.Top + (int)Math.Round(area.Height * offset) - bounds.Height / 2;
        DesktopWindows.MoveTo(handle, bounds,
            Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - bounds.Width)),
            Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - bounds.Height)));
    }

    private void OnHeaderPress(object sender, MouseButtonEventArgs e) => _pressPosition = DesktopWindows.ReadCursor();

    private void OnHeaderMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _pressPosition is not { } start ||
            DesktopWindows.ReadCursor() is not { } pointer)
            return;

        if (_dragPlacement is null)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            if (Math.Abs(pointer.X - start.X) < SystemParameters.MinimumHorizontalDragDistance * dpi.DpiScaleX &&
                Math.Abs(pointer.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance * dpi.DpiScaleY)
                return;
        }

        if (MoveDragTo(pointer)) e.Handled = true;
    }

    private bool MoveDragTo(DesktopWindows.PixelPoint pointer)
    {
        if (DesktopWindows.ReadDisplayAt(pointer) is not { } display) return false;

        var area = display.WorkArea;
        int top = Math.Abs(pointer.Y - area.Top);
        int left = Math.Abs(pointer.X - area.Left);
        int right = Math.Abs(pointer.X - area.Right);
        var edge = top <= Math.Min(left, right) ? NotchEdge.Top : left <= right ? NotchEdge.Left : NotchEdge.Right;
        double offset = edge == NotchEdge.Top
            ? (pointer.X - area.Left) / (double)Math.Max(1, area.Width)
            : (pointer.Y - area.Top) / (double)Math.Max(1, area.Height);
        var screen = display.Bounds;
        _dragPlacement = new(edge, Math.Clamp(offset, 0, 1), screen.Left + screen.Width / 2, screen.Top + screen.Height / 2);
        if (_expanded) SetExpanded(false);
        else Align();
        return true;
    }

    private void OnHeaderRelease(object sender, MouseButtonEventArgs e)
    {
        if (_dragPlacement is not null && DesktopWindows.ReadCursor() is { } pointer)
            MoveDragTo(pointer);
        if (!FinishDrag()) return;
        e.Handled = true;
        HeaderButton.ReleaseMouseCapture();
    }

    private void OnHeaderCaptureLost(object sender, MouseEventArgs e) => FinishDrag();

    private bool FinishDrag()
    {
        _pressPosition = null;
        if (_dragPlacement is not { } placement) return false;
        _dragPlacement = null;
        _viewModel.GetWindowLayout().Notch = placement;
        _ = _viewModel.SaveSettingsAsync();
        return true;
    }

    private void SetExpanded(bool expanded)
    {
        if (_expanded == expanded) return;
        _expanded = expanded;
        _viewModel.SetNotchExpanded(expanded);
        Details.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        if (!expanded) JournalToggle.IsChecked = false;
        Align();
    }

    private void OnOverviewCardsSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var cards = (UniformGrid)sender;
        cards.Columns = e.NewSize.Width < 376 ? 2 : 4;
    }

    private void OnTransferCardsSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var cards = (UniformGrid)sender;
        cards.Columns = e.NewSize.Width < 370 ? 1 : 2;
    }

    private void OnTogglePanel(object sender, RoutedEventArgs e) => SetExpanded(!_expanded);

    private void OnHeaderMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is not ContextMenu menu) return;
        bool ringMode = _viewModel.Constructor.NotchShape == NotchLayout.Ring;
        foreach (var entry in menu.Items)
        {
            if (entry is Separator separator) separator.Visibility = ringMode ? Visibility.Visible : Visibility.Collapsed;
            if (entry is not MenuItem { Tag: NotchRingMetric metric } item) continue;
            item.IsChecked = metric == _viewModel.PrimaryNotchReading.Metric;
            item.Visibility = ringMode && (metric != NotchRingMetric.Battery || _viewModel.Dashboard.Battery.IsPresent)
                ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void OnRingMetricClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: NotchRingMetric metric }) _viewModel.Constructor.RingMetric = metric;
    }

    private void CloseHeaderMenu()
    {
        if (HeaderButton.ContextMenu is { IsOpen: true } menu) menu.IsOpen = false;
    }

    private void OnOpenMain(object sender, RoutedEventArgs e) => _restore();
    private void OnHideToTray(object sender, RoutedEventArgs e) => _hideToTray();

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _expanded)
        {
            SetExpanded(false);
            HeaderButton.Focus();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _desktopTimer.Stop();
        base.OnClosed(e);
    }
}
