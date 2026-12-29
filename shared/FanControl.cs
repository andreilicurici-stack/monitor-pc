namespace PcMonitor;

/// <summary>A fan output of the motherboard. Percent is null while the board itself decides.</summary>
public sealed record FanChannel(string Id, string Name, float? Percent, float? Rpm);

/// <summary>Implemented by sources that can also set fan speeds.</summary>
public interface IFanOutputs
{
    IReadOnlyList<FanChannel> Fans { get; }
    /// <param name="percent">Null gives the fan back to the motherboard.</param>
    void SetFan(string id, float? percent);
}

/// <summary>What the user wants from one fan. Temperatures are in °C.</summary>
public sealed record FanRule
{
    public const string Fixed = "fixed", Curve = "curve", Cpu = "cpu", Gpu = "gpu", Hottest = "max";

    public string Mode { get; init; } = Fixed;
    public int Percent { get; init; } = 60;
    public string Source { get; init; } = Cpu;
    /// <summary>Up to LowTemperature the fan runs at LowPercent, from HighTemperature on at HighPercent, in between in proportion.</summary>
    public int LowTemperature { get; init; } = 45;
    public int LowPercent { get; init; } = 35;
    public int HighTemperature { get; init; } = 75;
    public int HighPercent { get; init; } = 100;

    public float At(float temperature)
    {
        if (temperature <= LowTemperature) return LowPercent;
        if (temperature >= HighTemperature) return HighPercent;
        return LowPercent + (HighPercent - LowPercent) * (temperature - LowTemperature) / (HighTemperature - LowTemperature);
    }
}

/// <summary>
/// Applies the rules after every reading. Whenever something is not as expected it gives the fans back to the motherboard,
/// and when a chip gets too hot it runs every fan it controls at full speed.
/// </summary>
public sealed class FanController(IFanOutputs outputs)
{
    public const float CpuLimit = 92, GpuLimit = 100, Cooled = 10;
    private const double BlindSeconds = 5, SmoothingSeconds = 4, FallPerSecond = 2, IdentifySeconds = 6;

    private sealed class State { public float? Set; public int Differs; public bool ReleaseAgain; }

    private readonly Dictionary<string, State> _states = [];
    private readonly Dictionary<string, (float Value, DateTime Time)> _smooth = [];
    private DateTime? _last, _blindSince;
    private (string Id, DateTime Until)? _identify;

    /// <summary>True while at least one fan is taken over.</summary>
    public bool Active => _states.Values.Any(s => s.Set is not null || s.ReleaseAgain);
    public bool Emergency { get; private set; }
    /// <summary>Why nothing is controlled although it should be, or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>The speed the app has set, or null if the motherboard decides.</summary>
    public float? SetSpeed(string id) => _states.GetValueOrDefault(id)?.Set;
    /// <summary>True if the fan has kept another speed than the one set: something else controls it too.</summary>
    public bool Overruled(string id) => _states.GetValueOrDefault(id)?.Differs >= 5;

    /// <summary>A slower fan could stall, and the processor cooler must never stop. Unnamed outputs may be the processor's.</summary>
    public static int Minimum(string name)
    {
        bool Has(string part) => name.Contains(part, StringComparison.OrdinalIgnoreCase);
        return Has("pump") ? 60 : Has("system") || Has("chassis") ? 20 : 30;
    }

    /// <summary>Runs one fan at full speed for a few seconds, so that the user can tell which one it is.</summary>
    public void Identify(string id) => _identify = (id, DateTime.UtcNow.AddSeconds(IdentifySeconds));

