namespace PcMonitor;

public enum HardwareType { Motherboard, SuperIO, Cpu, Memory, GpuNvidia, GpuAmd, GpuIntel, GpuApple, Storage, Network, Cooler, EmbeddedController, Psu, Battery, Other }

/// <summary>What a sensor measures. The unit of each is in <see cref="Format.Value"/>.</summary>
public enum SensorType
{
    Voltage, Current, Power, Clock, Temperature, Load, Frequency, Fan, Flow, Control, Level, Factor, Data, SmallData,
    Throughput, TimeSpan, Energy, Noise, Humidity, Other,
}
