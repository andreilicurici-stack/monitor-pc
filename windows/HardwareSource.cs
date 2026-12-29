using Lib = LibreHardwareMonitor.Hardware;

namespace PcMonitor;

/// <summary>Reads the hardware through LibreHardwareMonitor.</summary>
public sealed class HardwareSource : ISensorSource, IFanOutputs
{
    private readonly Lib.Computer _computer;

    public HardwareSource(bool boardOnly = false)
    {
        bool all = !boardOnly;
        _computer = new Lib.Computer
        {
            IsMotherboardEnabled = true, IsCpuEnabled = all, IsGpuEnabled = all, IsMemoryEnabled = all, IsStorageEnabled = all,
            IsNetworkEnabled = all, IsControllerEnabled = all, IsPsuEnabled = all, IsBatteryEnabled = all,
        };
        _computer.Open();
    }

    public IReadOnlyList<Device> Read()
    {
        var devices = new List<Device>();
        // Windows lists a copy of each adapter per network filter, named "<adapter>-<filter>-0000".
        var adapters = _computer.Hardware.Where(h => h.HardwareType == Lib.HardwareType.Network).Select(h => h.Name).ToList();
        foreach (var hw in _computer.Hardware)
            if (hw.HardwareType != Lib.HardwareType.Network || !adapters.Any(a => hw.Name.StartsWith(a + "-", StringComparison.Ordinal)))
                Collect(hw, devices);
        return devices;
    }

    /// <summary>Outputs of the motherboard only: the graphics driver looks after its own fans, and does it well.</summary>
    private IEnumerable<(Lib.ISensor Sensor, Lib.IHardware Chip)> Outputs => _computer.Hardware
        .Where(h => h.HardwareType == Lib.HardwareType.Motherboard).SelectMany(h => h.SubHardware)
        .SelectMany(chip => chip.Sensors.Where(s => s.SensorType == Lib.SensorType.Control && s.Control is not null).Select(s => (s, chip)))
        .OrderBy(x => x.chip.Identifier.ToString()).ThenBy(x => x.s.Index);

    public IReadOnlyList<FanChannel> Fans => Outputs.Select(o =>
    {
        var fans = o.Chip.Sensors.Where(s => s.SensorType == Lib.SensorType.Fan).ToList();
        var fan = fans.FirstOrDefault(s => s.Name == o.Sensor.Name) ?? fans.FirstOrDefault(s => s.Index == o.Sensor.Index);
        return new FanChannel(o.Sensor.Identifier.ToString(), fan?.Name ?? o.Sensor.Name, o.Sensor.Value, fan?.Value);
    }).ToList();

    public void SetFan(string id, float? percent)
    {
        if (Outputs.FirstOrDefault(o => o.Sensor.Identifier.ToString() == id).Sensor?.Control is not { } control) return;
        // The library skips a value it believes to be set already, so repeating one takes a detour.
        if (percent is { } p)
        {
            p = Math.Clamp(p, control.MinSoftwareValue, control.MaxSoftwareValue);
            if (control.ControlMode == Lib.ControlMode.Software && control.SoftwareValue == p) control.SetSoftware(p > 50 ? p - 1 : p + 1);
            control.SetSoftware(p);
        }
        else
        {
            if (control.ControlMode == Lib.ControlMode.Default)
            {
                if (Outputs.First(o => o.Sensor.Identifier.ToString() == id).Sensor.Value is not { } left || Math.Abs(left - control.SoftwareValue) > 1) return; // it worked
                control.SetSoftware(control.SoftwareValue);
            }
            control.SetDefault();
        }
    }

    private static void Collect(Lib.IHardware hw, List<Device> into)
    {
        // One misbehaving device must not stop the others from being read.
        try { hw.Update(); } catch (Exception) { }
        var readings = hw.Sensors
            .OrderBy(s => s.SensorType).ThenBy(s => s.Index)
            .Select(s => new Reading(s.Identifier.ToString(), s.Name, Kind(s.SensorType),
                Clean(hw, s, s.Value), Clean(hw, s, s.Min), Clean(hw, s, s.Max)))
            .ToList();
        into.Add(new Device(hw.Identifier.ToString(), hw.Name.Trim(), Kind(hw.HardwareType), readings));
        foreach (var sub in hw.SubHardware) Collect(sub, into);
    }

    /// <summary>Without driver access the library reports 0 °C, 0 MHz or 0 W for the processor, or NaN: all mean "unknown".</summary>
    private static float? Clean(Lib.IHardware hw, Lib.ISensor s, float? v)
    {
        if (v is not { } x || !float.IsFinite(x)) return null;
        bool zeroIsUnknown = s.SensorType == Lib.SensorType.Temperature
            || (hw.HardwareType == Lib.HardwareType.Cpu && s.SensorType is (Lib.SensorType.Clock or Lib.SensorType.Power));
        return (zeroIsUnknown && x <= 0) || (s.SensorType == Lib.SensorType.Factor && x < 0) ? null : x;
    }

    // The library's lists are longer and may grow; anything unknown to the app is shown without a unit.
    private static SensorType Kind(Lib.SensorType t) => Enum.TryParse<SensorType>(t.ToString(), out var k) ? k : SensorType.Other;
    private static HardwareType Kind(Lib.HardwareType t) => Enum.TryParse<HardwareType>(t.ToString(), out var k) ? k : HardwareType.Other;

    public void Dispose() => _computer.Close();
}
