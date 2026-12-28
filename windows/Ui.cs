using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PcMonitor;

/// <summary>Brushes (coloured by <see cref="Theme"/>) and small building blocks.</summary>
public static class Ui
{
    // Shared and deliberately not frozen: Theme changes their colour and everything drawn with them follows.
    public static readonly SolidColorBrush Page = new(), Card = new(), Raised = new(), Border = new(), Text = new(), Muted = new(),
        Accent = new(), AccentFill = new(), OnAccent = new(), Warning = new(), Critical = new();

    public static TextBlock Label(string text, double size = 13, Brush? color = null, bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = color ?? Text, TextTrimming = TextTrimming.CharacterEllipsis,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center,
    };

    public static Button IconButton(string icon, string text, Action click, double size, bool showText = false)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Icons.Image(icon, size * .56) } };
        if (showText) content.Children.Add(new TextBlock { Text = text, Margin = new Thickness(8, 0, 0, 0), Foreground = Text });
        var b = new Button
        {
            Content = content, MinWidth = size, Height = size, ToolTip = showText ? null : text,
            Style = (Style)Application.Current.Resources["IconButton"],
        };
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        b.Click += (_, _) => click();
        return b;
    }

    // The members below exist under the same names in the Linux and macOS version, so that the pages in shared/ui fit both.
    public static void Tip(FrameworkElement on, string text) => on.ToolTip = text;
    public static void Show(object? element, bool visible) => ((UIElement)element!).Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>Writes a value into a row; here a missing one stays as a dash, a hint that access is missing.</summary>
    public static void Fill(TextBlock row, SensorType type, float? value) => row.Text = Format.Value(type, value);
    public static Border Boxed(UIElement content) => new() { Child = content, VerticalAlignment = VerticalAlignment.Center };
    public static ProgressBar ThinBar(Thickness margin) => new() { Style = (Style)Application.Current.Resources["ThinBar"], Margin = margin };

    public static CheckBox CheckBox(string text, bool on, Action<bool> changed)
    {
        var box = new CheckBox { Content = text, IsChecked = on, Margin = new Thickness(0, 6, 18, 2) };
        // Not Click: screen readers toggle the box without clicking it.
        box.Checked += (_, _) => changed(true);
        box.Unchecked += (_, _) => changed(false);
        return box;
    }

    /// <summary>One of several options, of which one is chosen.</summary>
    public static RadioButton Option(string text, string group, bool on, Action chosen)
    {
        var b = new RadioButton
        {
            Content = text, GroupName = group, IsChecked = on, Margin = new Thickness(0, 0, 4, 0), Style = (Style)Application.Current.Resources["NavButton"],
        };
        b.Checked += (_, _) => chosen();
        return b;
    }

    /// <summary>A row with a name on the left and a value on the right.</summary>
    public static (Grid Row, TextBlock Value) Row(string name, FrameworkElement icon)
    {
        var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var value = Label(Format.None);
        Grid.SetColumn(value, 2);
        icon.Margin = new Thickness(0, 0, 8, 0);
        grid.Children.Add(icon);
        var label = Label(name, color: Muted);
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);
        grid.Children.Add(value);
        return (grid, value);
    }
}
