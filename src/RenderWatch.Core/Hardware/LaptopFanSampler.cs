namespace RenderWatch.Core.Hardware;

using FanReading = RenderWatch.Core.Hardware.OemLaptopFanMonitor.LaptopFanReading;

internal sealed class LaptopFanSampler(Func<FanReading> read)
{
    private static readonly TimeSpan ReadBudget = TimeSpan.FromMilliseconds(75);
    private const long CachedReadingLifetimeMs = 3_000;
    private Task<FanReading>? _pending;
    private FanReading? _cached;
    private long _cachedAt;

    internal async Task<FanReading?> ReadAsync()
    {
        if (_pending is { IsCompleted: false }) return FreshReading();

        var sample = _pending ??= Task.Run(read);
        try
        {
            _cached = await sample.WaitAsync(ReadBudget).ConfigureAwait(false);
            _cachedAt = Environment.TickCount64;
            _pending = null;
        }
        catch (TimeoutException) when (!sample.IsFaulted)
        {
            // A blocked driver call still owns the slot. The next cycle must not start another.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            _pending = null;
            _cached = null;
        }
        return FreshReading();
    }

    private FanReading? FreshReading() =>
        Environment.TickCount64 - _cachedAt <= CachedReadingLifetimeMs ? _cached : null;
}
