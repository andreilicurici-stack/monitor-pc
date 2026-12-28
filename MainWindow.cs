using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.PawnIo;

namespace PcMonitor;

/// <summary>A line in the full sensor table, updated in place so scrolling and selection survive.</summary>
public sealed class SensorRow(Device device, Reading first) : INotifyPropertyChanged
{
    public string Device { get; } = device.Name;
    public ImageSource DeviceIcon { get; } = Icons.Get(Icons.For(device.Type, device.Name));
    public ImageSource Icon { get; } = Icons.Get(Icons.For(first.Type, first.Name));
    public string Name { get; } = first.Name;
    public string Kind { get; } = Format.TypeName(first.Type);
    public string Value { get; private set; } = "";
    public string Min { get; private set; } = "";
    public string Max { get; private set; } = "";
    public event PropertyChangedEventHandler? PropertyChanged;

    public void Set(Reading r)
    {
        (Value, Min, Max) = (Format.Value(r.Type, r.Value), Format.Value(r.Type, r.Min), Format.Value(r.Type, r.Max));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}

public sealed class MainWindow : Window
{
    private readonly bool _demo;
    private readonly WrapPanel _cards = new() { Margin = new Thickness(10) };
    private readonly Dictionary<string, CardBase> _byDevice = [];
    private readonly ObservableCollection<SensorRow> _rows = [];
    private readonly Dictionary<string, SensorRow> _rowById = [];
    private readonly TextBlock _status = Ui.Label("Se detectează componentele…", color: Ui.Muted);
    private readonly Border _notice = new() { Visibility = Visibility.Collapsed };
    private readonly CancellationTokenSource _stop = new();
    private readonly ListView _table;
    private FansCard? _fans;

    public MainWindow(bool demo)
    {
        _demo = demo;
        Title = "Monitor PC" + (demo ? " (date demonstrative)" : "");
        (Width, Height, MinWidth, MinHeight) = (1180, 860, 660, 400);
        Background = Ui.Page;
        Foreground = Ui.Text;
        FontFamily = new FontFamily("Segoe UI");
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new DockPanel();
        var header = new DockPanel { Margin = new Thickness(16, 14, 16, 4) };
        var dashboardButton = new RadioButton { Content = "Panou", IsChecked = true };
        var tableButton = new RadioButton { Content = "Toți senzorii" };
        var nav = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var b in new[] { dashboardButton, tableButton })
        {
            b.Style = (Style)Application.Current.Resources["NavButton"];
            nav.Children.Add(b);
        }
        nav.Children.Add(Ui.IconButton("b-preferinte", "Preferințe", OpenPreferences, 34, showText: true));
        nav.Children.Add(Ui.IconButton("b-widget", "Micșorează în widget", EnterWidget, 34, showText: true));
        DockPanel.SetDock(nav, Dock.Right);
        header.Children.Add(nav);
        header.Children.Add(_status);
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(_notice, Dock.Top);
        root.Children.Add(header);
        root.Children.Add(_notice);

        var dashboard = new ScrollViewer { Content = _cards, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var table = _table = BuildTable();
        table.Visibility = Visibility.Collapsed;
        root.Children.Add(new Grid { Children = { dashboard, table } });
        dashboardButton.Checked += (_, _) => (dashboard.Visibility, table.Visibility) = (Visibility.Visible, Visibility.Collapsed);
        table.IsVisibleChanged += (_, _) => FillTable();
        tableButton.Checked += (_, _) => (dashboard.Visibility, table.Visibility) = (Visibility.Collapsed, Visibility.Visible);
        _cards.SizeChanged += (_, _) => FitCards();
        Content = root;

        Loaded += async (_, _) => await RunAsync();
        Closed += (_, _) => { _stop.Cancel(); _widget?.Close(); _preferences?.Close(); };
        StateChanged += (_, _) =>
        {
            if (WindowState != WindowState.Minimized || !Settings.Current.MinimizeToWidget) return;
            WindowState = WindowState.Normal;
            EnterWidget();
        };
        Settings.Changed += ApplySettings;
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
            _preferences = new PreferencesWindow { WindowStartupLocation = WindowStartupLocation.CenterScreen };
            _preferences.Closed += (_, _) => _preferences = null;
        }
        _preferences.Topmost = _widget is not null;
        _preferences.Show();
        _preferences.Activate();
    }

