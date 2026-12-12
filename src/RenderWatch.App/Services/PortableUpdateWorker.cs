using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;

namespace RenderWatch.App.Services;

internal sealed record UpdatePackage(Version Version, long Size, string Sha256)
{
    public static Version ReadVersion(string path)
    {
        var info = FileVersionInfo.GetVersionInfo(path);
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
    }

    public bool Matches(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length != Size || ReadVersion(path) != Version)
            return false;

        using var stream = File.OpenRead(path);
        return string.Equals(Convert.ToHexString(SHA256.HashData(stream)), Sha256, StringComparison.OrdinalIgnoreCase);
    }
}

internal static class PortableUpdateWorker
{
    internal const string Command = "--install-portable-update";
    internal const string ReadinessArgument = "--update-ready";
    internal const string RollbackArgument = "--update-rollback";
    private const string WorkerPrefix = "RenderWatch.UpdateWorker-";
    private const string ReadinessPrefix = @"Local\PCWatch.UpdateReady.";

    internal static string PendingPath(string cache) => Path.Combine(cache, "RenderWatch.pending");

    internal static void Start(string target, string cache, UpdatePackage package, string restartMode)
    {
        Directory.CreateDirectory(cache);
        var helper = Path.Combine(cache, WorkerPrefix + Guid.NewGuid().ToString("N") + ".exe");
        File.Copy(target, helper);

        using var parent = Process.GetCurrentProcess();
        var startInfo = new ProcessStartInfo(helper)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(target)!
        };
        foreach (var arg in new[]
        {
            Command, target, parent.Id.ToString(CultureInfo.InvariantCulture),
            parent.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture),
            package.Version.ToString(), package.Size.ToString(CultureInfo.InvariantCulture), package.Sha256, restartMode
        })
            startInfo.ArgumentList.Add(arg);

        try
        {
            using var process = Process.Start(startInfo) ?? throw new IOException("Could not start the update helper.");
        }
        catch
        {
            TryDelete(helper);
            throw;
        }
    }

    internal static int Run(string[] args)
    {
        var helper = Environment.ProcessPath;
        if (helper == null || !Path.GetFileName(helper).StartsWith(WorkerPrefix, StringComparison.Ordinal) ||
            args.Length != 8 || !Path.IsPathFullyQualified(args[1]) ||
            !int.TryParse(args[2], out int parentId) || !long.TryParse(args[3], out long parentStart) ||
            !Version.TryParse(args[4], out var version) || !long.TryParse(args[5], out long size) || size <= 0 ||
            args[6].Length != 64 || !args[6].All(Uri.IsHexDigit) || args[7] is not ("" or "--taskbar" or "--tray" or "--notch"))
            return 1;

        string cache = Path.GetDirectoryName(helper)!;
        string target = Path.GetFullPath(args[1]);
        var package = new UpdatePackage(version, size, args[6]);
        try
        {
            WaitForParent(parentId, parentStart, target);
            if (UpdatePackage.ReadVersion(target) >= package.Version) return 0;

            Install(target, cache, package, args[7], helper, RestartPrevious);
            return 0;
        }
        catch (Exception ex)
        {
            Log(cache, ex);
            return 1;
        }
    }

    private static void WaitForParent(int id, long started, string target)
    {
        Process parent;
        try
        {
            parent = Process.GetProcessById(id);
        }
        catch (ArgumentException)
        {
            return;
        }

        using (parent)
        {
            if (parent.HasExited || parent.StartTime.ToUniversalTime().Ticks != started) return;
            if (!string.Equals(parent.MainModule?.FileName, target, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The target is not the executable that requested the update.");
            if (!parent.WaitForExit(60_000))
                throw new TimeoutException("PC Watch did not finish closing within one minute.");
        }
    }

    private static void RestartPrevious(string target, string restartMode)
    {
        using var previous = StartApplication(target, restartMode, RollbackArgument);
    }

    internal static void Install(string target, string cache, UpdatePackage package, string restartMode,
        string helper, Action<string, string> restartPrevious)
    {
        string pending = PendingPath(cache);
        string staged = target + ".update-" + Guid.NewGuid().ToString("N");
        string backup = target + ".previous";
        try
        {
            File.Copy(pending, staged);
            if (!package.Matches(staged))
                throw new InvalidDataException("The downloaded file does not match the release version or SHA-256.");

            // Both the staged file and its backup are on the target volume.
            ReplaceFile(staged, target, backup);

            Process? app = null;
            try
            {
                string eventName = ReadinessPrefix + Guid.NewGuid().ToString("N");
                using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, eventName);
                app = StartApplication(target, restartMode, ReadinessArgument, eventName);
                WaitForReady(app, ready);
            }
            catch
            {
                if (app != null && !app.HasExited)
                {
                    if (!app.CloseMainWindow() || !app.WaitForExit(2_000))
                    {
                        try { app.Kill(); }
                        catch (InvalidOperationException) when (app.HasExited) { }
                        if (!app.WaitForExit(5_000))
                            throw new IOException("The unready PC Watch instance could not be stopped for rollback.");
                    }
                }
                ReplaceFile(backup, target, null);
                throw;
            }
            finally { app?.Dispose(); }

            TryDelete(pending);
        }
        catch
        {
            // The helper is an exact copy of the requesting EXE. Never start an
            // unrelated target or a stale backup after a failed replacement.
            try
            {
                using var original = File.OpenRead(helper);
                var previous = new UpdatePackage(UpdatePackage.ReadVersion(helper), original.Length,
                    Convert.ToHexString(SHA256.HashData(original)));
                if (!File.Exists(target) && previous.Matches(backup)) File.Move(backup, target);
                if (previous.Matches(target)) restartPrevious(target, restartMode);
            }
            catch (Exception ex) { Log(cache, ex); }
            throw;
        }
        finally
        {
            TryDelete(staged);
        }
    }

    internal static string? ReadinessEventFromArguments(string[] args)
    {
        int index = Array.IndexOf(args, ReadinessArgument);
        if (index < 0 || index + 1 >= args.Length) return null;
        string value = args[index + 1];
        return value.StartsWith(ReadinessPrefix, StringComparison.Ordinal) &&
            Guid.TryParseExact(value.AsSpan(ReadinessPrefix.Length), "N", out _) ? value : null;
    }

    internal static void ConfirmReady(string eventName)
    {
        if (!EventWaitHandle.TryOpenExisting(eventName, out var ready)) return;
        using (ready) ready.Set();
    }

    private static Process StartApplication(string target, string restartMode, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(target)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(target)!
        };
        if (restartMode.Length != 0) startInfo.ArgumentList.Add(restartMode);
        foreach (string argument in arguments) startInfo.ArgumentList.Add(argument);
        return Process.Start(startInfo) ?? throw new IOException("Could not start PC Watch.");
    }

    private static void WaitForReady(Process app, EventWaitHandle ready)
    {
        var waiting = Stopwatch.StartNew();
        while (waiting.Elapsed < TimeSpan.FromSeconds(45))
        {
            if (app.HasExited)
                throw new IOException($"The updated PC Watch exited before it was ready (exit code {app.ExitCode}).");
            if (ready.WaitOne(100))
            {
                if (app.WaitForExit(750))
                    throw new IOException($"The updated PC Watch exited immediately after startup (exit code {app.ExitCode}).");
                return;
            }
        }
        throw new TimeoutException("The updated PC Watch did not confirm a successful startup.");
    }

    private static void ReplaceFile(string source, string target, string? backup)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Replace(source, target, backup);
                return;
            }
            catch (IOException ex) when (attempt < 19 && (ex.HResult & 0xFFFF) is 32 or 33)
            {
                Thread.Sleep(250);
            }
        }
    }

    internal static void CleanOldWorkers(string cache)
    {
        if (!Directory.Exists(cache)) return;
        foreach (var helper in Directory.EnumerateFiles(cache, WorkerPrefix + "*.exe"))
            TryDelete(helper);
    }

    internal static void Log(string cache, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(cache);
            File.AppendAllText(Path.Combine(cache, "update-error.log"), $"{DateTimeOffset.Now:O} {ex}{Environment.NewLine}");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
