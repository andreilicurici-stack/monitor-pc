namespace PcMonitor;

/// <summary>A dashboard panel. It pulls what it needs out of each new snapshot.</summary>
public abstract class CardBase : Border
{
    protected readonly StackPanel Body = new();
    private readonly TextBlock _subtitle = Ui.Label("", 12, Ui.Muted);

    /// <summary>Which of <see cref="PreferencesPage.CardKinds"/> this is.</summary>
    public string Kind { get; }
    /// <summary>What hides this very card in the preferences; same as Kind unless a PC has several of the kind.</summary>
    public string Key { get; protected init; }

    protected CardBase(string kind, string icon, string title, string subtitle)
    {
        Kind = Key = kind;
        Background = Ui.Card;
        BorderBrush = Ui.Border;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(16, 14, 16, 14);
        Margin = new Thickness(6);
        Child = Body;
        _subtitle.Text = subtitle;
        Ui.Tip(_subtitle, subtitle);
        _subtitle.Margin = new Thickness(0, 2, 0, 0);
        var picture = Icons.Image(icon, 52);
        picture.Margin = new Thickness(0, 0, 14, 0);
        Body.Children.Add(new DockPanel
        {
            Margin = new Thickness(0, 0, 0, 12),
            Children = { picture, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Label(title, 15, bold: true), _subtitle } } },
        });
    }

    public abstract void Update(IReadOnlyList<Device> all);

    protected Metric AddMetric(string icon, string name, Func<float, string> format, float? max)
    {
        var m = new Metric(icon, name, format, max);
        Body.Children.Add(m);
        return m;
    }

    protected TextBlock AddRow(string icon, string name)
    {
        var (row, value) = Ui.Row(name, Icons.Image(icon, 16));
        Body.Children.Add(row);
        return value;
    }
}

/// <summary>Name, current value and one minute of history.</summary>
public sealed class Metric : StackPanel
{
    private readonly TextBlock _value = Ui.Label(Format.None, 24, bold: true);
    private readonly TextBlock _status = Ui.Label("", 12);
    private readonly HistoryChart _chart;
    private readonly Func<float, string> _format;

    public Metric(string icon, string name, Func<float, string> format, float? max)
    {
        _format = format;
        Margin = new Thickness(0, 0, 0, 10);
        var picture = Icons.Image(icon, 16);
        picture.Margin = new Thickness(0, 0, 6, 0);
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { picture, Ui.Label(name, 12, Ui.Muted) } });
        var line = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(_status, Dock.Right);
        line.Children.Add(_status);
        line.Children.Add(_value);
        Children.Add(line);
        Children.Add(_chart = new HistoryChart(format, max));
    }

    /// <param name="warm">Value from which the reading is flagged; <paramref name="hot"/> is the serious level.</param>
    public void Set(float? v, float warm = float.MaxValue, float hot = float.MaxValue)
    {
        _value.Text = v is { } x ? _format(x) : "indisponibil";
        _value.FontSize = v is null ? 15 : 24;
        _value.Foreground = v is null ? Ui.Muted : Ui.Text;
        (_status.Text, _status.Foreground) = v >= hot ? ("⚠ Foarte cald", Ui.Critical)
            : v >= warm ? ("▲ Cald", Ui.Warning) : ("", Ui.Muted);
        _chart.Add(v);
    }
}

public sealed class CpuCard : CardBase
{
    private readonly string _id;
    private readonly Metric _load, _temp;
    private readonly TextBlock _clock, _power;

    public CpuCard(Device d) : base("cpu", "cpu", "Procesor", d.Name)
    {
        _id = d.Id;
        _load = AddMetric("s-utilizare", "Utilizare", v => Format.N(v) + "%", 100);
        _temp = AddMetric("s-temperatura", "Temperatură", Format.Temperature, 100);
        _clock = AddRow("s-frecventa", "Frecvență maximă pe nuclee");
        _power = AddRow("s-putere", "Consum");
    }

    public override void Update(IReadOnlyList<Device> all)
    {
        if (all.FirstOrDefault(x => x.Id == _id) is not { } d) return;
        _load.Set(d.Get(SensorType.Load, "CPU Total"));
        _temp.Set(Metrics.CpuTemperature(d), Settings.Current.WarmCelsius, Settings.Current.WarmCelsius + 10);
        Ui.Fill(_clock, SensorType.Clock, Metrics.CpuClock(d));
        Ui.Fill(_power, SensorType.Power, Metrics.CpuPower(d));
    }
}

