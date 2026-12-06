using System.Runtime.InteropServices;
using System.Text;

namespace RenderWatch.Core.Hardware;

internal sealed class NvidiaAdapterPresence
{
    internal enum State { Unknown, Present, Offline }
    internal readonly record struct Observation(State Status, string? Name = null);

    private const int ProbeIntervalMs = 2_000;
    private readonly Func<Observation> _probe;
    private readonly Func<long> _clock;
    private long _nextProbe = long.MinValue;
    private bool _previousProbeOffline;
    private string? _name;
    private State _state;

    public NvidiaAdapterPresence() : this(ReadDeviceTree, () => Environment.TickCount64) { }

    internal NvidiaAdapterPresence(Func<Observation> probe, Func<long> clock)
    {
        _probe = probe;
        _clock = clock;
    }

    public string? PreferredName => _state == State.Present ? _name ?? "NVIDIA GPU" : null;

    public bool CanUseFallbackGpu(string? name) =>
        _state == State.Unknown || (_state == State.Present) == IsNvidiaName(name);

    public void ObserveSensorName(string? name)
    {
        if (IsNvidiaName(name) && name != "NVIDIA GPU") _name = name;
    }

    public State Refresh()
    {
        long now = _clock();
        if (now < _nextProbe) return _state;
        _nextProbe = now + ProbeIntervalMs;

        var observation = _probe();
        if (observation.Status == State.Present)
        {
            if (IsNvidiaName(observation.Name)) _name ??= observation.Name;
            _state = State.Present;
        }
        else if (observation.Status == State.Offline && (_previousProbeOffline || _state == State.Unknown))
        {
            // Confirm removal again if the adapter was present before a device tree change.
            _state = State.Offline;
            _name = null;
        }
        _previousProbeOffline = observation.Status == State.Offline;
        return _state;
    }

    private static bool IsNvidiaName(string? name) =>
        name?.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) == true ||
        name?.Contains("GeForce", StringComparison.OrdinalIgnoreCase) == true;

    private static Observation ReadDeviceTree()
    {
        const uint presentDisplayDevices = 0x300; // CM_GETIDLIST_FILTER_PRESENT | CM_GETIDLIST_FILTER_CLASS
        const string displayClass = "{4d36e968-e325-11ce-bfc1-08002be10318}";
        if (!OperatingSystem.IsWindows() ||
            CM_Get_Device_ID_List_SizeW(out uint size, displayClass, presentDisplayDevices) != 0 || size == 0)
            return new(State.Unknown);

        var buffer = new char[size];
        if (CM_Get_Device_ID_ListW(displayClass, buffer, size, presentDisplayDevices) != 0)
            return new(State.Unknown);

        bool uncertain = false;
        ReadOnlySpan<char> remaining = buffer;
        int end;
        while ((end = remaining.IndexOf('\0')) > 0)
        {
            ReadOnlySpan<char> id = remaining[..end];
            remaining = remaining[(end + 1)..];
            if (!id.StartsWith(@"PCI\VEN_10DE&", StringComparison.OrdinalIgnoreCase)) continue;

            if (CM_Locate_DevNodeW(out uint node, id.ToString(), 0) != 0 ||
                CM_Get_DevNode_Status(out uint flags, out uint problem, node, 0) != 0)
            {
                uncertain = true;
                continue;
            }

            // A sleeping adapter still belongs to the device tree. Switch only on explicit
            // disable/removal, even if a driver reset temporarily clears the started flag.
            const uint hasProblem = 0x400; // DN_HAS_PROBLEM
            if ((flags & hasProblem) != 0 && problem is
                0x16 or 0x18 or 0x1D or 0x2D or 0x2F) // disabled, missing, hardware disabled, phantom, ejected
                continue;

            return new(State.Present, ReadDeviceName(node));
        }
        return new(uncertain || end < 0 ? State.Unknown : State.Offline);
    }

    private static string? ReadDeviceName(uint node)
    {
        var buffer = new byte[512];
        uint size = (uint)buffer.Length;
        const uint deviceDescription = 1; // CM_DRP_DEVICEDESC
        if (CM_Get_DevNode_Registry_PropertyW(node, deviceDescription, out uint type, buffer, ref size, 0) != 0 ||
            type != 1 || size == 0 || size > buffer.Length)
            return null;

        string name = Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0');
        return name.StartsWith('@') ? name[(name.LastIndexOf(';') + 1)..] : name;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_ID_List_SizeW(out uint len, string filter, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_ID_ListW(string filter,
        [Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U2)] char[] buffer, uint len, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Locate_DevNodeW(out uint node, string id, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint node, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_Registry_PropertyW(uint node, uint property, out uint type,
        [Out] byte[] buffer, ref uint len, uint flags);
}
