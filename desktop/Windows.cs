using Avalonia.Input;

namespace PcMonitor;

public sealed class PreferencesWindow : Window
{
    public PreferencesPage Page { get; } = new();

    public PreferencesWindow()
    {
        Title = "Preferințe – Monitor PC";
        (Width, Height, MinWidth, MinHeight) = (760, 820, 640, 400);
        Background = Ui.Page;
        Icon = MainWindow.AppIcon;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = new ScrollViewer { Content = Page };
        Page.Attach();
        Closed += (_, _) => Page.Detach();
    }
}

/// <summary>The small always-available window. Drag it anywhere; double-click returns to the dashboard.</summary>
public sealed class WidgetWindow : Window
{
    public WidgetView View { get; } = new();
    public Border Frame { get; }

    public WidgetWindow(Action expand, Action preferences)
    {
        Title = "Monitor PC";
        Icon = MainWindow.AppIcon;
        WindowDecorations = WindowDecorations.None;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        CanResize = false;
        SizeToContent = SizeToContent.WidthAndHeight;

        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(Ui.IconButton("b-preferinte", "Preferințe", preferences, 26));
        buttons.Children.Add(Ui.IconButton("b-extinde", "Deschide panoul mare", expand, 26));
        buttons.Children.Add(Ui.IconButton("b-inchide", "Închide aplicația", Close, 26));
        DockPanel.SetDock(buttons, Dock.Right);
        bar.Children.Add(buttons);
        bar.Children.Add(Ui.Label("Monitor PC", 12, Ui.Muted));
        Content = Frame = new Border
        {
            Background = Ui.Card, BorderBrush = Ui.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 8, 8, 10), Child = new StackPanel { Children = { bar, View } },
        };
        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) expand(); else BeginMoveDrag(e);
        };
        Opened += (_, _) => Place();
        Closing += (_, _) =>
        {
            (Settings.Current.WidgetLeft, Settings.Current.WidgetTop) = (Position.X, Position.Y);
            Settings.Save(notify: false);
        };
        Apply();
        Settings.Changed += OnChanged;
        Closed += (_, _) => Settings.Changed -= OnChanged;
    }

    private void OnChanged()
    {
        Apply();
        View.Rebuild();
    }

    private void Apply()
    {
        Topmost = Settings.Current.WidgetOnTop;
        Opacity = Settings.Current.WidgetOpacity / 100.0;
    }

    /// <summary>Last position if it is still on a screen, otherwise the bottom right corner. In screen pixels.</summary>
    private void Place()
    {
        if (Settings.Current is { WidgetLeft: { } left, WidgetTop: { } top })
        {
            var saved = new PixelPoint((int)left, (int)top);
            if (Screens.All.Any(s => s.WorkingArea.Contains(saved + new PixelPoint(20, 20)))) { Position = saved; return; }
        }
        if ((Screens.Primary ?? Screens.All.FirstOrDefault()) is not { } main) return;
        var size = PixelSize.FromSize(ClientSize, main.Scaling);
        int gap = (int)(16 * main.Scaling);
        Position = new PixelPoint(main.WorkingArea.Right - size.Width - gap, main.WorkingArea.Bottom - size.Height - gap);
    }
}
