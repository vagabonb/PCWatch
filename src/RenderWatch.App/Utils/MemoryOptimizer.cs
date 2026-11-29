using System.Runtime.InteropServices;

namespace RenderWatch.App.Utils;

internal static class MemoryOptimizer
{
    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentProcess();

    [DllImport("psapi.dll")]
    private static extern int EmptyWorkingSet(nint process);

    internal static void TrimWorkingSet() => EmptyWorkingSet(GetCurrentProcess());
}
