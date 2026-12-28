using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LibreHardwareMonitor.Hardware;

namespace PcMonitor;

/// <summary>Something the widget can show. Value returns the raw reading; Kind says how to write it.</summary>
public sealed record WidgetItem(string Key, string Label, string Icon, SensorType Kind, Func<IReadOnlyList<Device>, float?> Value);

public sealed record WidgetGroup(string Name, string Icon, WidgetItem[] Items);

public static class WidgetCatalog
{
    private static Device? Cpu(IReadOnlyList<Device> all) => all.FirstOrDefault(d => d.Type == HardwareType.Cpu);
    private static Device? Ram(IReadOnlyList<Device> all) => all.FirstOrDefault(d => d.IsPhysicalMemory);
    private static float? MaxOf(IReadOnlyList<Device> all, HardwareType type, Func<Device, float?> value) =>
        all.Where(d => d.Type == type).Max(value);
    private static IEnumerable<Reading> BoardFans(IReadOnlyList<Device> all) =>
        all.Where(d => !d.IsGpu).SelectMany(d => d.Readings).Where(r => r.Type == SensorType.Fan);

    /// <summary>
    /// One group per graphics card. The main card keeps the plain keys ("gpu.temp"), which the defaults use;
    /// the others carry their id ("gpu.temp@/gpu-amd/0").
    /// </summary>
    private static IEnumerable<WidgetGroup> GpuGroups(IReadOnlyList<Device> all)
    {
        var gpus = Device.Gpus(all);
        if (gpus.Count == 0) return [Group("Placă video", null, "")];
        return gpus.Select((d, i) => Group(
            gpus.Count == 1 ? "Placă video" : d.ShortName + (d.IsIntegratedGpu ? " (integrată)" : ""), d, i == 0 ? "" : "@" + d.Id));

        static WidgetGroup Group(string name, Device? gpu, string suffix)
        {
            WidgetItem Item(string key, string label, string icon, SensorType kind, Func<Device, float?> read) =>
                new(key + suffix, label, icon, kind, a => a.FirstOrDefault(d => d.Id == gpu?.Id) is { } d ? read(d) : null);
            WidgetItem[] items =
            [
                Item("gpu.load", "Utilizare", "s-utilizare", SensorType.Load, d => d.Get(SensorType.Load, "GPU Core", "D3D 3D")),
                Item("gpu.temp", "Temperatură", "s-temperatura", SensorType.Temperature, GpuCard.Temperature),
                Item("gpu.hotspot", "Cel mai cald punct", "s-temperatura", SensorType.Temperature, GpuCard.HotSpot),
                Item("gpu.memtemp", "Temperatură memorie", "s-temperatura", SensorType.Temperature, GpuCard.MemoryTemperature),
                Item("gpu.memory", "Memorie video", "s-memorie", SensorType.Data, GpuCard.MemoryUsed),
                Item("gpu.clock", "Frecvență", "s-frecventa", SensorType.Clock, d => d.Get(SensorType.Clock, "GPU Core")),
                Item("gpu.power", "Consum", "s-putere", SensorType.Power, GpuCard.Power),
                Item("gpu.fan", "Ventilator", "s-ventilator", SensorType.Fan, d => d.Get(SensorType.Fan)),
            ];
            // Only offer what this card can measure (integrated ones have no fan, for example).
            return new(name, "gpu", gpu is null ? items
                : items.Where(i => i.Value([gpu]) is not null || Settings.Current.WidgetItems.Contains(i.Key)).ToArray());
        }
    }

