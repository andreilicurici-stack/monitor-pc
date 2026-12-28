using System.Diagnostics;
using System.Text.RegularExpressions;

namespace PcMonitor;

/// <summary>Reads the hardware from /proc and /sys. No administrator rights needed, except for processor power.</summary>
/// <param name="root">Another folder holding proc and sys, for tests.</param>
public sealed partial class LinuxSource(string root = "/") : SourceBase
{
    private static readonly string[] CpuChips = ["coretemp", "k10temp", "zenpower", "cpu_thermal", "cpu-thermal", "soc_thermal"];
    /// <summary>Chips shown with the device they belong to, not with the motherboard.</summary>
    private static readonly string[] OtherChips = ["amdgpu", "nouveau", "nvidia", "i915", "xe", "radeon", "nvme", "drivetemp"];

    private readonly Dictionary<string, string> _gpuNames = [];
    private readonly NvidiaSmi _nvidia = new();
    private (double Busy, double Total) _cpuBefore;

    private string P(string path) => Path.Combine(root, path.TrimStart('/'));

    private static string? Text(string path)
    {
        try { return File.ReadAllText(path).Trim(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } // sensors come and go
    }

    private static double? Num(string path) => Number(Text(path));

    private static string[] Dirs(string path, string pattern = "*")
    {
        try { return Directory.Exists(path) ? [.. Directory.GetDirectories(path, pattern).Order(NaturalOrder.Instance)] : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    private static string[] Files(string path, string pattern)
    {
        try { return Directory.Exists(path) ? [.. Directory.GetFiles(path, pattern).Order(NaturalOrder.Instance)] : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    public override IReadOnlyList<Device> Read()
    {
        var chips = Dirs(P("sys/class/hwmon")).Select(d => (Path: d, Name: Text(d + "/name") ?? "")).ToList();
        List<Device> all = [new("/mb", Board(), HardwareType.Motherboard, [])];
        all.AddRange(chips.Where(c => !CpuChips.Contains(c.Name) && !OtherChips.Contains(c.Name)).Select(Chip).Where(d => d.Readings.Count > 0));
        all.Add(Cpu(chips.Where(c => CpuChips.Contains(c.Name)).Select(c => c.Path)));
        all.AddRange(Gpus());
        if (Memory() is { } ram) all.Add(ram);
        all.AddRange(Disks());
        all.AddRange(Networks());
        return all;
    }

    private string Board()
    {
        var name = $"{Text(P("sys/class/dmi/id/board_vendor"))} {Text(P("sys/class/dmi/id/board_name"))}".Trim();
        return name.Length > 0 ? name : Text(P("sys/firmware/devicetree/base/model"))?.TrimEnd('\0') ?? "necunoscută";
    }

    private Device Cpu(IEnumerable<string> chips)
    {
        var r = new List<Reading>();
        var lines = (Text(P("proc/stat")) ?? "").Split('\n');
        if (lines[0].StartsWith("cpu "))
        {
            // user nice system idle iowait irq softirq steal; guest time is already part of user
            var t = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8).Select(x => Number(x) ?? 0).ToArray();
            double total = t.Sum(), busy = total - t[3] - t[4], passed = total - _cpuBefore.Total;
            if (_cpuBefore.Total > 0 && passed > 0)
                Add(r, "/cpu/load", "CPU Total", SensorType.Load, Math.Clamp((busy - _cpuBefore.Busy) / passed * 100, 0, 100));
            _cpuBefore = (busy, total);
        }

        var info = Text(P("proc/cpuinfo")) ?? "";
        int core = 0;
        foreach (var cpu in Dirs(P("sys/devices/system/cpu"), "cpu*").Where(d => CpuFolder().IsMatch(d)))
            if (Num(cpu + "/cpufreq/scaling_cur_freq") is { } khz)
                Add(r, $"/cpu/clock/{core}", $"Core #{++core}", SensorType.Clock, khz / 1000);
        if (core == 0)
            foreach (Match m in CpuMhz().Matches(info))
                Add(r, $"/cpu/clock/{core}", $"Core #{++core}", SensorType.Clock, Number(m.Groups[1].Value));

        foreach (var chip in chips)
        {
            Values(r, chip, "/cpu" + Path.GetFileName(chip), "temp", SensorType.Temperature, 1000, label => label switch
            {
                "Tctl" => "Core (Tctl)", "Tdie" => "Core (Tdie)", "" => "CPU Package",
                _ when label.StartsWith("Package id") => "CPU Package", _ => label,
            });
            Values(r, chip, "/cpu" + Path.GetFileName(chip), "power", SensorType.Power, 1e6, label => label is "" ? "CPU Package" : label);
        }
        if (!r.Any(x => x.Type == SensorType.Temperature))
            foreach (var zone in Dirs(P("sys/class/thermal"), "thermal_zone*"))
                if (Text(zone + "/type") is { } type && (type.Contains("pkg") || type.Contains("cpu", StringComparison.OrdinalIgnoreCase)))
                    Add(r, "/cpu/" + Path.GetFileName(zone), "CPU Package", SensorType.Temperature, Num(zone + "/temp") / 1000);
        if (!r.Any(x => x.Type == SensorType.Power))
            Add(r, "/cpu/rapl", "CPU Package", SensorType.Power, Rate("rapl", Num(P("sys/class/powercap/intel-rapl:0/energy_uj"))) / 1e6);

        var name = CpuName().Match(info) is { Success: true } hit ? hit.Groups[1].Value.Trim() : "Procesor";
        return new("/cpu", name.Replace("(R)", "").Replace("(TM)", "").Replace("  ", " "), HardwareType.Cpu, r);
    }

    /// <summary>Adds temp1_input, temp2_input… of a chip, named by their label files.</summary>
    private void Values(List<Reading> into, string chip, string id, string kind, SensorType type, double divisor, Func<string, string> name)
    {
        // power is called average on some chips and input on others
        foreach (var file in Files(chip, kind + "*_*").Where(f => ValueFile().IsMatch(f)).DistinctBy(f => Path.GetFileName(f).Split('_')[0]))
        {
            var key = Path.GetFileName(file).Split('_')[0];
            var value = Num(file) / divisor;
            if (type == SensorType.Temperature && value is <= 0 or > 150) continue; // unconnected probes
            Add(into, $"{id}/{key}", name(Text($"{chip}/{key}_label") ?? ""), type, value);
        }
    }

    private Device Chip((string Path, string Name) chip)
    {
        var r = new List<Reading>();
        var id = "/chip/" + System.IO.Path.GetFileName(chip.Path);
        Func<string, string> Named(string fallback)
        {
            int n = 0;
            return label => { n++; return label.Length > 0 ? label : $"{fallback} {n}"; };
        }
        Values(r, chip.Path, id, "fan", SensorType.Fan, 1, Named("Ventilator"));
        Values(r, chip.Path, id, "temp", SensorType.Temperature, 1000, Named("Temperatură"));
        Values(r, chip.Path, id, "in", SensorType.Voltage, 1000, Named("Tensiune"));
        Values(r, chip.Path, id, "power", SensorType.Power, 1e6, Named("Putere"));
        return new(id, chip.Name, HardwareType.SuperIO, r);
    }

    private IEnumerable<Device> Gpus()
    {
        bool nvidia = false;
        foreach (var card in Dirs(P("sys/class/drm"), "card*").Where(d => CardFolder().IsMatch(d)))
        {
            var device = card + "/device";
            var id = "/gpu/" + Path.GetFileName(card);
            var r = new List<Reading>();
            switch (Text(device + "/vendor"))
            {
                case "0x10de": nvidia = true; break;
                case "0x1002":
                    Add(r, id + "/load", "GPU Core", SensorType.Load, Num(device + "/gpu_busy_percent"));
                    Add(r, id + "/memload", "GPU Memory", SensorType.Load, Num(device + "/mem_busy_percent"));
                    Add(r, id + "/used", "GPU Memory Used", SensorType.SmallData, Num(device + "/mem_info_vram_used") / 1048576);
                    Add(r, id + "/total", "GPU Memory Total", SensorType.SmallData, Num(device + "/mem_info_vram_total") / 1048576);
                    GpuChip(r, device, id);
                    yield return new(id, GpuName(card, "AMD"), HardwareType.GpuAmd, r);
                    break;
                case "0x8086":
                    Add(r, id + "/clock", "GPU Core", SensorType.Clock,
                        Num(card + "/gt_act_freq_mhz") ?? Num(device + "/tile0/gt0/freq0/act_freq") ?? Num(card + "/gt_cur_freq_mhz"));
                    GpuChip(r, device, id);
                    yield return new(id, GpuName(card, "Intel"), HardwareType.GpuIntel, r);
                    break;
            }
        }
        if (nvidia && root == "/")
            foreach (var f in _nvidia.Latest())
            {
                var r = new List<Reading>();
                var id = "/nvidia/" + f[0];
                Add(r, id + "/load", "GPU Core", SensorType.Load, Number(f[2]));
                Add(r, id + "/temp", "GPU Core", SensorType.Temperature, Number(f[3]));
                Add(r, id + "/used", "GPU Memory Used", SensorType.SmallData, Number(f[4]));
                Add(r, id + "/total", "GPU Memory Total", SensorType.SmallData, Number(f[5]));
                Add(r, id + "/clock", "GPU Core", SensorType.Clock, Number(f[6]));
                Add(r, id + "/memclock", "GPU Memory", SensorType.Clock, Number(f[7]));
                Add(r, id + "/power", "GPU Package", SensorType.Power, Number(f[8]));
                Add(r, id + "/fan", "GPU Fan", SensorType.Control, Number(f[9]));
                yield return new(id, f[1], HardwareType.GpuNvidia, r);
            }
    }

    private void GpuChip(List<Reading> r, string device, string id)
    {
        foreach (var chip in Dirs(device + "/hwmon"))
        {
            Values(r, chip, id, "temp", SensorType.Temperature, 1000,
                label => label switch { "edge" or "pkg" or "" => "GPU Core", "junction" => "GPU Hot Spot", "mem" or "vram" => "GPU Memory", _ => label });
            Values(r, chip, id, "freq", SensorType.Clock, 1e6, label => label switch { "sclk" or "" => "GPU Core", "mclk" => "GPU Memory", _ => label });
            Values(r, chip, id, "power", SensorType.Power, 1e6, label => label is "PPT" or "" ? "GPU Package" : label);
            Values(r, chip, id, "in", SensorType.Voltage, 1000, label => label is "vddgfx" or "" ? "GPU Core" : label);
            Values(r, chip, id, "fan", SensorType.Fan, 1, _ => "GPU Fan");
            Add(r, id + "/pwm", "GPU Fan", SensorType.Control, Num(chip + "/pwm1") / (Num(chip + "/pwm1_max") ?? 255) * 100);
        }
    }

    /// <summary>The marketing name, from the PCI database that lspci uses.</summary>
    private string GpuName(string card, string maker)
    {
        if (_gpuNames.TryGetValue(card, out var known)) return known;
        var id = Text(card + "/device/device")?.Replace("0x", "");
        var slot = PciSlot().Match(Text(card + "/device/uevent") ?? "").Groups[1].Value;
        var name = $"{maker} {id}";
        if (slot.Length > 0 && Run("lspci", "-s", slot, "-vmm") is { } listing && PciDevice().Match(listing) is { Success: true } m)
        {
            var bracket = Bracket().Match(m.Groups[1].Value);
            name = maker + " " + (bracket.Success ? bracket.Groups[1].Value : m.Groups[1].Value);
        }
        return _gpuNames[card] = name;
    }

    private Device? Memory()
    {
        var info = Text(P("proc/meminfo")) ?? "";
        double? Kb(string key) => Number(Regex.Match(info, $@"^{key}:\s+(\d+)", RegexOptions.Multiline).Groups[1].Value);
        if (Kb("MemTotal") is not { } total || Kb("MemAvailable") is not { } free || total <= 0) return null;
        var r = new List<Reading>();
        Add(r, "/ram/load", "Memory", SensorType.Load, (total - free) / total * 100);
        Add(r, "/ram/used", "Memory Used", SensorType.Data, (total - free) / 1048576);
        Add(r, "/ram/free", "Memory Available", SensorType.Data, free / 1048576);
        return new("/ram", "Total Memory", HardwareType.Memory, r);
    }

    private IEnumerable<Device> Disks()
    {
        var stats = (Text(P("proc/diskstats")) ?? "").Split('\n').Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(f => f.Length >= 13).DistinctBy(f => f[2]).ToDictionary(f => f[2]);
        var space = root == "/" ? UsedSpace() : [];
        foreach (var block in Dirs(P("sys/block")))
        {
            var name = Path.GetFileName(block);
            // Real drives have a device behind them; loops, RAM disks and mapped volumes do not. sr is a CD drive.
            if (!Directory.Exists(block + "/device") || name.StartsWith("sr") || Num(block + "/size") is null or 0) continue;
            var id = "/disk/" + name;
            var r = new List<Reading>();
            if (stats.TryGetValue(name, out var f))
            {
                Add(r, id + "/activity", "Total Activity", SensorType.Load, Rate(id + "t", Number(f[12])) is { } ms ? Math.Min(100, ms / 10) : null);
                Add(r, id + "/read", "Read Rate", SensorType.Throughput, Rate(id + "r", Number(f[5])) * 512);
                Add(r, id + "/write", "Write Rate", SensorType.Throughput, Rate(id + "w", Number(f[9])) * 512);
            }
            if (space.TryGetValue(name, out var s) && s.Total > 0) Add(r, id + "/space", "Used Space", SensorType.Load, s.Used / s.Total * 100);
            foreach (var chip in Dirs(block + "/device", "hwmon*").Concat(Dirs(block + "/device/hwmon")).Where(d => File.Exists(d + "/temp1_input")).Take(1))
                Add(r, id + "/temp", "Temperature", SensorType.Temperature, Num(chip + "/temp1_input") / 1000);
            yield return new(id, Text(block + "/device/model") is { Length: > 0 } model ? model : name, HardwareType.Storage, r);
        }
    }

    /// <summary>Space of the mounted volumes, added up for the drive each one lies on (through LVM and encryption too).</summary>
    private Dictionary<string, (double Used, double Total)> UsedSpace()
    {
        var result = new Dictionary<string, (double Used, double Total)>();
        foreach (var f in (Text("/proc/mounts") ?? "").Split('\n').Select(l => l.Split(' ')).Where(f => f.Length > 2 && f[0].StartsWith("/dev/")).DistinctBy(f => f[0]))
            try
            {
                var volume = new DriveInfo(f[1].Replace("\\040", " "));
                var target = File.ResolveLinkTarget(f[0], true)?.FullName ?? f[0];
                var drives = DrivesUnder(Path.GetFileName(target)).Distinct().ToList();
                if (drives.Count != 1) continue; // a volume spread over several drives says nothing about each
                var old = result.GetValueOrDefault(drives[0]);
                result[drives[0]] = (old.Used + volume.TotalSize - volume.TotalFreeSpace, old.Total + volume.TotalSize);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return result;
    }

    private static IEnumerable<string> DrivesUnder(string volume)
    {
        var slaves = Dirs($"/sys/class/block/{volume}/slaves");
        if (slaves.Length > 0) return slaves.SelectMany(s => DrivesUnder(Path.GetFileName(s)));
        if (!File.Exists($"/sys/class/block/{volume}/partition")) return [volume];
        var real = Directory.ResolveLinkTarget($"/sys/class/block/{volume}", true)?.FullName;
        return real is null ? [] : [Path.GetFileName(Path.GetDirectoryName(real)!)];
    }

    private IEnumerable<Device> Networks()
    {
        foreach (var net in Dirs(P("sys/class/net")))
        {
            if (!Directory.Exists(net + "/device")) continue; // bridges, VPNs and containers repeat the traffic of a real card
            var name = Path.GetFileName(net);
            var id = "/net/" + name;
            var r = new List<Reading>();
            double? down = Num(net + "/statistics/rx_bytes"), up = Num(net + "/statistics/tx_bytes");
            Add(r, id + "/down", "Download Speed", SensorType.Throughput, Rate(id + "d", down));
            Add(r, id + "/up", "Upload Speed", SensorType.Throughput, Rate(id + "u", up));
            Add(r, id + "/downloaded", "Data Downloaded", SensorType.Data, down / 1073741824);
            Add(r, id + "/uploaded", "Data Uploaded", SensorType.Data, up / 1073741824);
            bool wifi = Directory.Exists(net + "/wireless") || Directory.Exists(net + "/phy80211");
            yield return new(id, $"{(wifi ? "Wi-Fi" : "Ethernet")} ({name})", HardwareType.Network, r);
        }
    }

    public override void Dispose() => _nvidia.Dispose();

    [GeneratedRegex(@"/cpu\d+$")] private static partial Regex CpuFolder();
    [GeneratedRegex(@"/card\d+$")] private static partial Regex CardFolder();
    [GeneratedRegex(@"/[a-z]+\d+_(input|average)$")] private static partial Regex ValueFile();
    [GeneratedRegex(@"^cpu MHz\s*:\s*([\d.]+)", RegexOptions.Multiline)] private static partial Regex CpuMhz();
    [GeneratedRegex(@"^(?:model name|Model|Hardware)\s*:\s*(.+)$", RegexOptions.Multiline)] private static partial Regex CpuName();
    [GeneratedRegex(@"PCI_SLOT_NAME=(\S+)")] private static partial Regex PciSlot();
    [GeneratedRegex(@"^Device:\s*(.+)$", RegexOptions.Multiline)] private static partial Regex PciDevice();
    [GeneratedRegex(@"\[([^\]]+)\]")] private static partial Regex Bracket();
}

/// <summary>Orders cpu2 before cpu10.</summary>
public sealed class NaturalOrder : IComparer<string>
{
    public static readonly NaturalOrder Instance = new();
    public int Compare(string? x, string? y) => string.CompareOrdinal(Pad(x), Pad(y));
    private static string Pad(string? s) => Regex.Replace(s ?? "", @"\d+", m => m.Value.PadLeft(6, '0'));
}

/// <summary>Keeps one nvidia-smi running instead of starting it for every reading.</summary>
public sealed class NvidiaSmi : IDisposable
{
    private readonly Dictionary<string, string[]> _latest = [];
    private Process? _process;
    private bool _tried;

    public List<string[]> Latest()
    {
        if (!_tried)
        {
            _tried = true;
            try
            {
                _process = Process.Start(new ProcessStartInfo("nvidia-smi", [
                    "--query-gpu=index,name,utilization.gpu,temperature.gpu,memory.used,memory.total,clocks.gr,clocks.mem,power.draw,fan.speed",
                    "--format=csv,noheader,nounits", "-l", "1"]) { RedirectStandardOutput = true })!;
                _process.OutputDataReceived += (_, e) =>
                {
                    if (e.Data?.Split(", ") is { Length: 10 } fields) lock (_latest) _latest[fields[0]] = fields;
                };
                _process.BeginOutputReadLine();
            }
            catch (System.ComponentModel.Win32Exception) { } // no NVIDIA driver
        }
        lock (_latest) return [.. _latest.Values];
    }

    public void Dispose()
    {
        try { _process?.Kill(); } catch (InvalidOperationException) { }
        _process?.Dispose();
    }
}
