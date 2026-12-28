using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Media.Imaging;

namespace PcMonitor;

/// <summary>A line in the full sensor table, updated in place so scrolling and selection survive.</summary>
public sealed class SensorRow(Device device, Reading first) : INotifyPropertyChanged
{
    public string Device { get; } = device.Name;
    public IImage DeviceIcon { get; } = Icons.Get(IconNames.For(device.Type, device.Name));
    public IImage Icon { get; } = Icons.Get(IconNames.For(first.Type, first.Name));
    public string Name { get; } = first.Name;
    public string Kind { get; } = Format.TypeName(first.Type);
    public string Value { get; private set; } = "";
    public string Min { get; private set; } = "";
    public string Max { get; private set; } = "";
    public event PropertyChangedEventHandler? PropertyChanged;

    public void Set(Reading r)
    {
        (Value, Min, Max) = (Format.Value(r.Type, r.Value), Format.Value(r.Type, r.Min), Format.Value(r.Type, r.Max));
        foreach (var name in new[] { nameof(Value), nameof(Min), nameof(Max) }) PropertyChanged?.Invoke(this, new(name));
    }
}

public sealed class MainWindow : Window
{
    public static readonly WindowIcon AppIcon = new(typeof(MainWindow).Assembly.GetManifestResourceStream("icon.png")!);

    private readonly bool _demo;
    private readonly WrapPanel _cards = new() { Margin = new Thickness(10) };
    private readonly Dictionary<string, CardBase> _byDevice = [];
    private readonly ObservableCollection<SensorRow> _rows = [];
    private readonly Dictionary<string, SensorRow> _rowById = [];
    private readonly TextBlock _status = Ui.Label("Se detectează componentele…", color: Ui.Muted);
    private readonly CancellationTokenSource _stop = new();
    private readonly RadioButton _tableButton;
    private readonly Control _table;
    private FansCard? _fans;

    public MainWindow(bool demo)
    {
        _demo = demo;
        Title = "Monitor PC" + (demo ? " (date demonstrative)" : "");
        Icon = AppIcon;
        (Width, Height, MinWidth, MinHeight) = (1180, 860, 660, 400);
        Background = Ui.Page;
        Foreground = Ui.Text;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new DockPanel();
        var header = new DockPanel { Margin = new Thickness(16, 14, 16, 4) };
        var dashboard = new ScrollViewer { Content = _cards };
        _table = BuildTable();
        _table.IsVisible = false;
        var nav = new StackPanel { Orientation = Orientation.Horizontal };
        nav.Children.Add(Ui.Option("Panou", "nav", true, () => (dashboard.IsVisible, _table.IsVisible) = (true, false)));
        nav.Children.Add(_tableButton = Ui.Option("Toți senzorii", "nav", false, () =>
        {
            (dashboard.IsVisible, _table.IsVisible) = (false, true);
            FillTable();
        }));
        nav.Children.Add(Ui.IconButton("b-preferinte", "Preferințe", OpenPreferences, 34, showText: true));
        nav.Children.Add(Ui.IconButton("b-widget", "Micșorează în widget", EnterWidget, 34, showText: true));
        DockPanel.SetDock(nav, Dock.Right);
        header.Children.Add(nav);
        header.Children.Add(_status);
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        root.Children.Add(new Grid { Children = { dashboard, _table } });
        _cards.SizeChanged += (_, e) => { if (e.WidthChanged) FitCards(); };
        Content = root;

        Opened += OnFirstOpened;
        Closed += (_, _) =>
        {
            _stop.Cancel();
            Settings.Changed -= ApplySettings;
            _widget?.Close();
            _preferences?.Close();
        };
        Settings.Changed += ApplySettings;
    }

