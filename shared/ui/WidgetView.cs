namespace PcMonitor;

/// <summary>What the widget draws. Also used as the live preview in the preferences.</summary>
public sealed class WidgetView : StackPanel
{
    private readonly List<(WidgetItem Item, TextBlock Text, ProgressBar? Bar)> _values = [];
    private FanIcon? _fan;
    private string _known = "";

    public WidgetView() => Rebuild();

    public void Rebuild()
    {
        Children.Clear();
        _values.Clear();
        _fan = null;
        _known = WidgetCatalog.Signature(MainWindow.Latest);
        bool large = Settings.Current.WidgetLarge;
        Width = large ? 320 : 244;
        double picture = large ? 46 : 34;
        foreach (var group in WidgetCatalog.Groups(MainWindow.Latest))
        {
            var items = group.Items.Where(i => Settings.Current.WidgetItems.Contains(i.Key)).ToList();
            if (items.Count == 0) continue;
            var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
            if (group.Icon == "ventilator") _fan = new FanIcon(picture);
            var icon = Ui.Boxed(group.Icon == "ventilator" ? _fan! : Icons.Image(group.Icon, picture));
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
                var value = new StackPanel
                {
                    Orientation = Orientation.Horizontal, MinWidth = large ? 122 : 92, Children = { Icons.Image(item.Icon, large ? 17 : 14), text },
                };
                Ui.Tip(value, group.Name + ": " + item.Label);
                values.Children.Add(value);
                ProgressBar? bar = null;
                if (item.Kind == SensorType.Load)
                    right.Children.Add(bar = Ui.ThinBar(new Thickness(0, 4, 8, 0)));
                _values.Add((item, text, bar));
            }
            row.Children.Add(right);
            Children.Add(row);
        }
        if (_values.Count == 0) Children.Add(Ui.Label("Alege ce să apară din Preferințe.", color: Ui.Muted));
    }

    public void Update(IReadOnlyList<Device> all)
    {
        if (WidgetCatalog.Signature(all) != _known) Rebuild();
        float? fan = null;
        foreach (var (item, text, bar) in _values)
        {
            var v = item.Value(all);
            if (item.Key.StartsWith("fan.") && v is not null) fan = Math.Max(fan ?? 0, v.Value);
            bool drive = item.Key == "disk.temp";
            float warm = drive ? Metrics.WarmDrive : Settings.Current.WarmCelsius;
            bool warn = item.Kind == SensorType.Temperature && v >= warm;
            text.Text = Format.Value(item.Kind, v) + (warn ? " ⚠" : "");
            text.Foreground = !warn ? Ui.Text : v >= warm + 10 ? Ui.Critical : Ui.Warning;
            if (bar is not null) bar.Value = v ?? 0;
        }
        _fan?.SetSpeed(fan);
    }
}
