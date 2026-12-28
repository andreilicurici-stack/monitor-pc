using System.Net.NetworkInformation;
using System.Text.RegularExpressions;

namespace PcMonitor;

/// <summary>Reads the hardware of a Mac, Intel or Apple Silicon. No administrator rights needed.</summary>
public sealed class MacSource : SourceBase
{
    private readonly Mac.Smc _smc = new();
    private readonly Mac.Thermometers _thermometers = new();
    private readonly string _cpuName = Mac.SysctlText("machdep.cpu.brand_string") ?? "Procesor";
    private readonly string _model = Mac.SysctlText("hw.model") ?? "Mac";
    private readonly double _memory = Mac.Sysctl("hw.memsize") is { Length: 8 } b ? BitConverter.ToUInt64(b) : 0;
    private readonly uint _host = Mac.mach_host_self();
    private readonly HashSet<string> _wifi = Regex.Matches(Run("networksetup", "-listallhardwareports") ?? "", @"Hardware Port: Wi-Fi\s+Device: (\S+)")
        .Select(m => m.Groups[1].Value).ToHashSet();
    private readonly HashSet<string> _logged = [];
    private uint[]? _ticks;

    public override IReadOnlyList<Device> Read()
    {
        var heat = _thermometers.Read();
        List<Device> all = [new("/mb", _model, HardwareType.Motherboard, [])];
        Try(() => [Board(heat)]);
        Try(() => [Cpu(heat)]);
        Try(() => Gpus(heat));
        Try(() => Memory() is { } ram ? [ram] : []);
        Try(() => Disks(heat));
        Try(Networks);
        return all;

        // Apple changes these interfaces without notice; one that fails must not take the others along.
        void Try(Func<IEnumerable<Device>> read)
        {
            try { all.AddRange(read().ToList()); }
            catch (Exception e) when (e is EntryPointNotFoundException or IOException or InvalidOperationException) { if (_logged.Add(e.Message)) Log.Write(e); }
        }
    }

    private Device Board(List<(string Name, double Celsius)> heat)
    {
        var r = new List<Reading>();
        int fans = (int)(_smc.Read("FNum") ?? 0);
        for (int i = 0; i < Math.Min(fans, 10); i++) Add(r, $"/smc/fan{i}", $"Ventilator {i + 1}", SensorType.Fan, _smc.Read($"F{i}Ac"));
        Add(r, "/smc/power", "Consum total", SensorType.Power, _smc.Read("PSTR"));
        foreach (var g in heat.GroupBy(h => h.Name)) Add(r, "/heat/" + g.Key, g.Key, SensorType.Temperature, g.Average(h => h.Celsius));
        return new("/smc", _model, HardwareType.SuperIO, r);
    }

    private static double? Average(List<(string Name, double Celsius)> heat, params string[] prefixes)
    {
        var hits = heat.Where(h => prefixes.Any(p => h.Name.StartsWith(p, StringComparison.Ordinal))).Select(h => h.Celsius).ToList();
        return hits.Count > 0 ? hits.Average() : null;
    }

    private static double? Heat(double? value) => value is > 0 and < 150 ? value : null;

    private Device Cpu(List<(string Name, double Celsius)> heat)
    {
        var r = new List<Reading>();
        uint count = 4;
        var ticks = new uint[4]; // user, system, idle, nice
        if (Mac.host_statistics(_host, 3, ticks, ref count) == 0)
        {
            if (_ticks is { } old)
            {
                var passed = ticks.Zip(old, (now, before) => (double)unchecked(now - before)).ToArray(); // the counters wrap around
                if (passed.Sum() > 0) Add(r, "/cpu/load", "CPU Total", SensorType.Load, (1 - passed[2] / passed.Sum()) * 100);
            }
            _ticks = ticks;
        }
        // Core sensors where the chip names them (M1), otherwise the die as a whole (M2 and later), otherwise Intel keys.
        Add(r, "/cpu/temp", "CPU Package", SensorType.Temperature,
            Average(heat, "pACC MTR", "eACC MTR") ?? Average(heat, "PMU tdie") ??
            Heat(_smc.Read("TC0P")) ?? Heat(_smc.Read("TC0E")) ?? Heat(_smc.Read("TC0F")) ?? Heat(_smc.Read("TC0D")));
        if (Mac.Sysctl("hw.cpufrequency") is { Length: 8 } hz) Add(r, "/cpu/clock", "Core (nominal)", SensorType.Clock, BitConverter.ToUInt64(hz) / 1e6);
        return new("/cpu", _cpuName.Replace("(R)", "").Replace("(TM)", ""), HardwareType.Cpu, r);
    }

