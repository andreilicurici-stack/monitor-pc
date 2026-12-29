// Checks of the fan control rules, without hardware: dotnet run --project tests
using PcMonitor;

int failed = 0;
void Check(string what, bool ok) { Console.WriteLine((ok ? "ok      " : "FAILED  ") + what); if (!ok) failed++; }

var both = new Dictionary<string, FanRule> { ["cpu"] = new() { Mode = FanRule.Curve, LowTemperature = 40, LowPercent = 30, HighTemperature = 80, HighPercent = 90 }, ["case"] = new() { Percent = 50 } };

{
    var t = new Bench();
    t.Run(5, 60, enabled: false, both);
    Check("nothing is touched while switched off", t.Board.Writes == 0);
    t.Run(5, 60, true, new Dictionary<string, FanRule>());
    Check("nothing is touched without rules", t.Board.Writes == 0);
    t.Run(20, 60, true, both);
    Check("curve gives 60% half way", t.Board.Set["cpu"] == 60);
    Check("fixed speed is set", t.Board.Set["case"] == 50);
    Check("a fan without a rule stays with the board", !t.Board.Set.ContainsKey("free"));
    int writes = t.Board.Writes;
    t.Run(20, 60, true, both);
    Check("an unchanged speed is not written again", t.Board.Writes == writes);
    t.Run(1, 85, true, both);
    Check("one short peak does not reach the top speed", t.Board.Set["cpu"] < 80);
    t.Run(30, 85, true, both);
    Check("lasting heat reaches the top speed", t.Board.Set["cpu"] == 90);
    t.Run(1, 45, true, both);
    Check("it slows down gently", t.Board.Set["cpu"] >= 87);
    t.Run(60, 45, true, both);
    Check("and gets quiet in the end", t.Board.Set["cpu"] is >= 37 and <= 38);
    t.Run(1, 93, true, both);
    Check("too hot: every controlled fan at 100% at once", t.Board.Set["cpu"] == 100 && t.Board.Set["case"] == 100 && t.Fans.Emergency);
    Check("too hot: a free fan is still left alone", !t.Board.Set.ContainsKey("free"));
    t.Run(5, 85, true, both);
    Check("stays at 100% until it has cooled down well", t.Board.Set["case"] == 100);
    t.Run(1, 80, true, both);
    Check("then goes back", t.Board.Set["case"] == 50 && !t.Fans.Emergency);
    t.Run(3, null, true, both);
    Check("a short gap in the readings changes nothing", t.Board.Set["case"] == 50);
    t.Run(4, null, true, both);
    Check("no processor temperature: back to the board", t.Board.Set.Count == 0 && t.Fans.Problem is not null);
    t.Run(20, 60, true, both);
    Check("and on again when it returns", t.Board.Set.Count == 2 && t.Fans.Problem is null);
    t.Run(1, 60, true, new Dictionary<string, FanRule> { ["case"] = both["case"] });
    Check("choosing automatic gives that fan back", !t.Board.Set.ContainsKey("cpu") && t.Board.Set["case"] == 50);
    t.Run(1, 60, false, both);
    Check("switching off gives all back", t.Board.Set.Count == 0);
    t.Run(1, 60, false, both);
    Check("and nothing stays active", !t.Fans.Active);
}
{
    var t = new Bench();
    var slow = new Dictionary<string, FanRule> { ["cpu"] = new() { Percent = 5 }, ["case"] = new() { Percent = 0 }, ["pump"] = new() { Percent = 10 } };
    t.Run(3, 50, true, slow);
    Check("minimum speeds hold", t.Board.Set["cpu"] == 30 && t.Board.Set["case"] == 20 && t.Board.Set["pump"] == 60);
    Check("an unnamed output counts as the processor's", FanController.Minimum("Fan #1") == 30);
}
{
    var t = new Bench();
    var gpu = new Dictionary<string, FanRule> { ["case"] = new() { Mode = FanRule.Curve, Source = FanRule.Gpu } };
    t.Run(10, 50, true, gpu);
    Check("a curve on a missing graphics card leaves the fan with the board", t.Board.Set.Count == 0);
}
{
    var t = new Bench();
    t.Board.LoseWrites = 1;
    t.Run(8, 50, true, new Dictionary<string, FanRule> { ["case"] = new() { Percent = 50 } });
    Check("a lost write is repeated", t.Board.Set.GetValueOrDefault("case") == 50);
    t.Board.LoseWrites = 1;
    t.Run(1, 50, false, both);
    Check("(a release got lost)", t.Board.Set.Count == 1 && t.Fans.Active);
    t.Run(1, 50, false, both);
    Check("a lost release is repeated", t.Board.Set.Count == 0 && !t.Fans.Active);
}
{
    var t = new Bench();
    t.Run(1, 50, true, both);
    t.Fans.Identify("free");
    t.Run(1, 50, true, both, DateTime.UtcNow);
    Check("identify runs the fan at 100%", t.Board.Set["free"] == 100);
    t.Run(1, 50, true, both, DateTime.UtcNow.AddSeconds(7));
    Check("and then lets it go", !t.Board.Set.ContainsKey("free"));
}
{
    var json = System.Text.Json.JsonSerializer.Serialize(new Settings { Fans = both, FanControl = true });
    var back = System.Text.Json.JsonSerializer.Deserialize<Settings>(json)!;
    Check("rules survive saving", back.FanControl && back.Fans["cpu"] == both["cpu"] && back.Fans["case"] == both["case"]);
    Check("settings of older versions still load", !System.Text.Json.JsonSerializer.Deserialize<Settings>("""{"Fahrenheit":true}""")!.FanControl);
}
Console.WriteLine(failed == 0 ? "All passed" : failed + " failed");
return failed;

sealed class Board : IFanOutputs
{
    public readonly Dictionary<string, float> Set = [];
    public int Writes, LoseWrites;
    public IReadOnlyList<FanChannel> Fans => new[] { ("cpu", "CPU Fan"), ("case", "System Fan #1"), ("free", "System Fan #2"), ("pump", "Water Pump") }
        .Select(f => new FanChannel(f.Item1, f.Item2, Set.TryGetValue(f.Item1, out var p) ? p : null, 900)).ToList();
    public void SetFan(string id, float? percent)
    {
        Writes++;
        if (LoseWrites > 0) { LoseWrites--; return; }
        if (percent is { } p) Set[id] = p; else Set.Remove(id);
    }
}

sealed class Bench
{
    public readonly Board Board = new();
    public readonly FanController Fans;
    private DateTime _now = DateTime.UtcNow;
    public Bench() => Fans = new FanController(Board);

    public void Run(int seconds, float? cpu, bool enabled, IReadOnlyDictionary<string, FanRule> rules, DateTime? at = null)
    {
        for (int i = 0; i < seconds; i++)
        {
            _now = at ?? _now.AddSeconds(1);
            Fans.Step([new("/cpu", "CPU", HardwareType.Cpu, [new("t", "CPU Package", SensorType.Temperature, cpu, null, null)])], enabled, rules, _now);
        }
    }
}
