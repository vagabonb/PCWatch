namespace RenderWatch.Core.Hardware;

internal sealed class AcpiTemperatureFallback
{
    private int _failures;
    private long _nextProbe;

    internal double? Read(long now, Func<List<(string Name, double TempC, bool IsExplicitCpu)>> probe)
    {
        if (now < _nextProbe) return null;

        double cpu = 0, generic = 0;
        foreach (var (_, temp, isCpu) in probe())
        {
            // Some BIOSes always report fixed ambient values even with no working sensor.
            if (!double.IsFinite(temp) || temp is < 25 or > 110 ||
                Math.Abs(temp - 25) < 0.1 || Math.Abs(temp - 27.85) < 0.25) continue;
            if (isCpu) cpu = Math.Max(cpu, temp);
            else if (temp >= 28.5) generic = Math.Max(generic, temp);
        }

        if (cpu > 0 || generic > 0)
        {
            _failures = 0;
            return Math.Round(cpu > 0 ? cpu : generic);
        }

        _failures++;
        _nextProbe = now + (_failures >= 5 ? 300_000 : _failures >= 2 ? 60_000 : 0);
        return null;
    }
}
