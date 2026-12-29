namespace PcMonitor;

/// <summary>One sensor value at one moment, detached from the hardware library.</summary>
public sealed record Reading(string Id, string Name, SensorType Type, float? Value, float? Min, float? Max);

public sealed record Device(string Id, string Name, HardwareType Type, IReadOnlyList<Reading> Readings)
{
    public bool IsGpu => Type is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel or HardwareType.GpuApple;

    /// <summary>Graphics built into the processor, as far as the name tells.</summary>
    public bool IsIntegratedGpu => IsGpu && Name.Contains("Graphics") && !Name.Contains("Arc");

    /// <summary>Name without maker and trademark signs, for narrow places.</summary>
    public string ShortName => new[] { "AMD ", "NVIDIA ", "Intel(R) ", "Intel ", "(TM)", "(R)" }.Aggregate(Name, (n, x) => n.Replace(x, ""));

    /// <summary>Working graphics cards, the one with most memory of its own first.</summary>
    public static List<Device> Gpus(IReadOnlyList<Device> all) => all.Where(d => d.IsGpu && d.Readings.Count > 0)
        .OrderByDescending(d => d.Get(SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total") ?? 0).ToList();

    /// <summary>The library also lists virtual memory and individual modules.</summary>
    public bool IsPhysicalMemory => Type == HardwareType.Memory && !Name.Contains("Virtual") && Get(SensorType.Load, "Memory") is not null;

    /// <summary>First usable value among the given names, in order; with no names, the first of that type.</summary>
    public float? Get(SensorType type, params string[] names)
    {
        var ofType = Readings.Where(r => r.Type == type && r.Value is not null);
        if (names.Length == 0) return ofType.FirstOrDefault()?.Value;
        foreach (var name in names)
            if (ofType.FirstOrDefault(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } hit)
                return hit.Value;
        return null;
    }
}

public interface ISensorSource : IDisposable
{
    IReadOnlyList<Device> Read();
}

/// <summary>Invented values, used only with --demo to look at the window without real hardware.</summary>
public sealed class DemoSource : ISensorSource, IFanOutputs
{
    private readonly Dictionary<string, float> _set = [];
    private FanChannel[] _fans = [];
    public IReadOnlyList<FanChannel> Fans => _fans;
    public void SetFan(string id, float? percent) { if (percent is { } p) _set[id] = p; else _set.Remove(id); }

    private int _t;
    private readonly Dictionary<string, (float Min, float Max)> _range = [];

    public IReadOnlyList<Device> Read()
    {
        _t++;
        float Wave(double mid, double amp, double speed) =>
            (float)(mid + amp * Math.Sin(_t * speed) + amp * 0.4 * Math.Sin(_t * speed * 3.7));
        Reading R(string id, string name, SensorType type, float v)
        {
            var r = _range.TryGetValue(id, out var old) ? (Math.Min(old.Min, v), Math.Max(old.Max, v)) : (v, v);
            _range[id] = r;
            return new Reading(id, name, type, v, r.Item1, r.Item2);
        }
        float Rpm(string id, double full, double auto) => _set.TryGetValue(id, out var p) ? (float)(full * p / 100) : (float)auto;
        float cpuFan = Rpm("f1", 2100, Wave(1180, 90, .12)), systemFan = Rpm("f2", 1500, Wave(840, 40, .1));
        float? Percent(string id) => _set.TryGetValue(id, out var p) ? p : null;
        _fans = [new("f1", "CPU Fan", Percent("f1"), cpuFan), new("f2", "System Fan #1", Percent("f2"), systemFan), new("f3", "System Fan #2", null, 0)];
        return
        [
            new("/mb", "Placă de bază demo", HardwareType.Motherboard, []),
            new("/mb/sio", "Super I/O demo", HardwareType.SuperIO,
            [
                R("f1", "CPU Fan", SensorType.Fan, cpuFan), R("f2", "System Fan #1", SensorType.Fan, systemFan),
                R("f3", "System Fan #2", SensorType.Fan, 0), R("mt", "System", SensorType.Temperature, Wave(38, 1, .05)),
            ]),
            new("/cpu", "Procesor demo", HardwareType.Cpu,
            [
                R("c1", "CPU Total", SensorType.Load, Wave(42, 22, .15)), R("c2", "CPU Package", SensorType.Temperature, Wave(63, 9, .09)),
                R("c3", "Core #1", SensorType.Clock, Wave(4600, 250, .3)), R("c4", "CPU Package", SensorType.Power, Wave(78, 25, .15)),
            ]),
            new("/gpu", "Placă video demo", HardwareType.GpuNvidia,
            [
                R("g1", "GPU Core", SensorType.Load, Wave(68, 18, .11)), R("g2", "GPU Core", SensorType.Temperature, Wave(82, 3, .06)),
                R("g3", "GPU Core", SensorType.Clock, Wave(2450, 90, .2)), R("g4", "GPU Package", SensorType.Power, Wave(190, 40, .11)),
                R("g5", "GPU Memory Used", SensorType.SmallData, 6200), R("g6", "GPU Memory Total", SensorType.SmallData, 12288),
                R("g7", "GPU Fan", SensorType.Fan, Wave(1540, 80, .06)), R("g8", "GPU Fan", SensorType.Control, Wave(48, 3, .06)),
                R("g9", "GPU Hot Spot", SensorType.Temperature, Wave(94, 3, .06)), R("g10", "GPU Memory", SensorType.Temperature, Wave(86, 2, .05)),
                R("g11", "GPU Memory", SensorType.Clock, 2518), R("g12", "GPU Core", SensorType.Voltage, Wave(1.05, .03, .2)),
            ]),
            new("/igpu", "Integrată demo Graphics", HardwareType.GpuAmd,
            [
                R("i1", "GPU Core", SensorType.Load, Wave(6, 4, .2)), R("i2", "GPU Core", SensorType.Clock, 600),
                R("i3", "GPU Memory Used", SensorType.SmallData, 210), R("i4", "GPU Memory Total", SensorType.SmallData, 512),
                R("i5", "GPU VR SoC", SensorType.Temperature, Wave(41, 1, .05)), R("i6", "GPU Core", SensorType.Power, Wave(9, 1, .1)),
            ]),
            new("/ram", "Total Memory", HardwareType.Memory,
            [
                R("r1", "Memory", SensorType.Load, Wave(56, 4, .04)), R("r2", "Memory Used", SensorType.Data, 17.9f),
                R("r3", "Memory Available", SensorType.Data, 14f),
            ]),
            new("/ssd", "SSD demo", HardwareType.Storage,
            [
                R("s1", "Used Space", SensorType.Load, 61), R("s2", "Total Activity", SensorType.Load, Math.Max(0, Wave(14, 14, .5))),
                R("s3", "Temperature", SensorType.Temperature, Wave(44, 2, .05)),
                R("s4", "Read Rate", SensorType.Throughput, Math.Max(0, Wave(9e7, 8e7, .5))), R("s5", "Write Rate", SensorType.Throughput, 2.1e6f),
            ]),
            new("/net", "Ethernet", HardwareType.Network,
            [
                R("n1", "Download Speed", SensorType.Throughput, Math.Max(0, Wave(4e6, 3e6, .3))),
                R("n2", "Upload Speed", SensorType.Throughput, Math.Max(0, Wave(4e5, 2e5, .4))),
                R("n3", "Data Downloaded", SensorType.Data, 3.2f),
            ]),
        ];
    }

    public void Dispose() { }
}
