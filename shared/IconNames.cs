namespace PcMonitor;

/// <summary>Which picture from the Icons folder stands for what.</summary>
public static class IconNames
{
    public static string For(HardwareType type, string name) => type switch
    {
        HardwareType.Cpu => "cpu",
        HardwareType.GpuAmd or HardwareType.GpuIntel or HardwareType.GpuNvidia or HardwareType.GpuApple => "gpu",
        HardwareType.Memory => "ram",
        HardwareType.Storage => "disc",
        HardwareType.Network => name.Contains("Wi-Fi", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Wireless", StringComparison.OrdinalIgnoreCase) ? "wifi" : "ethernet",
        _ => "placa",
    };

    public static string For(SensorType type, string name) => type switch
    {
        SensorType.Temperature => "s-temperatura",
        SensorType.Load => name.Contains("Space") ? "s-spatiu" : "s-utilizare",
        SensorType.Clock => "s-frecventa",
        SensorType.Power or SensorType.Energy => "s-putere",
        SensorType.Fan or SensorType.Control => "s-ventilator",
        SensorType.Voltage or SensorType.Current => "s-tensiune",
        SensorType.Data or SensorType.SmallData => "s-memorie",
        SensorType.Throughput => name.Contains("Upload") || name.Contains("Write") ? "s-sus" : "s-jos",
        _ => "s-altele",
    };
}