/// <summary>One graphics card. Rows the card has no sensor for stay hidden.</summary>
public sealed class GpuCard : CardBase
{
    private readonly string _id;
    private readonly Metric _load, _temp;
    private readonly List<(TextBlock Text, Func<Device, string?> Read)> _rows = [];

    public GpuCard(Device d) : base("gpu", "gpu", d.IsIntegratedGpu ? "Placă video integrată" : "Placă video", d.Name)
    {
        _id = d.Id;
        Key = KeyFor(d);
        _load = AddMetric("s-utilizare", "Utilizare", v => Format.N(v) + "%", 100);
        _temp = AddMetric("s-temperatura", "Temperatură", Format.Temperature, 100);
        Row("s-temperatura", "Cel mai cald punct", x => Text(SensorType.Temperature, Metrics.GpuHotSpot(x)));
        Row("s-temperatura", "Temperatură memorie", x => Text(SensorType.Temperature, Metrics.GpuMemoryTemperature(x)));
        Row("s-temperatura", "Temperatură SoC", x => Text(SensorType.Temperature, x.Get(SensorType.Temperature, "GPU SoC", "GPU VR SoC")));
        Row("s-memorie", "Memorie video", Metrics.GpuMemoryText);
        Row("s-frecventa", "Frecvență nucleu", x => Text(SensorType.Clock, x.Get(SensorType.Clock, "GPU Core")));
        Row("s-frecventa", "Frecvență memorie", x => Text(SensorType.Clock, x.Get(SensorType.Clock, "GPU Memory")));
        Row("s-putere", d.IsIntegratedGpu ? "Consum (raportat de driver)" : "Consum", x => Text(SensorType.Power, Metrics.GpuPower(x)));
        Row("s-tensiune", "Tensiune nucleu", x => Text(SensorType.Voltage, x.Get(SensorType.Voltage, "GPU Core")));
        Row("s-ventilator", "Ventilator", Metrics.GpuFanText);
    }

    public static string KeyFor(Device d) => "gpu:" + d.Id;

    private void Row(string icon, string name, Func<Device, string?> read) => _rows.Add((AddRow(icon, name), read));

    public override void Update(IReadOnlyList<Device> all)
    {
        if (all.FirstOrDefault(x => x.Id == _id) is not { } d) return;
        _load.Set(d.Get(SensorType.Load, "GPU Core", "D3D 3D"));
        var temperature = Metrics.GpuTemperature(d);
        if (temperature is not null) Ui.Show(_temp, true);
        else if (!d.Readings.Any(r => r.Type == SensorType.Temperature && r.Name is ("GPU Core" or "GPU Hot Spot"))) Ui.Show(_temp, false);
        _temp.Set(temperature, Settings.Current.WarmCelsius, Settings.Current.WarmCelsius + 10);
        foreach (var (text, read) in _rows)
        {
            var value = read(d);
            text.Text = value ?? Format.None;
            Ui.Show(text.Parent, value is not null);
        }
    }

    private static string? Text(SensorType type, float? v) => v is null ? null : Format.Value(type, v);
}

public sealed class MemoryCard : CardBase
{
    private readonly string _id;
    private readonly Metric _load;
    private readonly TextBlock _used, _free;

    public MemoryCard(Device d) : base("ram", "ram", "Memorie RAM", Total(d) is { } t ? $"{Format.N(t)} GB utilizabili" : d.Name)
    {
        _id = d.Id;
        _load = AddMetric("s-utilizare", "Utilizare", v => Format.N(v) + "%", 100);
        _used = AddRow("s-memorie", "Folosită");
        _free = AddRow("s-memorie", "Disponibilă");
    }

    private static float? Total(Device d) => d.Get(SensorType.Data, "Memory Used") + d.Get(SensorType.Data, "Memory Available");

