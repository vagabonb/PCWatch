using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Threading;
using RenderWatch.Core.Models;
using RenderWatch.Core.Settings;

namespace RenderWatch.App.ViewModels;

public class DisplayConstructorViewModel : ViewModelBase
{
    private static readonly IReadOnlyList<NotchMetricChoice> Metrics =
    [
        new(NotchRingMetric.CpuLoad, "Загрузка CPU"),
        new(NotchRingMetric.CpuTemperature, "Температура CPU"),
        new(NotchRingMetric.GpuLoad, "Загрузка GPU"),
        new(NotchRingMetric.GpuTemperature, "Температура GPU"),
        new(NotchRingMetric.Ram, "Оперативная память"),
        new(NotchRingMetric.Vram, "Видеопамять"),
        new(NotchRingMetric.Battery, "Заряд батареи"),
        new(NotchRingMetric.DiskRead, "Чтение дисков"),
        new(NotchRingMetric.DiskWrite, "Запись на диски"),
        new(NotchRingMetric.NetworkReceive, "Приём по сети"),
        new(NotchRingMetric.NetworkSend, "Отправка по сети")
    ];
    private static readonly IReadOnlyList<NotchMetricChoice> OptionalMetrics =
        [new(NotchRingMetric.None, "Без второго показателя"), .. Metrics];

    private AppSettings? _settings;
    private ISettingsManager? _settingsManager;
    private readonly DispatcherTimer _saveTimer;
    private int _selectedPage;

    public TaskbarAppearanceViewModel Taskbar { get; }
    public IReadOnlyList<NotchMetricChoice> NotchMetrics => Metrics;
    public IReadOnlyList<NotchMetricChoice> OptionalNotchMetrics => OptionalMetrics;
    internal static string GetNotchMetricTitle(NotchRingMetric metric) => Metrics.First(choice => choice.Metric == metric).Title;
    public int SelectedPage { get => _selectedPage; set => SetField(ref _selectedPage, value); }
    public NotchLayout NotchShape
    {
        get => _settings?.NotchLayout is { } layout && Enum.IsDefined(layout) ? layout : NotchLayout.Ring;
        set
        {
            if (_settings == null || !Enum.IsDefined(value) || _settings.NotchLayout == value) return;
            _settings.NotchLayout = value;
            OnPropertyChanged();
            QueueSave();
        }
    }
    public NotchRingMetric RingMetric
    {
        get => GetNotchMetric(_settings?.NotchRingMetric, NotchRingMetric.Ram);
        set => SetNotchMetric(value, RingMetric, static (settings, metric) => settings.NotchRingMetric = metric);
    }

    public NotchRingMetric BarMetric
    {
        get => GetNotchMetric(_settings?.NotchBarMetric, NotchRingMetric.Ram);
        set => SetNotchMetric(value, BarMetric, static (settings, metric) => settings.NotchBarMetric = metric);
    }

    public NotchRingMetric IslandFirstMetric
    {
        get => GetNotchMetric(_settings?.NotchIslandFirstMetric, NotchRingMetric.CpuTemperature);
        set => SetNotchMetric(value, IslandFirstMetric, static (settings, metric) => settings.NotchIslandFirstMetric = metric);
    }

    public NotchRingMetric IslandSecondMetric
    {
        get => GetNotchMetric(_settings?.NotchIslandSecondMetric, NotchRingMetric.Ram, allowNone: true);
        set => SetNotchMetric(value, IslandSecondMetric, static (settings, metric) => settings.NotchIslandSecondMetric = metric, allowNone: true);
    }

    private static NotchRingMetric GetNotchMetric(NotchRingMetric? value, NotchRingMetric fallback, bool allowNone = false) =>
        value is { } metric && Enum.IsDefined(metric) && (allowNone || metric != NotchRingMetric.None) ? metric : fallback;

