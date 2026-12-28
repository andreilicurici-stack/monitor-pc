using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PcMonitor;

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
