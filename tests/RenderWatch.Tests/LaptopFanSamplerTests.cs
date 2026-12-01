using RenderWatch.Core.Hardware;

namespace RenderWatch.Tests;

public sealed class LaptopFanSamplerTests
{
    [Fact]
    public async Task BusyDriverReturnsWithoutBlockingAndDoesNotStartConcurrentReads()
    {
        using var release = new ManualResetEventSlim();
        int calls = 0;
        var sampler = new LaptopFanSampler(() =>
        {
            Interlocked.Increment(ref calls);
            release.Wait(TimeSpan.FromSeconds(5));
            return new OemLaptopFanMonitor.LaptopFanReading { CpuRpm = 1_234, Source = "Test" };
        });

        try
        {
            Assert.Null(await sampler.ReadAsync().WaitAsync(TimeSpan.FromSeconds(2)));
            Assert.Null(await sampler.ReadAsync().WaitAsync(TimeSpan.FromSeconds(2)));
            Assert.Equal(1, Volatile.Read(ref calls));
        }
        finally
        {
            release.Set();
        }

        OemLaptopFanMonitor.LaptopFanReading? reading = null;
        for (int attempt = 0; attempt < 20 && reading == null; attempt++)
        {
            await Task.Delay(20);
            reading = await sampler.ReadAsync();
        }
        Assert.Equal(1_234d, reading?.CpuRpm);
        Assert.Equal(1, Volatile.Read(ref calls));
    }
}