    private IEnumerable<Device> Gpus(List<(string Name, double Celsius)> heat)
    {
        const string stats = "PerformanceStatistics";
        int i = 0;
        foreach (var s in Mac.Services("IOAccelerator"))
        {
            var id = "/gpu/" + i++;
            var r = new List<Reading>();
            var name = Mac.Property(s, "model") as string ?? "Placă video";
            bool apple = name.StartsWith("Apple");
            Add(r, id + "/load", "GPU Core", SensorType.Load, Mac.NumberOf(s, stats, "Device Utilization %") ?? Mac.NumberOf(s, stats, "GPU Activity(%)"));
            Add(r, id + "/temp", "GPU Core", SensorType.Temperature,
                Heat(Mac.NumberOf(s, stats, "Temperature(C)")) ?? (apple ? Average(heat, "GPU MTR") : Heat(_smc.Read("TG0P")) ?? Heat(_smc.Read("TG0D"))));
            var used = Mac.NumberOf(s, stats, apple ? "In use system memory" : "vramUsedBytes");
            Add(r, id + "/used", "GPU Memory Used", SensorType.SmallData, used / 1048576);
            Add(r, id + "/total", "GPU Memory Total", SensorType.SmallData,
                apple ? _memory / 1048576 : (used + Mac.NumberOf(s, stats, "vramFreeBytes")) / 1048576); // Apple chips share the RAM
            Add(r, id + "/clock", "GPU Core", SensorType.Clock, Mac.NumberOf(s, stats, "Core Clock(MHz)"));
            Add(r, id + "/power", "GPU Package", SensorType.Power, Mac.NumberOf(s, stats, "Total Power(W)"));
            Add(r, id + "/fan", "GPU Fan", SensorType.Fan, Mac.NumberOf(s, stats, "Fan Speed(RPM)"));
            var type = apple ? HardwareType.GpuApple : name.Contains("NVIDIA") ? HardwareType.GpuNvidia : name.Contains("AMD") ? HardwareType.GpuAmd : HardwareType.GpuIntel;
            yield return new(id, name, type, r);
        }
    }

    private Device? Memory()
    {
        uint count = 38;
        var v = new uint[64]; // vm_statistics64 as 32-bit words
        if (_memory <= 0 || Mac.host_statistics64(_host, 4, v, ref count) != 0) return null;
        // What Activity Monitor counts as used: app memory (internal, less purgeable), wired and compressed.
        double pages = (double)v[35] - v[22] + v[3] + v[32], used = pages * Environment.SystemPageSize;
        var r = new List<Reading>();
        Add(r, "/ram/load", "Memory", SensorType.Load, used / _memory * 100);
        Add(r, "/ram/used", "Memory Used", SensorType.Data, used / 1073741824);
        Add(r, "/ram/free", "Memory Available", SensorType.Data, (_memory - used) / 1073741824);
        return new("/ram", "Total Memory", HardwareType.Memory, r);
    }

    private IEnumerable<Device> Disks(List<(string Name, double Celsius)> heat)
    {
        const string stats = "Statistics";
        int i = 0;
        foreach (var s in Mac.Services("IOBlockStorageDriver"))
        {
            var name = (Mac.Property(s, "Device Characteristics", "Product Name") as string)?.Trim() ?? "Disc";
            if (name == "Disk Image") continue; // an opened .dmg file, not a drive
            var id = "/disk/" + i;
            var r = new List<Reading>();
            double? time = Mac.NumberOf(s, stats, "Total Time (Read)") + Mac.NumberOf(s, stats, "Total Time (Write)"); // nanoseconds
            Add(r, id + "/activity", "Total Activity", SensorType.Load, Rate(id + "t", time) is { } ns ? Math.Min(100, ns / 1e7) : null);
            Add(r, id + "/read", "Read Rate", SensorType.Throughput, Rate(id + "r", Mac.NumberOf(s, stats, "Bytes (Read)")));
            Add(r, id + "/write", "Write Rate", SensorType.Throughput, Rate(id + "w", Mac.NumberOf(s, stats, "Bytes (Write)")));
            if (i++ == 0) // the internal drive, which holds the system
            {
                Add(r, id + "/temp", "Temperature", SensorType.Temperature, Average(heat, "NAND"));
                var volume = new DriveInfo("/");
                Add(r, id + "/space", "Used Space", SensorType.Load, (1 - (double)volume.TotalFreeSpace / volume.TotalSize) * 100);
            }
            yield return new(id, name, HardwareType.Storage, r);
        }
    }

    private IEnumerable<Device> Networks()
    {
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.Name.StartsWith("en") && n.OperationalStatus == OperationalStatus.Up))
        {
            var id = "/net/" + n.Name;
            var r = new List<Reading>();
            IPInterfaceStatistics s;
            try { s = n.GetIPStatistics(); } catch (NetworkInformationException) { continue; }
            Add(r, id + "/down", "Download Speed", SensorType.Throughput, Rate(id + "d", s.BytesReceived));
            Add(r, id + "/up", "Upload Speed", SensorType.Throughput, Rate(id + "u", s.BytesSent));
            Add(r, id + "/downloaded", "Data Downloaded", SensorType.Data, s.BytesReceived / 1073741824.0);
            Add(r, id + "/uploaded", "Data Uploaded", SensorType.Data, s.BytesSent / 1073741824.0);
            yield return new(id, $"{(_wifi.Contains(n.Name) ? "Wi-Fi" : "Ethernet")} ({n.Name})", HardwareType.Network, r);
        }
    }

    public override void Dispose() => _smc.Dispose();
}
