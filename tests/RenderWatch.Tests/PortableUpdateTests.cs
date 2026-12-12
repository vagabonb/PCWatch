using RenderWatch.App.Services;
using RenderWatch.Core.Models;

namespace RenderWatch.Tests;

public sealed class PortableUpdateTests
{
    [Fact]
    public void BlockedReplacementRestartsPreviousVersionOnce()
    {
        if (!OperatingSystem.IsWindows()) return;
        var dir = Directory.CreateTempSubdirectory("PCWatch-locked-test-");
        try
        {
            string helper = typeof(PortableUpdateTests).Assembly.Location;
            string target = Path.Combine(dir.FullName, "PCWatch.exe");
            string pending = PortableUpdateWorker.PendingPath(dir.FullName);
            File.Copy(helper, target);
            File.Copy(typeof(HardwareMetrics).Assembly.Location, pending);
            var package = new UpdatePackage(UpdatePackage.ReadVersion(pending), new FileInfo(pending).Length,
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(pending))));
            using var locked = File.Open(target, FileMode.Open, FileAccess.Read, FileShare.Read);
            var starts = new List<(string, string)>();
            var error = Record.Exception(() => PortableUpdateWorker.Install(target, dir.FullName, package,
                "--notch", helper, (path, mode) => starts.Add((path, mode))));
            Assert.True(error is IOException or UnauthorizedAccessException);
            Assert.Equal((target, "--notch"), Assert.Single(starts));
            Assert.Equal(File.ReadAllBytes(helper), File.ReadAllBytes(target));
            Assert.Empty(dir.GetFiles("*.update-*"));
        }
        finally { dir.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void FailedStagingRestartsOnlyTheOriginalExecutable(bool invalidDownload, bool unrelatedTarget)
    {
        var dir = Directory.CreateTempSubdirectory("PCWatch-update-test-");
        try
        {
            string helper = typeof(PortableUpdateTests).Assembly.Location;
            string target = Path.Combine(dir.FullName, "PCWatch.exe");
            File.Copy(unrelatedTarget ? typeof(object).Assembly.Location : helper, target);
            if (invalidDownload) File.WriteAllText(PortableUpdateWorker.PendingPath(dir.FullName), "bad");
            var package = new UpdatePackage(new Version(9, 0, 0, 0), 42, new string('0', 64));
            var starts = new List<(string, string)>();
            var error = Record.Exception(() => PortableUpdateWorker.Install(target, dir.FullName, package,
                "--taskbar", helper, (path, mode) => starts.Add((path, mode))));
            if (invalidDownload) Assert.IsType<InvalidDataException>(error);
            else Assert.IsType<FileNotFoundException>(error);
            if (unrelatedTarget) Assert.Empty(starts);
            else Assert.Equal((target, "--taskbar"), Assert.Single(starts));
            Assert.Empty(dir.GetFiles("*.update-*"));
        }
        finally { dir.Delete(recursive: true); }
    }
}
