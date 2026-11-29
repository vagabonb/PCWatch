namespace RenderWatch.Core.Hardware;

internal static class GpuPowerReading
{
    internal static double? Normalize(double? powerWatts, double? loadPercent, bool isMobileNvidia)
    {
        if (powerWatts is not double watts || !double.IsFinite(watts) || watts < 0) return null;

        // Some mobile NVIDIA GPUs report about 590 W when entering Runtime D3.
        if (isMobileNvidia && watts is >= 585 and <= 595 && loadPercent is null or (>= 0 and < 2))
            return null;

        return watts;
    }
}
