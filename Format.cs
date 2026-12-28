using System.Globalization;
using LibreHardwareMonitor.Hardware;

namespace PcMonitor;

public static class Format
{
    private static readonly CultureInfo Ro = CultureInfo.GetCultureInfo("ro-RO");
    public const string None = "–";

    public static string N(float v, int digits = 0) => v.ToString("N" + digits, Ro);

    /// <param name="celsius">Readings are always kept in °C; only the text follows the chosen unit.</param>
    public static string Temperature(float celsius) =>
        Settings.Current.Fahrenheit ? N(celsius * 9 / 5 + 32) + " °F" : N(celsius) + " °C";

    public static string Rate(float? bytesPerSecond) => bytesPerSecond switch
    {
        null => None,
        >= 1e9f and var v => N(v / 1e9f, 1) + " GB/s",
        >= 1e6f and var v => N(v / 1e6f, 1) + " MB/s",
        var v => N(v.Value / 1e3f) + " KB/s",
    };

    public static string Value(SensorType type, float? value)
    {
        if (value is not { } v) return None;
        return type switch
        {
            SensorType.Temperature => Temperature(v),
            SensorType.Load or SensorType.Control or SensorType.Level or SensorType.Humidity => N(v) + "%",
            SensorType.Fan => v == 0 ? "oprit" : N(v) + " RPM",
            SensorType.Clock => N(v) + " MHz",
            SensorType.Power => N(v, 1) + " W",
            SensorType.Voltage => N(v, 3) + " V",
            SensorType.Current => N(v, 2) + " A",
            SensorType.Data => N(v, 1) + " GB",
            SensorType.SmallData => N(v) + " MB",
            SensorType.Throughput => Rate(v),
            SensorType.Flow => N(v) + " L/h",
            SensorType.Energy => N(v) + " mWh",
            SensorType.Noise => N(v) + " dBA",
            SensorType.TimeSpan => TimeSpan.FromSeconds(v).ToString(@"d\.hh\:mm"),
            _ => N(v, 2),
        };
    }

    public static string TypeName(SensorType type) => type switch
    {
        SensorType.Temperature => "Temperatură", SensorType.Load => "Utilizare", SensorType.Fan => "Ventilator",
        SensorType.Control => "Comandă ventilator", SensorType.Clock => "Frecvență", SensorType.Power => "Putere",
        SensorType.Voltage => "Tensiune", SensorType.Current => "Curent", SensorType.Throughput => "Viteză de transfer",
        SensorType.Data or SensorType.SmallData => "Date", SensorType.Level => "Nivel", _ => type.ToString(),
    };
}
