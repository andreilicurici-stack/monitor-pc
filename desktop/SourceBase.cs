using System.Diagnostics;
using System.Globalization;

namespace PcMonitor;

/// <summary>Common parts of the Linux and macOS readers: lowest and highest values, and rates from counters.</summary>
public abstract class SourceBase : ISensorSource
{
    private readonly Dictionary<string, (float Min, float Max)> _range = [];
    private readonly Dictionary<string, (double Value, long Time)> _counters = [];

    public abstract IReadOnlyList<Device> Read();
    public virtual void Dispose() { }

    /// <summary>Adds the reading if there is one; a sensor that does not answer is simply left out.</summary>
    protected void Add(List<Reading> into, string id, string name, SensorType type, double? value)
    {
        if (value is not { } d || !double.IsFinite(d)) return;
        float v = (float)d;
        _range[id] = _range.TryGetValue(id, out var r) ? (Math.Min(r.Min, v), Math.Max(r.Max, v)) : (v, v);
        into.Add(new Reading(id, name, type, v, _range[id].Min, _range[id].Max));
    }

    /// <summary>How fast an ever-growing counter grows, per second. Null the first time.</summary>
    protected double? Rate(string id, double? value)
    {
        if (value is not { } v) return null;
        long now = Stopwatch.GetTimestamp();
        bool known = _counters.TryGetValue(id, out var old);
        _counters[id] = (v, now);
        double seconds = known ? Stopwatch.GetElapsedTime(old.Time, now).TotalSeconds : 0;
        return seconds > 0.05 && v >= old.Value ? (v - old.Value) / seconds : null;
    }

    protected static double? Number(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

    /// <summary>Output of a short command, or null if it is missing or fails.</summary>
    protected static string? Run(string command, params string[] args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(command, args) { RedirectStandardOutput = true, RedirectStandardError = true })!;
            p.ErrorDataReceived += (_, _) => { };
            p.BeginErrorReadLine();
            var output = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(5000)) { p.Kill(); return null; }
            return p.ExitCode == 0 ? output.Result : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { return null; }
    }
}