    public void Step(IReadOnlyList<Device> devices, bool enabled, IReadOnlyDictionary<string, FanRule> rules, DateTime now)
    {
        double passed = Math.Clamp((now - (_last ?? now)).TotalSeconds, 0, 10);
        _last = now;
        if (_identify?.Until < now) _identify = null;
        float? cpu = devices.Where(d => d.Type == HardwareType.Cpu).Max(Metrics.CpuTemperature);
        float? gpu = devices.Where(d => d.IsGpu && !d.IsIntegratedGpu).Max(Metrics.GpuTemperature);

        // Nothing is touched unless the processor can be watched.
        _blindSince = cpu is null ? _blindSince ?? now : null;
        bool blind = _blindSince is { } since && (!Active || (now - since).TotalSeconds >= BlindSeconds);
        Problem = enabled && blind ? "Temperatura procesorului nu poate fi citită, așa că ventilatoarele rămân în grija plăcii de bază." : null;
        if (!enabled || blind) { ReleaseAll(); return; }

        Emergency = cpu >= CpuLimit || gpu >= GpuLimit || (Emergency && (cpu > CpuLimit - Cooled || gpu > GpuLimit - Cooled));
        float? cpuCalm = Smooth("cpu", cpu, now, passed), gpuCalm = Smooth("gpu", gpu, now, passed);

        foreach (var fan in outputs.Fans)
        {
            if (!_states.TryGetValue(fan.Id, out var state)) _states[fan.Id] = state = new State();
            bool identify = _identify?.Id == fan.Id;
            float? wanted = null;
            if (rules.TryGetValue(fan.Id, out var rule))
                wanted = rule.Mode == FanRule.Fixed ? rule.Percent : rule.Source switch
                {
                    FanRule.Gpu => gpuCalm,
                    FanRule.Hottest => Max(cpuCalm, gpuCalm),
                    _ => cpuCalm,
                } is { } t ? rule.At(t) : null;
            if (identify || (wanted is not null && Emergency)) wanted = 100;
            if (wanted is not { } speed) { Release(fan.Id, state); continue; }

            speed = Math.Clamp(speed, Minimum(fan.Name), 100);
            // Faster at once, slower gently: otherwise the noise would go up and down with every small task.
            if (state.Set is { } old && speed < old && !(rule?.Mode == FanRule.Fixed)) speed = Math.Max(speed, old - (float)(FallPerSecond * passed));
            state.Differs = state.Set is { } set && fan.Percent is var real && (real is null || Math.Abs(real.Value - set) > 6) ? state.Differs + 1 : 0;
            speed = MathF.Round(speed);
            // The chip is shared with other programs and a write can get lost while one of them uses it, so it is repeated once.
            if (state.Set == speed && state.Differs != 3) continue;
            outputs.SetFan(fan.Id, speed);
            state.Set = speed;
        }
    }

    public void ReleaseAll()
    {
        Emergency = false;
        _smooth.Clear();
        List<Exception> failed = [];
        foreach (var (id, state) in _states)
            try { Release(id, state); }
            catch (Exception e) { failed.Add(e); } // the others must still be given back
        if (failed.Count > 0) throw new AggregateException(failed);
    }

    private void Release(string id, State state)
    {
        if (state.Set is null && !state.ReleaseAgain) return;
        outputs.SetFan(id, null);
        // Once more after the next reading, for the same reason as above.
        (state.ReleaseAgain, state.Set, state.Differs) = (state.Set is not null, null, 0);
    }

    private static float? Max(float? a, float? b) => a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);

    /// <summary>Processor temperatures jump by ten degrees within a second; fans should follow the trend.</summary>
    private float? Smooth(string key, float? value, DateTime now, double passed)
    {
        if (value is not { } v)
        {
            if (_smooth.TryGetValue(key, out var kept) && (now - kept.Time).TotalSeconds < BlindSeconds) return kept.Value;
            _smooth.Remove(key);
            return null;
        }
        float smooth = _smooth.TryGetValue(key, out var old) ? old.Value + (v - old.Value) * (float)(1 - Math.Exp(-passed / SmoothingSeconds)) : v;
        _smooth[key] = (smooth, now);
        return smooth;
    }
}
