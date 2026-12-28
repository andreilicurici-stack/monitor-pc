namespace PcMonitor;

/// <summary>All settings on one page. Every change applies and is saved at once.</summary>
public sealed class PreferencesPage : StackPanel
{
    public static readonly (string Key, string Name, string Icon)[] CardKinds =
    [
        ("cpu", "Procesor", "cpu"), ("gpu", "Plăci video", "gpu"), ("ram", "Memorie RAM", "ram"),
        ("fan", "Ventilatoare", "ventilator"), ("disc", "Discuri", "disc"), ("net", "Rețea", "wifi"),
    ];

    private readonly WidgetView _preview = new();
    private int _group;

    public PreferencesPage()
    {
        Margin = new Thickness(14);
        var s = Settings.Current;
        var gpus = Device.Gpus(MainWindow.Latest);
        // An older version could only hide all graphics cards together.
        if (gpus.Count > 1 && s.HiddenCards.Remove("gpu"))
            foreach (var g in gpus) s.HiddenCards.Add(GpuCard.KeyFor(g));

        var widget = Section("Widget", "Ce apare în fereastra mică și cum arată.");
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var choices = new StackPanel();
        foreach (var g in WidgetCatalog.Groups(MainWindow.Latest))
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 6) };
            var picture = Picture(g.Icon, 32);
            picture.Margin = new Thickness(0, 0, 12, 0);
            picture.VerticalAlignment = VerticalAlignment.Top;
            row.Children.Add(picture);
            var boxes = new WrapPanel();
            var right = new StackPanel { Children = { Ui.Label(g.Name, bold: true), boxes } };
            foreach (var item in g.Items)
                boxes.Children.Add(Check(item.Label, s.WidgetItems.Contains(item.Key), on => Toggle(s.WidgetItems, item.Key, on)));
            row.Children.Add(right);
            choices.Children.Add(row);
        }
        columns.Children.Add(choices);
        var preview = new StackPanel { Margin = new Thickness(16, 0, 0, 0), Children = { Ui.Label("Previzualizare", 12, Ui.Muted) } };
        preview.Children.Add(new Border
        {
            Background = Ui.Card, BorderBrush = Ui.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 8, 8, 8), Margin = new Thickness(0, 6, 0, 0), Child = _preview, VerticalAlignment = VerticalAlignment.Top,
        });
        Grid.SetColumn(preview, 1);
        columns.Children.Add(preview);
        widget.Children.Add(columns);
        widget.Children.Add(Choice("Mărime", s.WidgetLarge, v => s.WidgetLarge = v, ("Compact", false), ("Mare", true)));
        widget.Children.Add(Choice("Opacitate", s.WidgetOpacity, v => s.WidgetOpacity = v, ("100%", 100), ("85%", 85), ("70%", 70), ("50%", 50)));
        widget.Children.Add(Check("Ține widgetul deasupra celorlalte ferestre", s.WidgetOnTop, v => s.WidgetOnTop = v));
        widget.Children.Add(Check("Butonul obișnuit de minimizare al ferestrei deschide widgetul", s.MinimizeToWidget, v => s.MinimizeToWidget = v));
        widget.Children.Add(Check("Pornește aplicația direct ca widget", s.StartAsWidget, v => s.StartAsWidget = v));

        var temperature = Section("Temperaturi", null);
        temperature.Children.Add(Choice("Unitate", s.Fahrenheit, v => { s.Fahrenheit = v; }, ("Celsius (°C)", false), ("Fahrenheit (°F)", true)));
        temperature.Children.Add(Choice("Avertizează de la (procesor și placă video)", s.WarmCelsius, v => s.WarmCelsius = v,
            new[] { 70, 75, 80, 85, 90 }.Select(c => ($"{c} °C / {c * 9 / 5 + 32} °F", c)).ToArray()));

        var dashboard = Section("Panou", "Ce componente apar în fereastra mare.");
        var cards = new WrapPanel();
        var kinds = CardKinds.SelectMany(k => k.Key == "gpu" && gpus.Count > 1
            ? gpus.Select(g => (Key: GpuCard.KeyFor(g), Name: g.ShortName, Icon: "gpu")) : [k]);
        foreach (var (key, name, icon) in kinds)
        {
            var box = Check(name, !s.HiddenCards.Contains(key), on => Toggle(s.HiddenCards, key, !on));
            box.VerticalAlignment = VerticalAlignment.Center;
            var picture = Picture(icon, 28);
            picture.Margin = new Thickness(0, 0, 8, 0);
            cards.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Width = 225, Margin = new Thickness(0, 4, 0, 4), Children = { picture, box } });
        }
        dashboard.Children.Add(cards);
        dashboard.Children.Add(Check("Animează ventilatoarele după viteza lor", s.AnimateFans, v => s.AnimateFans = v));

        var app = Section("Aplicație", null);
        app.Children.Add(Choice("Aspect", s.Theme, v => s.Theme = v, (OperatingSystem.IsWindows() ? "Ca în Windows" : "Ca în sistem", "auto"), ("Luminos", "light"), ("Întunecat", "dark")));
        app.Children.Add(Choice("Actualizare la fiecare", s.IntervalSeconds, v => s.IntervalSeconds = v, ("1 secundă", 1), ("2 secunde", 2), ("5 secunde", 5)));
        app.Children.Add(AutostartBox());

        _preview.Update(MainWindow.Latest);
    }

    /// <summary>Keeps the preview live. The window calls these when it opens and closes.</summary>
    public void Attach()
    {
        Settings.Changed += OnChanged;
        MainWindow.Refreshed += _preview.Update;
    }

    public void Detach()
    {
        Settings.Changed -= OnChanged;
        MainWindow.Refreshed -= _preview.Update;
    }

    private void OnChanged()
    {
        _preview.Rebuild();
        _preview.Update(MainWindow.Latest);
    }

    private static CheckBox AutostartBox()
    {
        const string text = "Pornește odată cu sistemul";
        CheckBox? box = null;
        bool undoing = false;
        box = Ui.CheckBox(Autostart.CanChange ? text : text + " (se poate schimba doar când aplicația rulează ca administrator)", Autostart.IsOn, on =>
        {
            if (undoing || Autostart.Set(on)) return;
            undoing = true;
            box!.IsChecked = !on;
            undoing = false;
            box.Content = text + " (sistemul a refuzat schimbarea)";
        });
        box.IsEnabled = Autostart.CanChange;
        return box;
    }

    /// <summary>The fan is drawn in two parts so that its blades can turn; here it just stands still.</summary>
    private static Border Picture(string icon, double size) => Ui.Boxed(icon == "ventilator" ? new FanIcon(size) : Icons.Image(icon, size));

    private StackPanel Section(string title, string? note)
    {
        var body = new StackPanel { Children = { Ui.Label(title, 16, bold: true) } };
        if (note is not null)
        {
            var hint = Ui.Label(note, 12, Ui.Muted);
            hint.Margin = new Thickness(0, 2, 0, 8);
            body.Children.Add(hint);
        }
        Children.Add(new Border
        {
            Background = Ui.Card, BorderBrush = Ui.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16, 14, 16, 14), Margin = new Thickness(0, 0, 0, 12), Child = body,
        });
        return body;
    }

    private static CheckBox Check(string text, bool on, Action<bool> set) => Ui.CheckBox(text, on, v => { set(v); Settings.Save(); });

    private static void Toggle(HashSet<string> set, string key, bool on)
    {
        if (on) set.Add(key); else set.Remove(key);
    }

    /// <summary>A label with a row of options, of which one is chosen.</summary>
    private StackPanel Choice<T>(string label, T current, Action<T> set, params (string Text, T Value)[] options)
    {
        var buttons = new WrapPanel();
        string group = "g" + _group++;
        foreach (var (text, value) in options)
        {
            buttons.Children.Add(Ui.Option(text, group, Equals(value, current), () => { set(value); Settings.Save(); }));
        }
        var name = Ui.Label(label, 12, Ui.Muted);
        name.Margin = new Thickness(0, 0, 0, 4);
        return new StackPanel { Margin = new Thickness(0, 8, 0, 4), Children = { name, buttons } };
    }
}
