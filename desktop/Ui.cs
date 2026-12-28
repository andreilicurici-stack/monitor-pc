using Avalonia.Automation;

namespace PcMonitor;

/// <summary>Brushes (coloured by <see cref="Theme"/>) and small building blocks.</summary>
public static class Ui
{
    // Shared: Theme changes their colour and everything drawn with them follows.
    public static readonly SolidColorBrush Page = new(), Card = new(), Raised = new(), Border = new(), Text = new(), Muted = new(),
        Accent = new(), AccentFill = new(), OnAccent = new(), Warning = new(), Critical = new();

    public static TextBlock Label(string text, double size = 13, IBrush? color = null, bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = color ?? Text, TextTrimming = TextTrimming.CharacterEllipsis,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center,
    };

    public static Button IconButton(string icon, string text, Action click, double size, bool showText = false)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Icons.Image(icon, size * .56) } };
        if (showText)
        {
            var label = Label(text);
            label.Margin = new Thickness(8, 0, 0, 0);
            content.Children.Add(label);
        }
        var b = new Button { Content = content, MinWidth = size, Height = size, Classes = { "icon" } };
        if (!showText) Tip(b, text);
        AutomationProperties.SetName(b, text);
        b.Click += (_, _) => click();
        return b;
    }

    // The members below exist under the same names in the Windows version, so that the pages in shared/ui fit both.
    public static void Tip(Control on, string text) => ToolTip.SetTip(on, text);
    public static void Show(object? element, bool visible) => ((Control)element!).IsVisible = visible;

    /// <summary>Writes a value into a row and hides the row while there is none: here a sensor that is missing stays missing.</summary>
    public static void Fill(TextBlock row, SensorType type, float? value)
    {
        row.Text = Format.Value(type, value);
        Show(row.Parent, value is not null);
    }

    public static Border Boxed(Control content) => new() { Child = content, VerticalAlignment = VerticalAlignment.Center };
    public static ProgressBar ThinBar(Thickness margin) => new() { Classes = { "thin" }, Margin = margin, Maximum = 100 };

    public static CheckBox CheckBox(string text, bool on, Action<bool> changed)
    {
        var box = new CheckBox { Content = text, IsChecked = on, Margin = new Thickness(0, 6, 18, 2) };
        box.IsCheckedChanged += (_, _) => changed(box.IsChecked == true);
        return box;
    }

    /// <summary>One of several options, of which one is chosen.</summary>
    public static RadioButton Option(string text, string group, bool on, Action chosen)
    {
        var b = new RadioButton { Content = text, GroupName = group, IsChecked = on, Margin = new Thickness(0, 0, 4, 0), Classes = { "nav" } };
        b.IsCheckedChanged += (_, _) => { if (b.IsChecked == true) chosen(); };
        return b;
    }

    /// <summary>A row with a name on the left and a value on the right.</summary>
    public static (Grid Row, TextBlock Value) Row(string name, Control icon)
    {
        var grid = new Grid { Margin = new Thickness(0, 3, 0, 3), ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var value = Label(Format.None);
        var label = Label(name, color: Muted);
        Grid.SetColumn(label, 1);
        Grid.SetColumn(value, 2);
        icon.Margin = new Thickness(0, 0, 8, 0);
        grid.Children.AddRange([icon, label, value]);
        return (grid, value);
    }
}
