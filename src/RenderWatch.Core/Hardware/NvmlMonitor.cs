using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using RenderWatch.Core.Models;

namespace RenderWatch.Core.Hardware;

public class NvmlMonitor : IHardwareMonitor
{
    public string ProviderName => "NVIDIA Management Library (NVML)";
    public bool IsAvailable { get; private set; }
    internal bool AdapterTemporarilyUnavailable { get; private set; }
    internal bool ShouldPoll => IsAvailable || !_libraryUnavailable && _clock() >= _nextOpen;
    private const int AdapterRetryMs = 3_000;

    internal enum NvmlReturn
    {
        Success = 0,
        Uninitialized = 1,
        InvalidArgument = 2,
        NotSupported = 3,
        NoPermission = 4,
        AlreadyInitialized = 5,
        NotFound = 6,
        InsufficientSize = 7,
        InsufficientPower = 8,
        DriverNotLoaded = 9,
        Timeout = 10,
        IrqIssue = 11,
        LibraryNotFound = 12,
        FunctionNotFound = 13,
        CorruptedInfo = 14,
        GpuIsLost = 15,
        ResetRequired = 16,
        OperatingSystem = 17,
        LibRmVersionMismatch = 18,
        InUse = 19,
        Memory = 20,
        NoData = 21,
        VgpuEccNotFinalized = 22,
        Unknown = 999
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlUtilization
    {
        public uint Gpu;
        public uint Memory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlMemory
    {
        public ulong Total;
        public ulong Free;
        public ulong Used;
    }

    private static class Imports
    {
        private const string NvmlDll = "nvml.dll";

        [DllImport(NvmlDll, EntryPoint = "nvmlInit_v2")]
        public static extern NvmlReturn Init();

        [DllImport(NvmlDll, EntryPoint = "nvmlShutdown")]
        public static extern NvmlReturn Shutdown();

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetCount_v2")]
        public static extern NvmlReturn DeviceGetCount(out uint deviceCount);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
        public static extern NvmlReturn DeviceGetHandleByIndex(uint index, out IntPtr device);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetName")]
        public static extern NvmlReturn DeviceGetName(IntPtr device, StringBuilder name, uint length);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetUtilizationRates")]
        public static extern NvmlReturn DeviceGetUtilizationRates(IntPtr device, out NvmlUtilization utilization);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetTemperature")]
        public static extern NvmlReturn DeviceGetTemperature(IntPtr device, uint sensorType, out uint temp);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetMemoryInfo")]
        public static extern NvmlReturn DeviceGetMemoryInfo(IntPtr device, out NvmlMemory memory);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetClockInfo")]
        public static extern NvmlReturn DeviceGetClockInfo(IntPtr device, uint type, out uint clockMhz);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetPowerUsage")]
        public static extern NvmlReturn DeviceGetPowerUsage(IntPtr device, out uint powerMilliWatts);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetPerformanceState")]
        public static extern NvmlReturn DeviceGetPerformanceState(IntPtr device, out uint pState);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetNumFans")]
        public static extern NvmlReturn DeviceGetNumFans(IntPtr device, out uint numFans);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetFanSpeed")]
        public static extern NvmlReturn DeviceGetFanSpeed(IntPtr device, out uint speed);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetFanSpeed_v2")]
        public static extern NvmlReturn DeviceGetFanSpeed_v2(IntPtr device, uint fan, out uint speed);

        [StructLayout(LayoutKind.Sequential)]
        public struct NvmlFanSpeedInfo
        {
            public uint Version;
            public uint Fan;
            public uint Speed;
        }

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetFanSpeedRPM")]
        public static extern NvmlReturn DeviceGetFanSpeedRPM(IntPtr device, ref NvmlFanSpeedInfo fanSpeed);
    }

    private bool _isInitialized;
    private bool _libraryUnavailable;
    private IntPtr _libraryHandle;
    private IntPtr _deviceHandle;
    private uint _deviceCount;
    private long _nextOpen;
    private string _deviceName = "NVIDIA GPU";
    private readonly Func<NvmlReturn> _openDevice;
    private readonly Func<HardwareMetrics, NvmlReturn> _readDevice;
    private readonly Action _closeDevice;
    private readonly Func<long> _clock;

    public NvmlMonitor()
    {
        _openDevice = OpenDevice;
        _readDevice = ReadDevice;
        _closeDevice = CloseDevice;
        _clock = () => Environment.TickCount64;
    }

    internal NvmlMonitor(Func<NvmlReturn> openDevice, Func<HardwareMetrics, NvmlReturn> readDevice,
        Action closeDevice, Func<long> clock)
    {
        _openDevice = openDevice;
        _readDevice = readDevice;
        _closeDevice = closeDevice;
        _clock = clock;
    }

    public Task InitializeAsync()
    {
        EnsureOpen();
        return Task.CompletedTask;
    }

    private NvmlReturn OpenDevice()
    {
        if (_libraryHandle == IntPtr.Zero && !NativeLibrary.TryLoad("nvml.dll", out _libraryHandle))
        {
            string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!NativeLibrary.TryLoad(Path.Combine(system, "nvml.dll"), out _libraryHandle) &&
                !NativeLibrary.TryLoad(Path.Combine(programs, @"NVIDIA Corporation\NVSMI\nvml.dll"), out _libraryHandle))
                return NvmlReturn.LibraryNotFound;
        }

        NvmlReturn status = Imports.Init();
        if (status is not (NvmlReturn.Success or NvmlReturn.AlreadyInitialized)) return status;
        _isInitialized = true;

        status = Imports.DeviceGetCount(out uint count);
        if (status != NvmlReturn.Success) return status;
        if (count == 0) return NvmlReturn.NotFound;
        _deviceCount = count;

        status = Imports.DeviceGetHandleByIndex(0, out _deviceHandle);
        if (status != NvmlReturn.Success) return status;
        if (_deviceHandle == IntPtr.Zero) return NvmlReturn.NotFound;

        var name = new StringBuilder(64);
        status = Imports.DeviceGetName(_deviceHandle, name, 64);
        if (IsAdapterUnavailable(status)) return status;
        _deviceName = status == NvmlReturn.Success ? name.ToString() : "NVIDIA GPU";
        return NvmlReturn.Success;
    }