    private void ApplySettings()
    {
        Theme.Refresh();
        ApplyTheme();
        foreach (CardBase card in _cards.Children) ShowOrHide(card);
        if (Latest.Count > 0) _widget?.View.Update(Latest);
    }

    private static void ShowOrHide(CardBase card) =>
        card.Visibility = Settings.Current.HiddenCards.Contains(card.Kind) || Settings.Current.HiddenCards.Contains(card.Key) ? Visibility.Collapsed : Visibility.Visible;

    private void ApplyTheme()
    {
        Theme.ApplyTitleBar(this);
        if (_preferences is not null) Theme.ApplyTitleBar(_preferences);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Theme.ApplyTitleBar(this);
    }

    /// <summary>Saves the whole dashboard, including what is scrolled away, and the sensor table as PNG files.</summary>
    public async Task SaveImages(string folder)
    {
        Directory.CreateDirectory(folder);
        Save(_cards, "panou.png");
        _table.Visibility = Visibility.Visible;
        UpdateLayout();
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
            Save((FrameworkElement)widget.Frame, name);
        }

        void Save(FrameworkElement element, string name)
        {
            var size = new Size(element.ActualWidth, element.ActualHeight);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Ui.Page, null, new Rect(size));
                dc.DrawRectangle(new VisualBrush(element) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(size));
            }
            var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
            using var file = File.Create(Path.Combine(folder, name));
            png.Save(file);
        }
    }

    /// <summary>Reads sensors off the UI thread once a second until the window closes.</summary>
    private async Task RunAsync()
    {
        try
        {
            await Task.Run(() => { lock (_sourceLock) _source = _demo ? new DemoSource() : new HardwareSource(); });
            while (true)
            {
                var next = Task.Delay(TimeSpan.FromSeconds(Settings.Current.IntervalSeconds), _stop.Token);
                var devices = await Task.Run(() => { lock (_sourceLock) return _source?.Read() ?? []; });
                _stop.Token.ThrowIfCancellationRequested();
                Show(devices);
                await next;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            App.Log(e);
            _status.Text = "Citirea senzorilor s-a oprit.";
            ShowNotice("Eroare: " + e.Message, null, null);
        }
    }

    private readonly object _sourceLock = new();
    private ISensorSource? _source;

    /// <summary>Releases the sensor drivers. Waits for a reading in progress, so call it off the UI thread.</summary>
    public void ReleaseSensors()
    {
        lock (_sourceLock) { _source?.Dispose(); _source = null; }
    }

    /// <summary>Called when the user starts the program a second time.</summary>
    public void BringBack()
    {
        if (_widget is not null) { LeaveWidget(); return; }
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
    }

    public void Show(IReadOnlyList<Device> devices)
    {
        if (Theme.Refresh()) ApplyTheme();
        Latest = devices;
        foreach (var d in devices)
            if (!_byDevice.ContainsKey(d.Id) && CreateCard(d) is { } card)
            {
                _byDevice[d.Id] = card;
                Insert(card);
            }
        if (_fans is null)
        {
            var board = devices.FirstOrDefault(d => d.Type == HardwareType.Motherboard)?.Name ?? "necunoscută";
            Insert(_fans = new FansCard(board));
        }
        foreach (CardBase card in _cards.Children) card.Update(devices);
        _widget?.View.Update(devices);
        Refreshed?.Invoke(devices);

        foreach (var d in devices)
            foreach (var r in d.Readings)
            {
                if (!_rowById.TryGetValue(r.Id, out var row))
                    _rows.Add(_rowById[r.Id] = row = new SensorRow(d, r));
                if (_table.IsVisible) row.Set(r);
            }
        _status.Text = _demo ? "Date demonstrative, nu valori reale" : $"{_rows.Count} senzori · actualizat la {DateTime.Now:HH:mm:ss}";
        if (!_demo) CheckAccess(devices);
    }

    /// <summary>The table is only kept current while it is on screen; this catches it up when it appears.</summary>
    private void FillTable()
    {
        if (!_table.IsVisible) return;
        foreach (var r in Latest.SelectMany(d => d.Readings))
            if (_rowById.TryGetValue(r.Id, out var row)) row.Set(r);
    }

    private static CardBase? CreateCard(Device d) => d switch
    {
        { Type: HardwareType.Cpu } => new CpuCard(d),
        // Drivers can list the same card twice, the second time without any sensor.
        { IsGpu: true } when d.Readings.Count > 0 => new GpuCard(d),
        { IsPhysicalMemory: true } => new MemoryCard(d),
        { Type: HardwareType.Storage } => new StorageCard(d),
        // Windows exposes many idle virtual adapters, so an adapter appears once it has carried traffic.
        { Type: HardwareType.Network } when d.Get(SensorType.Data, "Data Downloaded") > 0 && !d.Name.StartsWith("vEthernet") => new NetworkCard(d),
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
        double width = _cards.ActualWidth;
        if (width <= 0) return;
        double each = Math.Floor(width / Math.Max(1, (int)(width / 312))) - 12;
        foreach (CardBase c in _cards.Children) c.Width = each;
    }

    private void CheckAccess(IReadOnlyList<Device> devices)
    {
        bool cpuTempMissing = devices.Any(d => d.Type == HardwareType.Cpu) &&
            devices.Where(d => d.Type == HardwareType.Cpu).All(d => CpuCard.Temperature(d) is null);
        if (!Environment.IsPrivilegedProcess)
            ShowNotice("Fără drepturi de administrator, unele temperaturi și ventilatoare nu pot fi citite.",
                "Repornește ca administrator", () => { if (App.RestartElevated()) Close(); });
        else if (cpuTempMissing && !PawnIo.IsInstalled)
            ShowNotice("Pentru temperatura procesorului și ventilatoarele plăcii de bază este nevoie de driverul gratuit PawnIO. Instalează-l, apoi repornește aplicația.",
                "Deschide pawnio.eu", () => Process.Start(new ProcessStartInfo("https://pawnio.eu/") { UseShellExecute = true }));
        else _notice.Visibility = Visibility.Collapsed;
    }

    private void ShowNotice(string text, string? action, Action? run)
    {
        if (_notice.Visibility == Visibility.Visible && (string?)_notice.Tag == text) return;
        _notice.Tag = text;
        var panel = new DockPanel();
        if (action is not null)
        {
            var button = new Button { Content = action, Style = (Style)Application.Current.Resources["ActionButton"] };
            button.Click += (_, _) => run!();
            DockPanel.SetDock(button, Dock.Right);
            panel.Children.Add(button);
        }
        var label = Ui.Label(text);
        label.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(label);
        _notice.Child = panel;
        _notice.Background = Ui.Raised;
        _notice.CornerRadius = new CornerRadius(8);
        _notice.Padding = new Thickness(14, 10, 14, 10);
        _notice.Margin = new Thickness(16, 10, 16, 0);
        _notice.Visibility = Visibility.Visible;
    }

    private ListView BuildTable()
    {
        var view = new GridView();
        void Column(string header, string path, double width, string? icon = null)
        {
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding(path));
            text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            text.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            var cell = new FrameworkElementFactory(typeof(DockPanel));
            if (icon is not null)
            {
                var image = new FrameworkElementFactory(typeof(Image));
                image.SetBinding(System.Windows.Controls.Image.SourceProperty, new Binding(icon));
                image.SetValue(WidthProperty, 20.0);
                image.SetValue(HeightProperty, 20.0);
                image.SetValue(MarginProperty, new Thickness(0, 0, 8, 0));
                cell.AppendChild(image);
            }
            cell.AppendChild(text);
            view.Columns.Add(new GridViewColumn { Header = header, Width = width, CellTemplate = new DataTemplate { VisualTree = cell } });
        }
        Column("Componentă", nameof(SensorRow.Device), 290, nameof(SensorRow.DeviceIcon));
        Column("Senzor", nameof(SensorRow.Name), 250, nameof(SensorRow.Icon));
        Column("Tip", nameof(SensorRow.Kind), 160);
        Column("Acum", nameof(SensorRow.Value), 120);
        Column("Minim", nameof(SensorRow.Min), 120);
        Column("Maxim", nameof(SensorRow.Max), 120);
        return new ListView
        {
            View = view, ItemsSource = _rows, Background = Ui.Card, Foreground = Ui.Text, BorderBrush = Ui.Border,
            Margin = new Thickness(16, 12, 16, 16),
        };
    }
}