    private async void OnFirstOpened(object? sender, EventArgs e)
    {
        Opened -= OnFirstOpened;
        await RunAsync();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != WindowStateProperty || WindowState != WindowState.Minimized || !Settings.Current.MinimizeToWidget) return;
        WindowState = WindowState.Normal;
        EnterWidget();
    }

    /// <summary>The newest snapshot, for windows opened between two readings.</summary>
    public static IReadOnlyList<Device> Latest { get; private set; } = [];
    public static event Action<IReadOnlyList<Device>>? Refreshed;

    private WidgetWindow? _widget;
    private PreferencesWindow? _preferences;

    /// <summary>Swaps this window for the widget. Readings and charts carry on in the background.</summary>
    public void EnterWidget()
    {
        if (_widget is null)
        {
            _widget = new WidgetWindow(LeaveWidget, OpenPreferences);
            _widget.Closed += (_, _) => { _widget = null; if (!IsVisible) Close(); };
        }
        _widget.View.Update(Latest);
        _widget.Show();
        Hide();
    }

    private void LeaveWidget()
    {
        Show();
        Activate();
        _widget?.Close();
    }

    private void OpenPreferences()
    {
        if (_preferences is null)
        {
            _preferences = new PreferencesWindow();
            _preferences.Closed += (_, _) => _preferences = null;
        }
        _preferences.Topmost = _widget is not null;
        _preferences.Show();
        _preferences.Activate();
    }

    /// <summary>Called when the user starts the program a second time.</summary>
    public void BringBack()
    {
        if (_widget is not null) { LeaveWidget(); return; }
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
    }

    private void ApplySettings()
    {
        PcMonitor.Theme.Refresh();
        foreach (var card in _cards.Children.Cast<CardBase>()) ShowOrHide(card);
        if (Latest.Count > 0) _widget?.View.Update(Latest);
    }

    private static void ShowOrHide(CardBase card) =>
        card.IsVisible = !Settings.Current.HiddenCards.Contains(card.Kind) && !Settings.Current.HiddenCards.Contains(card.Key);

    /// <summary>Saves the whole dashboard, including what is scrolled away, and the other pages as PNG files.</summary>
    public async Task SaveImages(string folder)
    {
        Directory.CreateDirectory(folder);
        Save(_cards, "panou.png");
        _tableButton.IsChecked = true;
        await Task.Delay(1500);
        Save(_table, "senzori.png");

        var widget = new WidgetWindow(() => { }, () => { });
        widget.Show();
        await SaveWidget("widget.png");
        (Settings.Current.Fahrenheit, Settings.Current.WidgetLarge) = (true, true);
        Settings.Save();
        await SaveWidget("widget-mare-fahrenheit.png");
        (Settings.Current.Fahrenheit, Settings.Current.WidgetLarge) = (false, false);
        Settings.Save();
        widget.Close();

        OpenPreferences();
        await Task.Delay(1500);
        Save(_preferences!.Page, "preferinte.png");

        async Task SaveWidget(string name)
        {
            widget.View.Update(Latest);
            await Task.Delay(500);
            Save(widget.Frame, name);
        }

        void Save(Control element, string name)
        {
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(element.Bounds.Size, 1));
            using (var dc = bitmap.CreateDrawingContext())
            {
                var area = new Rect(element.Bounds.Size);
                dc.FillRectangle(Ui.Page, area);
                dc.DrawRectangle(new VisualBrush(element) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, area);
            }
            bitmap.Save(Path.Combine(folder, name), new PngBitmapEncoderOptions());
        }
    }

    /// <summary>Reads sensors off the UI thread until the window closes.</summary>
    private async Task RunAsync()
    {
        ISensorSource? source = null;
        try
        {
            source = await Task.Run(App.CreateSource);
            while (true)
            {
                var next = Task.Delay(TimeSpan.FromSeconds(Settings.Current.IntervalSeconds), _stop.Token);
                var devices = await Task.Run(source.Read);
                _stop.Token.ThrowIfCancellationRequested();
                PcMonitor.Theme.Refresh();
                if (SingleInstance.WasCalled()) BringBack();
                Show(devices);
                await next;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Log.Write(e);
            _status.Text = "Citirea senzorilor s-a oprit: " + e.Message;
        }
        finally { source?.Dispose(); }
    }

    private void Show(IReadOnlyList<Device> devices)
    {
        Latest = devices;
        foreach (var d in devices)
            if (!_byDevice.ContainsKey(d.Id) && CreateCard(d) is { } card)
            {
                _byDevice[d.Id] = card;
                Insert(card);
            }
        if (_fans is null)
            Insert(_fans = new FansCard(devices.FirstOrDefault(d => d.Type == HardwareType.Motherboard)?.Name ?? "necunoscută"));
        foreach (var card in _cards.Children.Cast<CardBase>()) card.Update(devices);
        _widget?.View.Update(devices);
        Refreshed?.Invoke(devices);

        foreach (var d in devices)
            foreach (var r in d.Readings)
                if (!_rowById.ContainsKey(r.Id)) _rows.Add(_rowById[r.Id] = new SensorRow(d, r));
        FillTable();
        _status.Text = _demo ? "Date demonstrative, nu valori reale" : $"{_rows.Count} senzori · actualizat la {DateTime.Now:HH:mm:ss}";
    }

    /// <summary>The table is only kept current while it is on screen.</summary>
    private void FillTable()
    {
        if (!_table.IsEffectivelyVisible) return;
        foreach (var r in Latest.SelectMany(d => d.Readings))
            if (_rowById.TryGetValue(r.Id, out var row)) row.Set(r);
    }

    private static CardBase? CreateCard(Device d) => d switch
    {
        { Type: HardwareType.Cpu } => new CpuCard(d),
        { IsGpu: true } when d.Readings.Count > 0 => new GpuCard(d),
        { IsPhysicalMemory: true } => new MemoryCard(d),
        { Type: HardwareType.Storage } => new StorageCard(d),
        // An adapter appears once it has carried traffic.
        { Type: HardwareType.Network } when d.Get(SensorType.Data, "Data Downloaded") > 0 => new NetworkCard(d),
        _ => null,
    };

    private static int Order(CardBase c) => c switch
    { CpuCard => 0, GpuCard => 1, MemoryCard => 2, FansCard => 3, StorageCard => 4, _ => 5 };

    private void Insert(CardBase card)
    {
        int i = 0;
        while (i < _cards.Children.Count && Order((CardBase)_cards.Children[i]) <= Order(card)) i++;
        _cards.Children.Insert(i, card);
        ShowOrHide(card);
        FitCards();
    }

    /// <summary>Cards share the width evenly, in as many columns of at least 300 px as fit.</summary>
    private void FitCards()
    {
        double width = _cards.Bounds.Width;
        if (width <= 0) return;
        double each = Math.Floor(width / Math.Max(1, (int)(width / 312))) - 12;
        foreach (var c in _cards.Children) c.Width = each;
    }

    private DockPanel BuildTable()
    {
        const string columns = "3*,3*,1.6*,1.2*,1.2*,1.2*";
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), Margin = new Thickness(9, 9, 9, 7) };
        foreach (var (name, i) in new[] { "Componentă", "Senzor", "Tip", "Acum", "Minim", "Maxim" }.Select((n, i) => (n, i)))
        {
            var label = Ui.Label(name, 12, Ui.Muted);
            Grid.SetColumn(label, i);
            header.Children.Add(label);
        }
        var list = new ListBox
        {
            ItemsSource = _rows, Background = Brushes.Transparent, Classes = { "table" },
            ItemTemplate = new FuncDataTemplate<SensorRow>((_, _) =>
            {
                var line = new Grid { ColumnDefinitions = new ColumnDefinitions(columns) };
                void Cell(int column, string text, string? icon = null)
                {
                    var cell = new DockPanel { Margin = new Thickness(0, 0, 10, 0) };
                    if (icon is not null)
                        cell.Children.Add(new Image { Width = 20, Height = 20, Margin = new Thickness(0, 0, 8, 0), [!Image.SourceProperty] = new Binding(icon) });
                    var label = Ui.Label("");
                    label[!TextBlock.TextProperty] = new Binding(text);
                    cell.Children.Add(label);
                    Grid.SetColumn(cell, column);
                    line.Children.Add(cell);
                }
                Cell(0, nameof(SensorRow.Device), nameof(SensorRow.DeviceIcon));
                Cell(1, nameof(SensorRow.Name), nameof(SensorRow.Icon));
                Cell(2, nameof(SensorRow.Kind));
                Cell(3, nameof(SensorRow.Value));
                Cell(4, nameof(SensorRow.Min));
                Cell(5, nameof(SensorRow.Max));
                return line;
            }),
        };
        DockPanel.SetDock(header, Dock.Top);
        return new DockPanel
        {
            Margin = new Thickness(16, 12, 16, 16), Background = Ui.Card, Children = { header, list },
        };
    }
}
