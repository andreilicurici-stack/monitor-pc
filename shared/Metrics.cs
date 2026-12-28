namespace PcMonitor;

/// <summary>Picks the reading that best answers a question, whatever a maker calls it.</summary>
public static class Metrics
{
    public static float? CpuTemperature(Device d) =>
        d.Get(SensorType.Temperature, "Core (Tctl/Tdie)", "Core (Tdie)", "Core (Tctl)", "CPU Package", "Core Max", "Core Average")
        ?? d.Get(SensorType.Temperature);
    public static float? CpuClock(Device d) => d.Readings
        .Where(r => r.Type == SensorType.Clock && r.Name.Contains("Core") && !r.Name.Contains("Effective")).Max(r => r.Value);
    public static float? CpuPower(Device d) => d.Get(SensorType.Power, "CPU Package", "Package") ?? d.Get(SensorType.Power);

    public static float? GpuTemperature(Device d) => d.Get(SensorType.Temperature, "GPU Core", "GPU Hot Spot");
    public static float? GpuHotSpot(Device d) => d.Get(SensorType.Temperature, "GPU Hot Spot");
    public static float? GpuMemoryTemperature(Device d) => d.Get(SensorType.Temperature, "GPU Memory", "GPU Memory Junction");
    /// <summary>In GB.</summary>
    public static float? GpuMemoryUsed(Device d) => d.Get(SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used") / 1024;
    public static float? GpuPower(Device d) => d.Get(SensorType.Power, "GPU Package", "GPU Power") ?? d.Get(SensorType.Power);

    public static string? GpuMemoryText(Device d)
    {
        var total = d.Get(SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total");
        if (GpuMemoryUsed(d) is not { } used) return null;
        return total is { } t and > 0 ? $"{Format.N(used, 1)} din {Format.N(t / 1024, 1)} GB ({Format.N(used * 1024 / t * 100)}%)" : Format.Value(SensorType.Data, used);
    }

    public static string? GpuFanText(Device d)
    {
        // NVIDIA on Linux only tells the percentage.
        if (d.Get(SensorType.Fan) is not { } rpm) return d.Get(SensorType.Control) is { } only ? Format.Value(SensorType.Control, only) : null;
        var text = Format.Value(SensorType.Fan, rpm);
        return rpm > 0 && d.Get(SensorType.Control) is { } percent ? $"{text} ({Format.N(percent)}%)" : text;
    }

    /// <summary>Drives are uncomfortable well below the temperatures a processor runs at.</summary>
    public const float WarmDrive = 60;
    public static float? DriveTemperature(Device d) =>
        d.Get(SensorType.Temperature, "Temperature", "Composite Temperature") ?? d.Get(SensorType.Temperature);
}