    public static WidgetGroup[] Groups(IReadOnlyList<Device> all) =>
    [
        new("Procesor", "cpu",
        [
            new("cpu.load", "Utilizare", "s-utilizare", SensorType.Load, a => Cpu(a)?.Get(SensorType.Load, "CPU Total")),
            new("cpu.temp", "Temperatură", "s-temperatura", SensorType.Temperature, a => Cpu(a) is { } d ? CpuCard.Temperature(d) : null),
            new("cpu.clock", "Frecvență", "s-frecventa", SensorType.Clock, a => Cpu(a) is { } d ? CpuCard.Clock(d) : null),
            new("cpu.power", "Consum", "s-putere", SensorType.Power, a => Cpu(a) is { } d ? CpuCard.Power(d) : null),
        ]),
        .. GpuGroups(all),
        new("Memorie RAM", "ram",
        [
            new("ram.load", "Utilizare", "s-utilizare", SensorType.Load, a => Ram(a)?.Get(SensorType.Load, "Memory")),
            new("ram.used", "Memorie folosită", "s-memorie", SensorType.Data, a => Ram(a)?.Get(SensorType.Data, "Memory Used")),
        ]),
        new("Ventilatoare", "ventilator",
        [
            new("fan.cpu", "Procesor", "s-ventilator", SensorType.Fan, a => BoardFans(a).FirstOrDefault(r => r.Name.Contains("CPU"))?.Value),
            new("fan.case", "Carcasă (cel mai rapid)", "s-ventilator", SensorType.Fan, a => BoardFans(a).Where(r => !r.Name.Contains("CPU")).Max(r => r.Value)),
        ]),
        new("Discuri", "disc",
        [
            new("disk.load", "Activitate (cel mai ocupat)", "s-utilizare", SensorType.Load, a => MaxOf(a, HardwareType.Storage, d => d.Get(SensorType.Load, "Total Activity"))),
            new("disk.temp", "Temperatură (cel mai cald)", "s-temperatura", SensorType.Temperature, a => MaxOf(a, HardwareType.Storage, StorageCard.Temperature)),
        ]),
        new("Rețea", "wifi",
        [
            new("net.down", "Descărcare", "s-jos", SensorType.Throughput, a => MaxOf(a, HardwareType.Network, d => d.Get(SensorType.Throughput, "Download Speed"))),
            new("net.up", "Încărcare", "s-sus", SensorType.Throughput, a => MaxOf(a, HardwareType.Network, d => d.Get(SensorType.Throughput, "Upload Speed"))),
        ]),
    ];
}

/// <summary>What the widget draws. Also used as the live preview in the preferences.</summary>
public sealed class WidgetView : StackPanel
{
    private readonly List<(WidgetItem Item, TextBlock Text, ProgressBar? Bar)> _values = [];
    private FanIcon? _fan;
    private string _gpus = "";

    public WidgetView() => Rebuild();

    public void Rebuild()
    {
        Children.Clear();
        _values.Clear();
        _fan = null;
        _gpus = GpuIds(MainWindow.Latest);
        bool large = Settings.Current.WidgetLarge;
        Width = large ? 320 : 244;
        double picture = large ? 46 : 34;
        foreach (var group in WidgetCatalog.Groups(MainWindow.Latest))
        {
            var items = group.Items.Where(i => Settings.Current.WidgetItems.Contains(i.Key)).ToList();
            if (items.Count == 0) continue;
            var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5), ToolTip = group.Name };
            FrameworkElement icon = group.Icon == "ventilator" ? _fan = new FanIcon(picture) : Icons.Image(group.Icon, picture);
            icon.Margin = new Thickness(0, 0, 12, 0);
            row.Children.Add(icon);
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(Ui.Label(group.Name, large ? 13 : 11, Ui.Muted));
            var values = new WrapPanel();
            right.Children.Add(values);
            foreach (var item in items)
            {
                var text = Ui.Label(Format.None, large ? 17 : 14, bold: true);
                text.Margin = new Thickness(5, 0, 0, 0);
                values.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal, MinWidth = large ? 122 : 92, ToolTip = group.Name + ": " + item.Label,
                    Children = { Icons.Image(item.Icon, large ? 17 : 14), text },
                });
                ProgressBar? bar = null;
                if (item.Kind == SensorType.Load)
                    right.Children.Add(bar = new ProgressBar { Style = (Style)Application.Current.Resources["ThinBar"], Margin = new Thickness(0, 4, 8, 0) });
                _values.Add((item, text, bar));
            }
            row.Children.Add(right);
            Children.Add(row);
        }
        if (_values.Count == 0) Children.Add(Ui.Label("Alege ce să apară din Preferințe.", color: Ui.Muted));
    }

    private static string GpuIds(IReadOnlyList<Device> all) => string.Join('|', Device.Gpus(all).Select(d => d.Id));

    public void Update(IReadOnlyList<Device> all)
    {
        if (GpuIds(all) != _gpus) Rebuild(); // cards become known only after the first reading
        float? fan = null;
        foreach (var (item, text, bar) in _values)
        {
            var v = item.Value(all);
            if (item.Key.StartsWith("fan.") && v is not null) fan = Math.Max(fan ?? 0, v.Value);
            bool drive = item.Key == "disk.temp";
            float warm = drive ? StorageCard.Warm : Settings.Current.WarmCelsius;
            bool warn = item.Kind == SensorType.Temperature && v >= warm;
            text.Text = Format.Value(item.Kind, v) + (warn ? " ⚠" : "");
            text.Foreground = !warn ? Ui.Text : v >= warm + 10 ? Ui.Critical : Ui.Warning;
            if (bar is not null) bar.Value = v ?? 0;
        }
        _fan?.SetSpeed(fan);
    }
}

