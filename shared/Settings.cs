using System.IO;
using System.Text.Json;

namespace PcMonitor;

/// <summary>The user's preferences, kept in PcMonitor/setari.json in the user's application data folder.</summary>
public sealed class Settings
{
    public bool Fahrenheit { get; set; }
    /// <summary>"auto" follows Windows; otherwise "light" or "dark".</summary>
    public string Theme { get; set; } = "auto";
    public int IntervalSeconds { get; set; } = 1;
    /// <summary>Temperature from which processor and graphics card are flagged as hot. Always in °C.</summary>
    public int WarmCelsius { get; set; } = 80;
    public bool AnimateFans { get; set; } = true;
    public HashSet<string> HiddenCards { get; set; } = [];

    public HashSet<string> WidgetItems { get; set; } =
        ["cpu.load", "cpu.temp", "gpu.load", "gpu.temp", "ram.load", "ram.used", "fan.cpu", "gpu.fan", "net.down", "net.up"];
    public bool WidgetLarge { get; set; }
    public bool WidgetOnTop { get; set; } = true;
    public int WidgetOpacity { get; set; } = 100;
    public bool MinimizeToWidget { get; set; }
    public bool StartAsWidget { get; set; }
    public double? WidgetLeft { get; set; }
    public double? WidgetTop { get; set; }

    /// <summary>Off until the user allows the app to set fan speeds.</summary>
    public bool FanControl { get; set; }
    /// <summary>Rules by fan output; a fan without one is left to the motherboard. Replaced, never changed, because the sensor thread reads it.</summary>
    public IReadOnlyDictionary<string, FanRule> Fans { get; set; } = new Dictionary<string, FanRule>();

    public static Settings Current { get; private set; } = new();
    /// <summary>False for test images: defaults are used and nothing is written.</summary>
    public static bool Persistent { get; set; } = true;
    public static event Action? Changed;

    /// <summary>Asks for the folder to be made, because without that option .NET answers "" on a system where it is missing.</summary>
    public static string SystemFolder => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create);
    private static string FilePath => Path.Combine(SystemFolder, "PcMonitor", "setari.json");

    public static void Load()
    {
        if (!Persistent || !File.Exists(FilePath)) return;
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
            s.IntervalSeconds = Math.Clamp(s.IntervalSeconds, 1, 60);
            s.WidgetOpacity = Math.Clamp(s.WidgetOpacity, 30, 100);
            s.HiddenCards ??= [];
            s.WidgetItems ??= [];
            s.Fans ??= new Dictionary<string, FanRule>();
            Current = s;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { Log.Write(e); }
    }

    public static void Save(bool notify = true)
    {
        if (notify) Changed?.Invoke();
        if (!Persistent) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write(e); }
    }
}
