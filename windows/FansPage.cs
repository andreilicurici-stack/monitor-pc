using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace PcMonitor;

/// <summary>Fan control: the main switch and one panel for each fan connected to the motherboard.</summary>
public sealed class FansPage : StackPanel
{
    private sealed record Status(IReadOnlyList<FanChannel> Fans, IReadOnlyDictionary<string, (float? Set, bool Overruled)> Set, bool Emergency, string? Problem);

    private const string Auto = "auto";
    private static readonly string[] Rivals = ["GCC", "EasyTuneEngineService", "FanControl", "ArmouryCrate.UserSessionHelper", "SpeedFan"];

    /// <summary>Raised with the id of the fan that should run fast for a moment.</summary>
    public event Action<string>? IdentifyRequested;

    private volatile Status? _status;
    private readonly Dictionary<string, FanPanel> _panels = [];
    private readonly StackPanel _list = new();
    private readonly TextBlock _message = Wrapped("", Ui.Text);
    private readonly Border _banner;
    private readonly TextBlock _note = Wrapped("", Ui.Muted);
    private readonly CheckBox _switch;
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private DateTime _rivalsChecked;
    private string? _rival;

    public FansPage()
    {
        Margin = new Thickness(16, 12, 16, 16);
        MaxWidth = 900;
        _save.Tick += (_, _) => { _save.Stop(); Settings.Save(notify: false); };
        _switch = Ui.CheckBox("Permite aplicației să controleze ventilatoarele", Settings.Current.FanControl, on =>
        {
            Settings.Current.FanControl = on;
            Settings.Save(notify: false);
            Refresh();
        });
        Children.Add(Panel(
            Ui.Label("Control ventilatoare", 16, bold: true),
            _switch,
            Wrapped("Fiecare ventilator rămâne pe Automat (reglat de placa de bază) până îi alegi altceva. La închiderea aplicației, toate revin pe Automat. " +
                $"Dacă procesorul ajunge la {FanController.CpuLimit:0}\u00A0°\u2060C, ventilatoarele controlate merg la viteză maximă.", Ui.Muted)));
        Children.Add(_banner = Panel(_message));
        _banner.Background = Ui.Raised;
        _banner.Visibility = Visibility.Collapsed;
        Children.Add(_list);
        Children.Add(_note);
    }

    /// <summary>Called on the sensor thread; the page shows it at its next refresh.</summary>
    public void Report(IFanOutputs? outputs, FanController controller, string? failure)
    {
        var fans = outputs?.Fans ?? [];
        _status = new Status(fans, fans.ToDictionary(f => f.Id, f => (controller.SetSpeed(f.Id), controller.Overruled(f.Id))),
            controller.Emergency, failure ?? controller.Problem);
    }

