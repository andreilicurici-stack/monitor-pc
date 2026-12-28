namespace PcMonitor;

/// <summary>Something the widget can show. Value returns the raw reading; Kind says how to write it.</summary>
public sealed record WidgetItem(string Key, string Label, string Icon, SensorType Kind, Func<IReadOnlyList<Device>, float?> Value);

public sealed record WidgetGroup(string Name, string Icon, WidgetItem[] Items);

public static class WidgetCatalog
{
    private static Device? Cpu(IReadOnlyList<Device> all) => all.FirstOrDefault(d => d.Type == HardwareType.Cpu);
    private static Device? Ram(IReadOnlyList<Device> all) => all.FirstOrDefault(d => d.IsPhysicalMemory);
    private static float? MaxOf(IReadOnlyList<Device> all, HardwareType type, Func<Device, float?> value) =>
        all.Where(d => d.Type == type).Max(value);
    /// <summary>Changes when the groups have to be made again: devices become known only after the first reading.</summary>
    public static string Signature(IReadOnlyList<Device> all) => string.Join('|', Device.Gpus(all).Select(d => d.Id)) + HasUnnamedFans(all);

    /// <summary>Linux and macOS often only number the fans, so which one cools the processor is unknown.</summary>
    private static bool HasUnnamedFans(IReadOnlyList<Device> all) => BoardFans(all).Any() && !BoardFans(all).Any(r => r.Name.Contains("CPU"));

    private static IEnumerable<Reading> BoardFans(IReadOnlyList<Device> all) =>
        all.Where(d => !d.IsGpu).SelectMany(d => d.Readings).Where(r => r.Type == SensorType.Fan);

    /// <summary>
    /// One group per graphics card. The main card keeps the plain keys ("gpu.temp"), which the defaults use;
    /// the others carry their id ("gpu.temp@/gpu-amd/0").
    /// </summary>
    private static IEnumerable<WidgetGroup> GpuGroups(IReadOnlyList<Device> all)
    {
        var gpus = Device.Gpus(all);
        if (gpus.Count == 0) return [Group("Placă video", null, "")];
        return gpus.Select((d, i) => Group(
            gpus.Count == 1 ? "Placă video" : d.ShortName + (d.IsIntegratedGpu ? " (integrată)" : ""), d, i == 0 ? "" : "@" + d.Id));

        static WidgetGroup Group(string name, Device? gpu, string suffix)
        {
            WidgetItem Item(string key, string label, string icon, SensorType kind, Func<Device, float?> read) =>
                new(key + suffix, label, icon, kind, a => a.FirstOrDefault(d => d.Id == gpu?.Id) is { } d ? read(d) : null);
            WidgetItem[] items =
            [
                Item("gpu.load", "Utilizare", "s-utilizare", SensorType.Load, d => d.Get(SensorType.Load, "GPU Core", "D3D 3D")),
                Item("gpu.temp", "Temperatură", "s-temperatura", SensorType.Temperature, Metrics.GpuTemperature),
                Item("gpu.hotspot", "Cel mai cald punct", "s-temperatura", SensorType.Temperature, Metrics.GpuHotSpot),
                Item("gpu.memtemp", "Temperatură memorie", "s-temperatura", SensorType.Temperature, Metrics.GpuMemoryTemperature),
                Item("gpu.memory", "Memorie video", "s-memorie", SensorType.Data, Metrics.GpuMemoryUsed),
                Item("gpu.clock", "Frecvență", "s-frecventa", SensorType.Clock, d => d.Get(SensorType.Clock, "GPU Core")),
                Item("gpu.power", "Consum", "s-putere", SensorType.Power, Metrics.GpuPower),
                Item("gpu.fan", "Ventilator", "s-ventilator", SensorType.Fan, d => d.Get(SensorType.Fan)),
            ];
            // Only offer what this card can measure (integrated ones have no fan, for example).
            return new(name, "gpu", gpu is null ? items
                : items.Where(i => i.Value([gpu]) is not null || Settings.Current.WidgetItems.Contains(i.Key)).ToArray());
        }
    }

    public static WidgetGroup[] Groups(IReadOnlyList<Device> all) =>
    [
        new("Procesor", "cpu",
        [
            new("cpu.load", "Utilizare", "s-utilizare", SensorType.Load, a => Cpu(a)?.Get(SensorType.Load, "CPU Total")),
            new("cpu.temp", "Temperatură", "s-temperatura", SensorType.Temperature, a => Cpu(a) is { } d ? Metrics.CpuTemperature(d) : null),
            new("cpu.clock", "Frecvență", "s-frecventa", SensorType.Clock, a => Cpu(a) is { } d ? Metrics.CpuClock(d) : null),
            new("cpu.power", "Consum", "s-putere", SensorType.Power, a => Cpu(a) is { } d ? Metrics.CpuPower(d) : null),
        ]),
        .. GpuGroups(all),
        new("Memorie RAM", "ram",
        [
            new("ram.load", "Utilizare", "s-utilizare", SensorType.Load, a => Ram(a)?.Get(SensorType.Load, "Memory")),
            new("ram.used", "Memorie folosită", "s-memorie", SensorType.Data, a => Ram(a)?.Get(SensorType.Data, "Memory Used")),
        ]),
        new("Ventilatoare", "ventilator", HasUnnamedFans(all)
            ? [new("fan.cpu", "Cel mai rapid", "s-ventilator", SensorType.Fan, a => BoardFans(a).Max(r => r.Value))]
            :
            [
                new("fan.cpu", "Procesor", "s-ventilator", SensorType.Fan, a => BoardFans(a).FirstOrDefault(r => r.Name.Contains("CPU"))?.Value),
                new("fan.case", "Carcasă (cel mai rapid)", "s-ventilator", SensorType.Fan, a => BoardFans(a).Where(r => !r.Name.Contains("CPU")).Max(r => r.Value)),
            ]),
        new("Discuri", "disc",
        [
            new("disk.load", "Activitate (cel mai ocupat)", "s-utilizare", SensorType.Load, a => MaxOf(a, HardwareType.Storage, d => d.Get(SensorType.Load, "Total Activity"))),
            new("disk.temp", "Temperatură (cel mai cald)", "s-temperatura", SensorType.Temperature, a => MaxOf(a, HardwareType.Storage, Metrics.DriveTemperature)),
        ]),
        new("Rețea", "wifi",
        [
            new("net.down", "Descărcare", "s-jos", SensorType.Throughput, a => MaxOf(a, HardwareType.Network, d => d.Get(SensorType.Throughput, "Download Speed"))),
            new("net.up", "Încărcare", "s-sus", SensorType.Throughput, a => MaxOf(a, HardwareType.Network, d => d.Get(SensorType.Throughput, "Upload Speed"))),
        ]),
    ];
}
