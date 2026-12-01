using System.Diagnostics;
using System.Globalization;
using RenderWatch.Core.Models;

namespace RenderWatch.Core.Hardware;

public class NvidiaSmiFallback : IHardwareMonitor
{
    public string ProviderName => "NVIDIA-SMI Utility Fallback";
    public bool IsAvailable => _smiPath.Value != null;

    private readonly Lazy<string?> _smiPath = new(FindExecutable);
    private readonly CancellationTokenSource _lifetime = new();
    private Task<HardwareMetrics?>? _query;
    private HardwareMetrics? _cachedMetrics;
    private long _nextQuery;
    private bool _discardQuery;

    private static string? FindExecutable()
    {
        if (!OperatingSystem.IsWindows()) return null;

        string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string[] paths = [system, Path.Combine(programFiles, @"NVIDIA Corporation\NVSMI"),
            .. (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)];
        foreach (string directory in paths)
        {
            if (!Path.IsPathFullyQualified(directory)) continue;
            string candidate = Path.Combine(directory, "nvidia-smi.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task<HardwareMetrics> GetMetricsAsync()
    {
        StartQuery();
        if (_query is { } query) await query.ConfigureAwait(false);
        return ConsumeCompletedQuery() ?? new HardwareMetrics { Timestamp = DateTime.Now };
    }

    internal HardwareMetrics? GetLatestMetrics()
    {
        var metrics = ConsumeCompletedQuery();
        StartQuery();
        return metrics;
    }

    internal void InvalidateSample()
    {
        _cachedMetrics = null;
        _nextQuery = 0;
        _discardQuery = _query != null;
    }

    private void StartQuery()
    {
        if (_query != null || Environment.TickCount64 < _nextQuery || _smiPath.Value is not { } executable) return;
        var token = _lifetime.Token;
        _query = Task.Run(() => QueryAsync(executable, token));
    }

    private HardwareMetrics? ConsumeCompletedQuery()
    {
        if (_query is { IsCompleted: true } query)
        {
            _cachedMetrics = !_discardQuery && query.IsCompletedSuccessfully ? query.Result : null;
            _ = query.Exception;
            _nextQuery = _discardQuery ? 0 : Environment.TickCount64 + (_cachedMetrics is null ? 5_000 : 2_000);
            _query = null;
            _discardQuery = false;
        }
        return _cachedMetrics;
    }

    private async Task<HardwareMetrics?> QueryAsync(string path, CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(TimeSpan.FromMilliseconds(2500));
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = path,
                Arguments = "--query-gpu=name,temperature.gpu,utilization.gpu,memory.total,memory.free,memory.used,clocks.current.graphics,power.draw --format=csv,noheader,nounits",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };
        bool started = false;
        try
        {
            cts.Token.ThrowIfCancellationRequested();
            started = process.Start();
            if (!started) return null;
            var stdout = process.StandardOutput.ReadToEndAsync(cts.Token);
            var stderr = process.StandardError.ReadToEndAsync(cts.Token);
            await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(cts.Token)).ConfigureAwait(false);
            if (process.ExitCode != 0) return null;
            string output = await stdout.ConfigureAwait(false);
            return ParseResult(output);
        }
        catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException or
            System.ComponentModel.Win32Exception or IOException)
        {
            return null;
        }
        finally
        {
            if (started)
            {
                try { if (!process.HasExited) process.Kill(); }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
    }

    private HardwareMetrics? ParseResult(string output)
    {
        var lines = output.Trim().Split('\n', 2);
        var parts = lines[0].Split(',');
        if (parts.Length < 8) return null;

        static double? Number(string part) =>
            double.TryParse(part.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out double value) &&
            double.IsFinite(value) ? value : null;

        static double? Gigabytes(double? megabytes) =>
            megabytes.HasValue ? Math.Round(megabytes.Value / 1024.0, 1) : null;

        var metrics = new HardwareMetrics
        {
            Timestamp = DateTime.Now,
            GpuName = parts[0].Trim(),
            GpuNameIsAmbiguous = lines.Length > 1,
            SensorSourceDetails = ProviderName,
            GpuTemperatureC = Number(parts[1]),
            GpuUsagePercent = Number(parts[2]),
            VramTotalGb = Gigabytes(Number(parts[3])),
            VramAvailableGb = Gigabytes(Number(parts[4])),
            VramUsedGb = Gigabytes(Number(parts[5])),
            GpuClockMhz = Number(parts[6]),
            GpuPowerWatts = Number(parts[7])
        };
        if (metrics.VramTotalGb is > 0 && metrics.VramUsedGb is double used)
            metrics.VramUsagePercent = Math.Round(used / metrics.VramTotalGb.Value * 100.0, 1);
        return metrics.GpuUsagePercent.HasValue || metrics.GpuTemperatureC.HasValue || metrics.VramUsedGb.HasValue
            ? metrics
            : null;
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