    private void EnsureOpen()
    {
        long now = _clock();
        if (IsAvailable || _libraryUnavailable || now < _nextOpen) return;

        NvmlReturn status;
        try
        {
            _closeDevice();
            status = _openDevice();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            status = NvmlReturn.LibraryNotFound;
        }

        IsAvailable = status == NvmlReturn.Success;
        _libraryUnavailable = status == NvmlReturn.LibraryNotFound;
        AdapterTemporarilyUnavailable = IsAdapterUnavailable(status);
        _nextOpen = now + AdapterRetryMs;
    }

    public Task<HardwareMetrics> GetMetricsAsync()
    {
        EnsureOpen();
        var metrics = new HardwareMetrics { Timestamp = DateTime.Now, SensorSourceDetails = ProviderName };
        if (!IsAvailable) return Task.FromResult(metrics);
        metrics.GpuName = _deviceName;
        metrics.GpuNameIsAmbiguous = _deviceCount > 1 || _deviceName == "NVIDIA GPU";

        NvmlReturn status;
        try
        {
            status = _readDevice(metrics);
        }
        catch (AdapterUnavailableException ex)
        {
            status = ex.Status;
        }
        catch (EntryPointNotFoundException)
        {
            // Older drivers can lack optional sensor calls. Keep the readings already collected.
            status = NvmlReturn.NotSupported;
        }

        if (IsAdapterUnavailable(status))
        {
            IsAvailable = false;
            AdapterTemporarilyUnavailable = true;
            _nextOpen = _clock() + AdapterRetryMs;
            metrics = new HardwareMetrics { Timestamp = metrics.Timestamp, SensorSourceDetails = ProviderName };
        }

        return Task.FromResult(metrics);
    }