    private void SetNotchMetric(NotchRingMetric value, NotchRingMetric current, Action<AppSettings, NotchRingMetric> set,
        bool allowNone = false, [CallerMemberName] string? propertyName = null)
    {
        if (_settings == null || value == current || !Enum.IsDefined(value) || (!allowNone && value == NotchRingMetric.None)) return;
        set(_settings, value);
        OnPropertyChanged(propertyName);
        _ = _settingsManager!.SaveSettingsAsync(_settings);
    }

    public sealed record NotchMetricChoice(NotchRingMetric Metric, string Title);
    public sealed record StripMetrics(bool Cpu, bool CpuTemp, bool Gpu, bool GpuTemp, bool Ram, bool Vram,
        bool Disk, bool Network, bool Uptime, bool Power, bool BatteryRuntime);

    public StripMetrics TaskbarMetrics => new(ShowTaskbarCpu, ShowTaskbarCpuTemp, ShowTaskbarGpu, ShowTaskbarGpuTemp,
        ShowTaskbarRam, ShowTaskbarVram, ShowTaskbarDisk, ShowTaskbarNetwork, ShowTaskbarUptime, ShowTaskbarPower, ShowTaskbarBatteryRuntime);

    public StripMetrics MicroMetrics => new(ShowMicroCpu, ShowMicroCpuTemp, ShowMicroGpu, ShowMicroGpuTemp,
        ShowMicroRam, ShowMicroVram, ShowMicroDisk, ShowMicroNetwork, ShowMicroUptime, ShowMicroPower, ShowMicroBatteryRuntime);

    public bool MicroTransparent
    {
        get => _settings?.MicroTransparent ?? false;
        set => SetOption(value, MicroTransparent, static (settings, enabled) => settings.MicroTransparent = enabled);
    }

    private void SetStripOption(bool value, bool current, Action<AppSettings, bool> set, string metricsProperty,
        [CallerMemberName] string? propertyName = null)
    {
        if (SetOption(value, current, set, propertyName))
            OnPropertyChanged(metricsProperty);
    }



    public bool TaskbarAlwaysOnTop
    {
        get => _settings?.TaskbarAlwaysOnTop ?? false;
        set => SetOption(value, TaskbarAlwaysOnTop, static (settings, enabled) => settings.TaskbarAlwaysOnTop = enabled);
    }

    public bool MicroAlwaysOnTop
    {
        get => _settings?.MicroAlwaysOnTop ?? false;
        set => SetOption(value, MicroAlwaysOnTop, static (settings, enabled) => settings.MicroAlwaysOnTop = enabled);
    }

    public bool CompactAlwaysOnTop
    {
        get => _settings?.CompactAlwaysOnTop ?? false;
        set => SetOption(value, CompactAlwaysOnTop, static (settings, enabled) => settings.CompactAlwaysOnTop = enabled);
    }

    public bool NotchAlwaysOnTop
    {
        get => _settings?.NotchAlwaysOnTop ?? false;
        set => SetOption(value, NotchAlwaysOnTop, static (settings, enabled) => settings.NotchAlwaysOnTop = enabled);
    }

    private bool SetOption(bool value, bool current, Action<AppSettings, bool> set, [CallerMemberName] string? propertyName = null)
    {
        if (_settings == null || current == value) return false;
        set(_settings, value);
        OnPropertyChanged(propertyName);
        _ = _settingsManager!.SaveSettingsAsync(_settings);
        return true;
    }

    public void Initialize(AppSettings settings, ISettingsManager settingsManager)
    {
        _settings = settings;
        _settingsManager = settingsManager;
        _metricOrder = NormalizeOrder(settings.DisplayMetricOrder);
        Taskbar.Initialize(settings.TaskbarAppearance ??= new(), _metricOrder);
        OnPropertyChanged(string.Empty);
    }

    private string _metricOrder = "CPU,GPU,RAM,VRAM,DISK,NET,UPTIME,BAT,PWR";
    public string MetricOrder
    {
        get => _metricOrder;
        private set
        {
            if (SetField(ref _metricOrder, value))
            {
                if (_settings != null && _settingsManager != null)
                {
                    _settings.DisplayMetricOrder = value;
                    _ = _settingsManager.SaveSettingsAsync(_settings);
                }
            }
        }
    }