    public void Refresh()
    {
        if (!IsVisible || _status is not { } s) return;
        bool on = Settings.Current.FanControl;
        if (_switch.IsChecked != on) _switch.IsChecked = on; // switched off by itself after an error
        int hidden = 0;
        foreach (var fan in s.Fans)
        {
            if (!_panels.TryGetValue(fan.Id, out var panel))
            {
                // A connector that never turned anything has no fan.
                if (fan.Rpm is not > 0 && !Settings.Current.Fans.ContainsKey(fan.Id)) { hidden++; continue; }
                _panels[fan.Id] = panel = new FanPanel(fan, Changed, () => IdentifyRequested?.Invoke(fan.Id));
                _list.Children.Add(panel);
            }
            panel.IsEnabled = on;
            panel.Opacity = on ? 1 : .55;
            panel.Update(fan, s.Set[fan.Id].Set, s.Set[fan.Id].Overruled);
        }
        _switch.IsEnabled = s.Fans.Count > 0;
        _note.Text = s.Fans.Count == 0
            ? "Nu am găsit ventilatoare care pot fi controlate. Este nevoie de drepturi de administrator, de driverul PawnIO și de o placă de bază cunoscută."
            : (hidden == 0 ? "" : hidden == 1 ? "Un conector fără ventilator nu este arătat. " : $"{hidden} conectori fără ventilator nu sunt arătați. ")
              + "Ventilatoarele plăcilor video rămân în grija driverului lor.";
        var message = s.Emergency ? "Temperatură prea mare: ventilatoarele controlate merg la viteză maximă."
            : s.Problem ?? (on && Rival() is { } rival ? $"Rulează și {rival}, care poate regla aceleași ventilatoare. Folosește un singur program pentru ele." : null);
        _message.Text = message ?? "";
        _banner.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private string? Rival()
    {
        if (DateTime.UtcNow - _rivalsChecked < TimeSpan.FromSeconds(30)) return _rival;
        _rivalsChecked = DateTime.UtcNow;
        _rival = Rivals.FirstOrDefault(name =>
        {
            var found = System.Diagnostics.Process.GetProcessesByName(name);
            foreach (var p in found) p.Dispose();
            return found.Length > 0;
        }) switch { null => null, "GCC" or "EasyTuneEngineService" => "Gigabyte Control Center", "ArmouryCrate.UserSessionHelper" => "Armoury Crate", var other => other };
        return _rival;
    }

    private void Changed(string id, FanRule? rule)
    {
        var rules = new Dictionary<string, FanRule>(Settings.Current.Fans);
        if (rule is null) rules.Remove(id); else rules[id] = rule;
        Settings.Current.Fans = rules;
        _save.Stop();
        _save.Start(); // sliders send many values while they move
    }

    private static Border Panel(params UIElement[] content)
    {
        var body = new StackPanel();
        foreach (var c in content) body.Children.Add(c);
        return new Border
        {
            Background = Ui.Card, BorderBrush = Ui.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16, 14, 16, 14), Margin = new Thickness(0, 0, 0, 12), Child = body,
        };
    }

    private static TextBlock Wrapped(string text, Brush color)
    {
        var label = Ui.Label(text, 12, color);
        label.TextWrapping = TextWrapping.Wrap;
        label.Margin = new Thickness(0, 4, 0, 0);
        return label;
    }

    /// <summary>One fan: what it does now and how it should be driven.</summary>
    private sealed class FanPanel : Border
    {
        private readonly FanIcon _icon = new(44);
        private readonly TextBlock _now = Ui.Label("", 12, Ui.Muted);
        private readonly TextBlock _warning = Wrapped("Ventilatorul nu urmează viteza cerută. Probabil îl reglează și alt program.", Ui.Warning);

        public FanPanel(FanChannel fan, Action<string, FanRule?> changed, Action identify)
        {
            Background = Ui.Card;
            BorderBrush = Ui.Border;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(8);
            Padding = new Thickness(16, 14, 16, 14);
            Margin = new Thickness(0, 0, 0, 12);

            Settings.Current.Fans.TryGetValue(fan.Id, out var saved);
            var rule = saved ?? new FanRule();
            int minimum = FanController.Minimum(fan.Name);

            var fixedPart = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var curvePart = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            void Send(string mode)
            {
                Ui.Show(fixedPart, mode == FanRule.Fixed);
                Ui.Show(curvePart, mode == FanRule.Curve);
                changed(fan.Id, mode == Auto ? null : rule);
            }
            void Edit(FanRule next) { rule = next; Send(rule.Mode); }

            var button = Ui.IconButton("s-ventilator", "Care este?", identify, 32, showText: true);
            button.ToolTip = "Îl pornește la viteză maximă câteva secunde, ca să îl recunoști.";
            DockPanel.SetDock(button, Dock.Right);
            _icon.Margin = new Thickness(0, 0, 14, 0);
            var head = new DockPanel
            {
                Children = { button, _icon, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Label(fan.Name, 15, bold: true), _now } } },
            };