    private NvmlReturn ReadDevice(HardwareMetrics metrics)
    {
        // 1. GPU Utilization
        if (ReadSucceeded(Imports.DeviceGetUtilizationRates(_deviceHandle, out var util)))
        {
            metrics.GpuUsagePercent = util.Gpu;
        }

        // 2. GPU Temperature (sensorType 0 = NVML_TEMPERATURE_GPU)
        if (ReadSucceeded(Imports.DeviceGetTemperature(_deviceHandle, 0, out uint temp)))
        {
            metrics.GpuTemperatureC = temp;
        }

        // 3. VRAM Memory Info
        if (ReadSucceeded(Imports.DeviceGetMemoryInfo(_deviceHandle, out var mem)))
        {
            double totalGb = mem.Total / (1024.0 * 1024.0 * 1024.0);
            double freeGb = mem.Free / (1024.0 * 1024.0 * 1024.0);
            double usedGb = mem.Used / (1024.0 * 1024.0 * 1024.0);
            double percent = totalGb > 0 ? (usedGb / totalGb) * 100.0 : 0.0;

            metrics.VramTotalGb = Math.Round(totalGb, 1);
            metrics.VramAvailableGb = Math.Round(freeGb, 1);
            metrics.VramUsedGb = Math.Round(usedGb, 1);
            metrics.VramUsagePercent = Math.Round(percent, 1);
        }

        // 4. Power Usage (in milliwatts)
        if (ReadSucceeded(Imports.DeviceGetPowerUsage(_deviceHandle, out uint powerMilliWatts)) && powerMilliWatts != uint.MaxValue)
            metrics.GpuPowerWatts = Math.Round(powerMilliWatts / 1000.0, 1);

        // 5. Graphics Clock (type 0 = NVML_CLOCK_GRAPHICS, type 1 = NVML_CLOCK_SM)
        uint clockMhz = 0;
        bool clockRead = (ReadSucceeded(Imports.DeviceGetClockInfo(_deviceHandle, 0, out clockMhz)));
        if (!clockRead || clockMhz == 0)
        {
            clockRead = (ReadSucceeded(Imports.DeviceGetClockInfo(_deviceHandle, 1, out clockMhz)));
        }

        if (clockRead && clockMhz > 0)
        {
            // Sanity check for mobile Optimus / low-power P-State sleep:
            // On NVIDIA laptops (e.g. RTX 4070 Laptop), when the GPU is in deep idle / RTD3 sleep
            // drawing ~1.2W with 0% load, the hardware PLL is powered off, and nvmlDeviceGetClockInfo
            // frequently returns the static VBIOS Boost clock target (2175 MHz).
            // If the GPU is in idle P-State (P8/P5/P15) or drawing <= 5W with 0% load,
            // the true operating clock is the base idle clock (~210 MHz).
            uint pState = 0;
            bool hasPState = ReadSucceeded(Imports.DeviceGetPerformanceState(_deviceHandle, out pState));

            double watts = metrics.GpuPowerWatts.GetValueOrDefault(0);
            double usage = metrics.GpuUsagePercent.GetValueOrDefault(0);

            if (clockMhz >= 1800 && (usage < 2.0 && watts <= 5.0 || (hasPState && pState >= 8)))
            {
                metrics.GpuClockMhz = 210;
            }
            else
            {
                metrics.GpuClockMhz = clockMhz;
            }
        }

        // 6. Fan Speed & Fans Count (Real physical hardware tachometers)
        if (ReadSucceeded(Imports.DeviceGetNumFans(_deviceHandle, out uint numFans)) && numFans > 0)
        {
            uint overallSpeed = 0;
            ReadSucceeded(Imports.DeviceGetFanSpeed(_deviceHandle, out overallSpeed));

            for (uint f = 0; f < numFans; f++)
            {
                uint fanSpeed = overallSpeed;
                if (ReadSucceeded(Imports.DeviceGetFanSpeed_v2(_deviceHandle, f, out uint indSpeed)))
                {
                    fanSpeed = indSpeed;
                }

                var info = new Imports.NvmlFanSpeedInfo
                {
                    Version = (uint)(Marshal.SizeOf<Imports.NvmlFanSpeedInfo>() | (1 << 24)),
                    Fan = f,
                    Speed = 0
                };

                double? fanRpm = null;
                if (ReadSucceeded(Imports.DeviceGetFanSpeedRPM(_deviceHandle, ref info)))
                {
                    fanRpm = info.Speed;
                }
                else if (fanSpeed == 0 && metrics.GpuTemperatureC.GetValueOrDefault(0) < 55)
                {
                    fanRpm = 0.0;
                }

                string fanNum = (f + 1).ToString();
                string fanName = $"GPU Fan {fanNum}";
                string fanDisplayName = numFans == 1 ? "Вентилятор видеокарты" : $"Вентилятор GPU #{fanNum}";
                string fanDesc = f == 0
                    ? "Отвод тепла от графического процессора (GPU Core)"
                    : (f == 1 ? "Обдув видеопамяти и подсистемы питания (VRM)" : "Сквозной обдув радиатора видеокарты");

                metrics.Fans.Add(new FanMetric
                {
                    Id = $"nvml-gpu-fan-{f}",
                    Name = fanName,
                    DisplayName = fanDisplayName,
                    Role = "GPU",
                    Description = fanDesc,
                    HardwareDevice = _deviceName,
                    Percent = fanSpeed,
                    Rpm = fanRpm,
                    SensorSource = (fanRpm.HasValue && fanRpm.Value > 0) ? "NVML (Датчик)" : (fanSpeed == 0 ? "Zero-RPM" : "NVML")
                });
            }
        }
        return NvmlReturn.Success;
    }

    private static bool IsAdapterUnavailable(NvmlReturn status) =>
        status is NvmlReturn.Uninitialized or NvmlReturn.NotFound or NvmlReturn.DriverNotLoaded or
            NvmlReturn.Timeout or NvmlReturn.GpuIsLost or NvmlReturn.ResetRequired;

    private static bool ReadSucceeded(NvmlReturn status) =>
        IsAdapterUnavailable(status) ? throw new AdapterUnavailableException(status) : status == NvmlReturn.Success;

    private sealed class AdapterUnavailableException(NvmlReturn status) : Exception
    {
        internal NvmlReturn Status { get; } = status;
    }

    private void CloseDevice()
    {
        _deviceHandle = IntPtr.Zero;
        if (!_isInitialized) return;
        _isInitialized = false;
        try { Imports.Shutdown(); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
    }

    public void Dispose()
    {
        IsAvailable = false;
        _closeDevice();
        if (_libraryHandle == IntPtr.Zero) return;
        NativeLibrary.Free(_libraryHandle);
        _libraryHandle = IntPtr.Zero;
    }
}