    public ICommand MoveMetricLeftCommand { get; }
    public ICommand MoveMetricRightCommand { get; }

    public DisplayConstructorViewModel()
    {
        MoveMetricLeftCommand = new RelayCommand(p => MoveMetric(p as string, -1));
        MoveMetricRightCommand = new RelayCommand(p => MoveMetric(p as string, 1));
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            if (_settings != null && _settingsManager != null)
                _ = _settingsManager.SaveSettingsAsync(_settings);
        };
        Taskbar = new TaskbarAppearanceViewModel(QueueSave);
    }

    private void QueueSave()
    {
        if (_settings == null) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void MoveMetric(string? name, int direction)
    {
        if (name == null) return;
        var items = _metricOrder.Split(',').ToList();
        int from = items.IndexOf(name);
        int to = from + direction;
        if (from < 0 || to < 0 || to >= items.Count) return;
        (items[from], items[to]) = (items[to], items[from]);
        MetricOrder = string.Join(",", items);
    }

    private static string NormalizeOrder(string? saved)
    {
        string[] valid = ["CPU", "GPU", "RAM", "VRAM", "DISK", "NET", "UPTIME", "BAT", "PWR"];
        var items = (saved ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(item => item.Trim().ToUpperInvariant())
            .Where(item => valid.Contains(item))
            .Distinct().ToList();
        foreach (string item in valid)
            if (!items.Contains(item)) items.Add(item);
        return string.Join(",", items);
    }

    public bool ShowTaskbarDisk
    {
        get => _settings?.ShowTaskbarDisk ?? false;
        set => SetStripOption(value, ShowTaskbarDisk, static (settings, enabled) => settings.ShowTaskbarDisk = enabled, nameof(TaskbarMetrics));
    }

    public bool ShowTaskbarNetwork
    {
        get => _settings?.ShowTaskbarNetwork ?? false;
        set => SetStripOption(value, ShowTaskbarNetwork, static (settings, enabled) => settings.ShowTaskbarNetwork = enabled, nameof(TaskbarMetrics));
    }

    public bool ShowTaskbarUptime
    {
        get => _settings?.ShowTaskbarUptime ?? false;
        set => SetStripOption(value, ShowTaskbarUptime, static (settings, enabled) => settings.ShowTaskbarUptime = enabled, nameof(TaskbarMetrics));
    }

    public bool ShowTaskbarPower
    {
        get => _settings?.ShowTaskbarPower ?? false;
        set => SetStripOption(value, ShowTaskbarPower, static (settings, enabled) => settings.ShowTaskbarPower = enabled, nameof(TaskbarMetrics));
    }

    public bool ShowTaskbarBatteryRuntime
    {
        get => _settings?.ShowTaskbarBatteryRuntime ?? false;
        set => SetStripOption(value, ShowTaskbarBatteryRuntime, static (settings, enabled) => settings.ShowTaskbarBatteryRuntime = enabled, nameof(TaskbarMetrics));
    }

    public bool ShowMicroDisk
    {
        get => _settings?.ShowMicroDisk ?? false;
        set => SetStripOption(value, ShowMicroDisk, static (settings, enabled) => settings.ShowMicroDisk = enabled, nameof(MicroMetrics));
    }

    public bool ShowMicroNetwork
    {
        get => _settings?.ShowMicroNetwork ?? false;
        set => SetStripOption(value, ShowMicroNetwork, static (settings, enabled) => settings.ShowMicroNetwork = enabled, nameof(MicroMetrics));
    }

    public bool ShowMicroUptime
    {
        get => _settings?.ShowMicroUptime ?? false;
        set => SetStripOption(value, ShowMicroUptime, static (settings, enabled) => settings.ShowMicroUptime = enabled, nameof(MicroMetrics));
    }

    public bool ShowMicroPower
    {
        get => _settings?.ShowMicroPower ?? false;
        set => SetStripOption(value, ShowMicroPower, static (settings, enabled) => settings.ShowMicroPower = enabled, nameof(MicroMetrics));
    }

    public bool ShowMicroBatteryRuntime
    {
        get => _settings?.ShowMicroBatteryRuntime ?? false;
        set => SetStripOption(value, ShowMicroBatteryRuntime, static (settings, enabled) => settings.ShowMicroBatteryRuntime = enabled, nameof(MicroMetrics));
    }


    public bool ShowTaskbarCpu
    {
        get => _settings?.ShowTaskbarCpu ?? true;
        set => SetStripOption(value, ShowTaskbarCpu, static (settings, enabled) => settings.ShowTaskbarCpu = enabled, nameof(TaskbarMetrics));
    }

    public bool ShowTaskbarGpu
    {
        get => _settings?.ShowTaskbarGpu ?? true;
        set => SetStripOption(value, ShowTaskbarGpu, static (settings, enabled) => settings.ShowTaskbarGpu = enabled, nameof(TaskbarMetrics));
    }

    public bool ShowTaskbarRam
    {
        get => _settings?.ShowTaskbarRam ?? true;
        set => SetStripOption(value, ShowTaskbarRam, static (settings, enabled) => settings.ShowTaskbarRam = enabled, nameof(TaskbarMetrics));
    }

    public bool ShowTaskbarVram
    {
        get => _settings?.ShowTaskbarVram ?? false;
        set => SetStripOption(value, ShowTaskbarVram, static (settings, enabled) => settings.ShowTaskbarVram = enabled, nameof(TaskbarMetrics));
    }

    public bool ShowTaskbarCpuTemp
    {
        get => _settings?.ShowTaskbarCpuTemp ?? true;
        set => SetStripOption(value, ShowTaskbarCpuTemp, static (settings, enabled) => settings.ShowTaskbarCpuTemp = enabled, nameof(TaskbarMetrics));
    }

    public bool ShowTaskbarGpuTemp
    {
        get => _settings?.ShowTaskbarGpuTemp ?? true;
        set => SetStripOption(value, ShowTaskbarGpuTemp, static (settings, enabled) => settings.ShowTaskbarGpuTemp = enabled, nameof(TaskbarMetrics));
    }

    public bool ShowMicroCpu
    {
        get => _settings?.ShowMicroCpu ?? true;
        set => SetStripOption(value, ShowMicroCpu, static (settings, enabled) => settings.ShowMicroCpu = enabled, nameof(MicroMetrics));
    }

    public bool ShowMicroGpu
    {
        get => _settings?.ShowMicroGpu ?? true;
        set => SetStripOption(value, ShowMicroGpu, static (settings, enabled) => settings.ShowMicroGpu = enabled, nameof(MicroMetrics));
    }

    public bool ShowMicroRam
    {
        get => _settings?.ShowMicroRam ?? true;
        set => SetStripOption(value, ShowMicroRam, static (settings, enabled) => settings.ShowMicroRam = enabled, nameof(MicroMetrics));
    }

    public bool ShowMicroVram
    {
        get => _settings?.ShowMicroVram ?? false;
        set => SetStripOption(value, ShowMicroVram, static (settings, enabled) => settings.ShowMicroVram = enabled, nameof(MicroMetrics));
    }

    public bool ShowMicroCpuTemp
    {
        get => _settings?.ShowMicroCpuTemp ?? true;
        set => SetStripOption(value, ShowMicroCpuTemp, static (settings, enabled) => settings.ShowMicroCpuTemp = enabled, nameof(MicroMetrics));
    }

    public bool ShowMicroGpuTemp
    {
        get => _settings?.ShowMicroGpuTemp ?? true;
        set => SetStripOption(value, ShowMicroGpuTemp, static (settings, enabled) => settings.ShowMicroGpuTemp = enabled, nameof(MicroMetrics));
    }

}
