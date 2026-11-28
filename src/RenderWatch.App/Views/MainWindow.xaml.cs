using System;
using System.IO;
using System.ComponentModel;
using RenderWatch.Core.Models;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using RenderWatch.App.Services;
using RenderWatch.App.Tray;
using RenderWatch.App.ViewModels;

namespace RenderWatch.App.Views;

public partial class MainWindow : Window
{
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "SetClassLongPtr")]
    private static extern IntPtr SetClassLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetClassLong")]
    private static extern int SetClassLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    private static IntPtr SetClassLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
    {
        return IntPtr.Size == 8
            ? SetClassLongPtr64(hWnd, nIndex, dwNewLong)
            : new IntPtr(SetClassLong32(hWnd, nIndex, dwNewLong.ToInt32()));
    }

    private const int GCLP_HICON = -14;
    private const int GCLP_HICONSM = -34;

    private const uint WM_SETICON = 0x0080;
    private static readonly IntPtr ICON_SMALL = IntPtr.Zero;
    private static readonly IntPtr ICON_BIG = new IntPtr(1);

    private readonly MainViewModel _viewModel;
    private TrayIconManager? _trayManager;
    private System.Drawing.Icon? _hIconBig;
    private System.Drawing.Icon? _hIconSmall;

    private bool _closingAfterSave;
    private bool _savingBeforeClose;
    private readonly DispatcherTimer _floatingPinTimer;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
        Loaded += (_, _) => RestoreWindowLayout();
        _floatingPinTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(400)
        };
        _floatingPinTimer.Tick += (_, _) => RaisePinnedWindow();
        IsVisibleChanged += (_, _) => UpdateFloatingPin();
        _viewModel.Constructor.PropertyChanged += (_, e) =>
        {
            if (string.IsNullOrEmpty(e.PropertyName) ||
                e.PropertyName is nameof(DisplayConstructorViewModel.CompactAlwaysOnTop) or nameof(DisplayConstructorViewModel.MicroAlwaysOnTop))
                UpdateFloatingPin();
        };

        _viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.AreSettingsLoaded))
            {
                RestoreWindowLayout();
            }
            else if (e.PropertyName == nameof(MainViewModel.IsCompactMode))
            {
                ApplyCompactMode(_viewModel.IsCompactMode);
            }
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                var uri = new Uri("pack://application:,,,/PCWatch;component/Assets/app.ico", UriKind.Absolute);
                var streamInfo = Application.GetResourceStream(uri) ?? Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute));
                if (streamInfo != null)
                {
                    using var stream = streamInfo.Stream;
                    using var ms = new MemoryStream();
                    stream.CopyTo(ms);

                    // 48x48 icon for Windows Taskbar on high-DPI laptop displays (125% - 150% scaling)
                    ms.Position = 0;
                    _hIconBig = new System.Drawing.Icon(ms, 48, 48);
                    SendMessage(hwnd, WM_SETICON, ICON_BIG, _hIconBig.Handle);
                    try { SetClassLongPtr(hwnd, GCLP_HICON, _hIconBig.Handle); } catch { }

                    ms.Position = 0;
                    _hIconSmall = new System.Drawing.Icon(ms, 16, 16);
                    SendMessage(hwnd, WM_SETICON, ICON_SMALL, _hIconSmall.Handle);
                    try { SetClassLongPtr(hwnd, GCLP_HICONSM, _hIconSmall.Handle); } catch { }
                }
                else
                {
                    var exePath = Environment.ProcessPath ?? System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
                    if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                    {
                        _hIconBig = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                        if (_hIconBig != null)
                        {
                            SendMessage(hwnd, WM_SETICON, ICON_BIG, _hIconBig.Handle);
                            SendMessage(hwnd, WM_SETICON, ICON_SMALL, _hIconBig.Handle);
                            try { SetClassLongPtr(hwnd, GCLP_HICON, _hIconBig.Handle); } catch { }
                            try { SetClassLongPtr(hwnd, GCLP_HICONSM, _hIconBig.Handle); } catch { }
                        }
                    }
                }

                try
                {
                    this.Icon = System.Windows.Media.Imaging.BitmapFrame.Create(uri);
                }
                catch { }
            }
        }
        catch { }
    }

    public void AttachTrayManager(TrayIconManager trayManager)
    {
        _trayManager = trayManager;
    }

    private void OnMinimizeClicked(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void OnMaximizeClicked(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void OnCloseClicked(object sender, RoutedEventArgs e) => CloseOrHide();

    private void CloseOrHide()
    {
        if (_viewModel.Settings.CloseToTray)
        {
            HideToTray();
        }
        else
        {
            Close();
        }
    }

    private void OnCompactModeClicked(object sender, RoutedEventArgs e)
    {
        _viewModel.IsCompactMode = !_viewModel.IsCompactMode;
    }

    private WindowPlacement CapturePlacement()
    {
        var bounds = WindowState == WindowState.Normal
            ? new Rect(Left, Top, Width, Height)
            : RestoreBounds;
        return new WindowPlacement
        {
            Left = double.IsFinite(bounds.Left) ? bounds.Left : 100,
            Top = double.IsFinite(bounds.Top) ? bounds.Top : 100,
            Width = double.IsFinite(bounds.Width) && bounds.Width > 0 ? bounds.Width : Width,
            Height = double.IsFinite(bounds.Height) && bounds.Height > 0 ? bounds.Height : Height
        };
    }

    private void StoreMainWindowLayout()
    {
        var layout = _viewModel.GetWindowLayout();
        layout.Main = CapturePlacement();
        layout.IsMainMaximized = WindowState == WindowState.Maximized;
    }

    private void RestoreWindowLayout()
    {
        var layout = _viewModel.GetWindowLayout();
        var placement = layout.Main;

        if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
        Width = placement != null && double.IsFinite(placement.Width)
            ? Math.Max(MinWidth, placement.Width) : (_viewModel.UsesBlackLayout ? 1180 : 1220);
        Height = placement != null && double.IsFinite(placement.Height)
            ? Math.Max(MinHeight, placement.Height) : (_viewModel.UsesBlackLayout ? 780 : 800);
        if (placement != null && double.IsFinite(placement.Left) && double.IsFinite(placement.Top))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = Math.Clamp(placement.Left, SystemParameters.VirtualScreenLeft - Width + 80,
                SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 80);
            Top = Math.Clamp(placement.Top, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 38);
        }

        if (layout.IsMainMaximized) WindowState = WindowState.Maximized;
    }

    private void ApplyCompactMode(bool compact)
    {
        if (compact)
        {
            StoreMainWindowLayout();
            ShowCompactWindow();
        }
        else if (_compactWindow is { IsVisible: true })
        {
            HideCompactWindow();
            Show();
            Activate();
        }
        UpdateFloatingPin();
        _ = _viewModel.SaveWindowLayoutAsync();
    }

    private void ShowCompactWindow()
    {
        if (_compactWindow is { IsVisible: true })
        {
            if (_compactWindow.WindowState == WindowState.Minimized) _compactWindow.WindowState = WindowState.Normal;
            _compactWindow.Activate();
            return;
        }

        var layout = _viewModel.GetWindowLayout();
        if (_compactWindow == null)
        {
            _compactWindow = new CompactWindow(_viewModel, CloseOrHide);
            _compactWindow.StateChanged += (_, _) => UpdateFloatingPin();
        }
        Hide();
        _compactWindow.ShowAt(layout.Main ?? CapturePlacement(), layout.Compact);
        UpdateFloatingPin();
    }

    private void HideCompactWindow()
    {
        if (_compactWindow is not { IsVisible: true }) return;
        _viewModel.GetWindowLayout().Compact = _compactWindow.CapturePlacement();
        _compactWindow.Hide();
    }

    private void EndCompactMode()
    {
        HideCompactWindow();
        _viewModel.IsCompactMode = false;
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || _closingAfterSave) return;
        e.Cancel = true;
        if (_savingBeforeClose) return;
        _savingBeforeClose = true;

        if (_compactWindow is { IsVisible: true }) _viewModel.GetWindowLayout().Compact = _compactWindow.CapturePlacement();
        else StoreMainWindowLayout();
        try
        {
            await _viewModel.SaveWindowLayoutAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
        _floatingPinTimer.Stop();
        _closingAfterSave = true;
        _ = Dispatcher.BeginInvoke(new Action(Close));
    }

    private CompactWindow? _compactWindow;
    private MicroWindow? _microWindow;
    private TaskbarStripWindow? _taskbarStripWindow;
    private NotchWindow? _notchWindow;

    private void OnMinimizeToTrayClicked(object sender, RoutedEventArgs e)
    {
        HideToTray();
    }

    private void OnMicroModeClicked(object sender, RoutedEventArgs e)
    {
        MinimizeToMicroWindow();
    }

    private void OnMinimizeToPanelClicked(object sender, RoutedEventArgs e)
    {
        MinimizeToTaskbarStrip();
    }

    private void OnNotchModeClicked(object sender, RoutedEventArgs e) => MinimizeToNotch();

    public void MinimizeToNotch()
    {
        EndCompactMode();
        _microWindow?.Hide();
        _taskbarStripWindow?.Stop();
        _viewModel.IsMinimized = true;
        Hide();
        _notchWindow ??= new NotchWindow(_viewModel, RestoreFromTray, HideToTray);
        _notchWindow.ShowOnMonitorOf(this);
    }

    public void MinimizeToMicroWindow()
    {
        EndCompactMode();
        _notchWindow?.Stop();
        _taskbarStripWindow?.Stop();
        Hide();
        if (_microWindow == null)
        {
            _microWindow = new MicroWindow(
                _viewModel,
                restoreAction: () => RestoreFromMicroWindow(),
                hideToTrayAction: () => HideToTray(),
                exitAction: () =>
                {
                    _viewModel.Settings.CloseToTray = false;
                    Close();
                }
            );
        }

        _microWindow.PositionNearTray();
        _microWindow.Show();
        UpdateFloatingPin();
        RenderWatch.App.Utils.MemoryOptimizer.Trim();
    }

    public void RestoreFromMicroWindow()
    {
        _microWindow?.Hide();
        UpdateFloatingPin();
        _viewModel.IsMinimized = false;
        Show();
        WindowState = WindowState.Normal;
        Activate();
        BringIntoView();
        RenderWatch.App.Utils.MemoryOptimizer.Trim();
    }

    public void MinimizeToTaskbarStrip()
    {
        EndCompactMode();
        _notchWindow?.Stop();
        _microWindow?.Hide();
        Hide();
        if (_taskbarStripWindow == null)
        {
            _taskbarStripWindow = new TaskbarStripWindow(
                _viewModel,
                restoreAction: () => RestoreFromTaskbarStrip(),
                hideToTrayAction: () => HideToTray(),
                exitAction: () =>
                {
                    _viewModel.Settings.CloseToTray = false;
                    Close();
                }
            );
        }

        _taskbarStripWindow.Start();
        RenderWatch.App.Utils.MemoryOptimizer.Trim();
    }

    public void RestoreFromTaskbarStrip()
    {
        _taskbarStripWindow?.Stop();
        _viewModel.IsMinimized = false;
        Show();
        WindowState = WindowState.Normal;
        Activate();
        BringIntoView();
    }

    private Window? FloatingPinTarget =>
        _viewModel.Constructor.CompactAlwaysOnTop && _compactWindow is { IsVisible: true, WindowState: not WindowState.Minimized }
            ? _compactWindow
            : _viewModel.Constructor.MicroAlwaysOnTop && _microWindow is { IsVisible: true } ? _microWindow : null;

    private void UpdateFloatingPin()
    {
        if (FloatingPinTarget is null) _floatingPinTimer.Stop();
        else if (!_floatingPinTimer.IsEnabled) _floatingPinTimer.Start();
    }

    private void RaisePinnedWindow()
    {
        if (FloatingPinTarget is not { } target)
        {
            _floatingPinTimer.Stop();
            return;
        }

        nint handle = new WindowInteropHelper(target).Handle;
        if (handle != 0 && DesktopWindows.ReadDisplay(handle) is { } display && DesktopWindows.IsForegroundFullscreen(display))
            DesktopWindows.RaiseTopmost(handle);
    }

    public void HideToTray()
    {
        HideCompactWindow();
        UpdateFloatingPin();
        _notchWindow?.Stop();
        _microWindow?.Hide();
        _taskbarStripWindow?.Stop();
        _viewModel.IsMinimized = true;
        Hide();
        RenderWatch.App.Utils.MemoryOptimizer.Trim();
        _trayManager?.ShowNotification("PC Watch", "Приложение свёрнуто в системный трей и продолжает работу в фоне.");
    }

    public void RestoreFromTray()
    {
        _notchWindow?.Stop();
        _microWindow?.Hide();
        _taskbarStripWindow?.Stop();
        _viewModel.IsMinimized = false;
        if (_viewModel.IsCompactMode)
        {
            ShowCompactWindow();
            return;
        }
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    protected override void OnClosed(EventArgs e)
    {
        try
        {
            _compactWindow?.CloseForShutdown();
            _notchWindow?.Close();
            _microWindow?.Close();
            _taskbarStripWindow?.Close();
        }
        catch { }
        try
        {
            _hIconBig?.Dispose();
            _hIconSmall?.Dispose();
        }
        catch { }
        try
        {
            _trayManager?.Dispose();
        }
        catch { }
        try
        {
            _viewModel.Dispose();
        }
        catch { }
        base.OnClosed(e);

        Application.Current?.Shutdown();
    }
}