    public override void Update(IReadOnlyList<Device> all)
    {
        if (all.FirstOrDefault(x => x.Id == _id) is not { } d) return;
        _load.Set(d.Get(SensorType.Load, "Memory"));
        _used.Text = Format.Value(SensorType.Data, d.Get(SensorType.Data, "Memory Used"));
        _free.Text = Format.Value(SensorType.Data, d.Get(SensorType.Data, "Memory Available"));
    }
}

public sealed class StorageCard : CardBase
{
    private readonly string _id;
    private readonly Metric _activity;
    private readonly TextBlock _temp, _space, _read, _write;

    public StorageCard(Device d) : base("disc", "disc", "Disc", d.Name)
    {
        _id = d.Id;
        _activity = AddMetric("s-utilizare", "Activitate", v => Format.N(v) + "%", 100);
        _temp = AddRow("s-temperatura", "Temperatură");
        _space = AddRow("s-spatiu", "Spațiu ocupat");
        _read = AddRow("s-jos", "Citire");
        _write = AddRow("s-sus", "Scriere");
    }

    public override void Update(IReadOnlyList<Device> all)
    {
        if (all.FirstOrDefault(x => x.Id == _id) is not { } d) return;
        _activity.Set(d.Get(SensorType.Load, "Total Activity"));
        var t = Metrics.DriveTemperature(d);
        Ui.Fill(_temp, SensorType.Temperature, t);
        _temp.Text += t >= Metrics.WarmDrive + 10 ? "  ⚠ Foarte cald" : t >= Metrics.WarmDrive ? "  ▲ Cald" : "";
        Ui.Fill(_space, SensorType.Load, d.Get(SensorType.Load, "Used Space"));
        _read.Text = Format.Rate(d.Get(SensorType.Throughput, "Read Rate"));
        _write.Text = Format.Rate(d.Get(SensorType.Throughput, "Write Rate"));
    }
}

public sealed class NetworkCard : CardBase
{
    private readonly string _id;
    private readonly Metric _down, _up;

    public NetworkCard(Device d) : base("net", IconNames.For(d.Type, d.Name), "Rețea", d.Name)
    {
        _id = d.Id;
        _down = AddMetric("s-jos", "Descărcare", v => Format.Rate(v), null);
        _up = AddMetric("s-sus", "Încărcare", v => Format.Rate(v), null);
    }

    public override void Update(IReadOnlyList<Device> all)
    {
        if (all.FirstOrDefault(x => x.Id == _id) is not { } d) return;
        _down.Set(d.Get(SensorType.Throughput, "Download Speed"));
        _up.Set(d.Get(SensorType.Throughput, "Upload Speed"));
    }
}

/// <summary>Every fan in the PC, whichever device reports it.</summary>
public sealed class FansCard : CardBase
{
    private readonly Dictionary<string, (TextBlock Text, FanIcon Icon)> _rows = [];
    private readonly TextBlock _note = Ui.Label("", 12, Ui.Muted);

    public FansCard(string motherboard) : base("fan", "placa", "Ventilatoare", "Placă de bază: " + motherboard)
    {
        _note.TextWrapping = TextWrapping.Wrap;
        _note.Margin = new Thickness(0, 6, 0, 0);
        Body.Children.Add(_note);
    }

    public override void Update(IReadOnlyList<Device> all)
    {
        int silent = 0, total = 0;
        foreach (var d in all)
            foreach (var r in d.Readings.Where(r => r.Type == SensorType.Fan))
            {
                total++;
                // Unused headers on the board read 0 forever; a GPU fan at 0 is just resting.
                if (!_rows.TryGetValue(r.Id, out var shown))
                {
                    if (!d.IsGpu && r.Value is null or 0) { silent++; continue; }
                    var icon = new FanIcon(34);
                    var (row, v) = Ui.Row(d.IsGpu ? $"{r.Name} ({d.Name})" : r.Name, icon);
                    Body.Children.Insert(Body.Children.Count - 1, row);
                    _rows[r.Id] = shown = (v, icon);
                }
                shown.Text.Text = Format.Value(SensorType.Fan, r.Value);
                shown.Icon.SetSpeed(r.Value);
            }
        _note.Text = total == 0 ? "Niciun senzor de ventilator nu a fost găsit."
            : silent == 1 ? "1 conector fără semnal (0 RPM)." : silent > 1 ? $"{silent} conectori fără semnal (0 RPM)." : "";
    }
}