            string current = saved?.Mode ?? Auto, group = "m" + fan.Id;
            var modes = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            modes.Children.Add(Ui.Option("Automat", group, current == Auto, () => Send(Auto)));
            modes.Children.Add(Ui.Option("Viteză fixă", group, current == FanRule.Fixed, () => Edit(rule with { Mode = FanRule.Fixed })));
            modes.Children.Add(Ui.Option("După temperatură", group, current == FanRule.Curve, () => Edit(rule with { Mode = FanRule.Curve })));

            fixedPart.Children.Add(Slider("Viteză", minimum, 100, rule.Percent, v => v + "%", v => Edit(rule with { Percent = v })));

            var sources = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            foreach (var (text, source) in new[] { ("Procesor", FanRule.Cpu), ("Placă video", FanRule.Gpu), ("Cea mai caldă dintre ele", FanRule.Hottest) })
                sources.Children.Add(Ui.Option(text, "s" + fan.Id, rule.Source == source, () => Edit(rule with { Source = source })));
            curvePart.Children.Add(sources);
            Slider lowT = null!, highT = null!, lowP = null!, highP = null!;
            string Degrees(int v) => Format.Temperature(v);
            curvePart.Children.Add(Slider("Liniștit până la", 30, 70, rule.LowTemperature, Degrees, v =>
            {
                if (highT.Value < v + 10) highT.Value = v + 10; // the two ends of the line must stay apart
                Edit(rule with { LowTemperature = v });
            }, s => lowT = s));
            curvePart.Children.Add(Slider("cu viteza", minimum, 100, rule.LowPercent, v => v + "%", v =>
            {
                if (highP.Value < v) highP.Value = v; // warmer never means slower
                Edit(rule with { LowPercent = v });
            }, s => lowP = s));
            curvePart.Children.Add(Slider("Răcire puternică de la", 50, 90, rule.HighTemperature, Degrees, v =>
            {
                if (lowT.Value > v - 10) lowT.Value = v - 10;
                Edit(rule with { HighTemperature = v });
            }, s => highT = s));
            curvePart.Children.Add(Slider("cu viteza", minimum, 100, rule.HighPercent, v => v + "%", v =>
            {
                if (lowP.Value > v) lowP.Value = v;
                Edit(rule with { HighPercent = v });
            }, s => highP = s));
            Ui.Show(fixedPart, current == FanRule.Fixed);
            Ui.Show(curvePart, current == FanRule.Curve);
            _warning.Visibility = Visibility.Collapsed;
            Child = new StackPanel { Children = { head, modes, fixedPart, curvePart, _warning } };
        }

        public void Update(FanChannel fan, float? set, bool overruled)
        {
            _icon.SetSpeed(fan.Rpm);
            _now.Text = Format.Value(SensorType.Fan, fan.Rpm) + (set is { } p ? $" · setat la {Format.N(p)}%" : " · reglat de placa de bază");
            Ui.Show(_warning, overruled);
        }

        private static Grid Slider(string label, int from, int to, int value, Func<int, string> format, Action<int> changed, Action<Slider>? made = null)
        {
            var slider = new Slider
            {
                Minimum = from, Maximum = to, Value = Math.Clamp(value, from, to), IsSnapToTickEnabled = true, TickFrequency = 1,
                SmallChange = 1, LargeChange = 5, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center,
            };
            System.Windows.Automation.AutomationProperties.SetName(slider, label);
            made?.Invoke(slider);
            var text = Ui.Label(format((int)slider.Value), 13, bold: true);
            text.HorizontalAlignment = HorizontalAlignment.Right;
            slider.ValueChanged += (_, e) => { text.Text = format((int)e.NewValue); changed((int)e.NewValue); };
            var row = new Grid { Margin = new Thickness(0, 4, 0, 4), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            row.Children.Add(Ui.Label(label, color: Ui.Muted));
            Grid.SetColumn(slider, 1);
            Grid.SetColumn(text, 2);
            row.Children.Add(slider);
            row.Children.Add(text);
            return row;
        }
    }
}
