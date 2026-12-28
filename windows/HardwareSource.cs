using Lib = LibreHardwareMonitor.Hardware;

namespace PcMonitor;

/// <summary>Reads the hardware through LibreHardwareMonitor.</summary>
public sealed class HardwareSource : ISensorSource
{
    private readonly Lib.Computer _computer = new()
    {
        IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true, IsMotherboardEnabled = true,
        IsStorageEnabled = true, IsNetworkEnabled = true, IsControllerEnabled = true, IsPsuEnabled = true,
        IsBatteryEnabled = true,
    };

    public HardwareSource() => _computer.Open();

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