/// <summary>The small always-available window. Drag it anywhere; double-click returns to the dashboard.</summary>
public sealed class WidgetWindow : Window
{
    private readonly Border _frame;
    public WidgetView View { get; } = new();
    public UIElement Frame => _frame;

    public WidgetWindow(Action expand, Action preferences)
    {
        Title = "Monitor PC";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = new FontFamily("Segoe UI");

        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(Ui.IconButton("b-preferinte", "Preferințe", preferences, 26));
        buttons.Children.Add(Ui.IconButton("b-extinde", "Deschide panoul mare", expand, 26));
        buttons.Children.Add(Ui.IconButton("b-inchide", "Închide aplicația", Close, 26));
        DockPanel.SetDock(buttons, Dock.Right);
        bar.Children.Add(buttons);
        bar.Children.Add(Ui.Label("Monitor PC", 12, Ui.Muted));
        Content = _frame = new Border
        {
            Background = Ui.Card, BorderBrush = Ui.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 8, 8, 10), Child = new StackPanel { Children = { bar, View } },
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) { expand(); return; }
            if (e.ButtonState != MouseButtonState.Pressed) return;
            DragMove();
            (Settings.Current.WidgetLeft, Settings.Current.WidgetTop) = (Left, Top);
            Settings.Save(notify: false);
        };
        Settings.Changed += ApplySettings;
        Closed += (_, _) => Settings.Changed -= ApplySettings;
        Loaded += (_, _) => Place();
        ApplySettings();
    }

    private void ApplySettings()
    {
        var s = Settings.Current;
        Topmost = s.WidgetOnTop;
        ShowInTaskbar = !s.WidgetOnTop; // otherwise it could end up behind other windows with no way back
        Opacity = s.WidgetOpacity / 100.0;
        View.Rebuild();
    }

    /// <summary>Last position if it is still on a screen, otherwise the bottom right corner.</summary>
    private void Place()
    {
        var area = SystemParameters.WorkArea;
        double left = Settings.Current.WidgetLeft ?? area.Right - ActualWidth - 16;
        double top = Settings.Current.WidgetTop ?? area.Bottom - ActualHeight - 16;
        bool visible = left + ActualWidth / 2 > SystemParameters.VirtualScreenLeft && top >= SystemParameters.VirtualScreenTop
            && left + ActualWidth / 2 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth
            && top + 40 < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight;
        (Left, Top) = visible ? (left, top) : (area.Right - ActualWidth - 16, area.Bottom - ActualHeight - 16);
    }
}
