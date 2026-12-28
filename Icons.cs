using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Xml.Linq;
using LibreHardwareMonitor.Hardware;

namespace PcMonitor;

/// <summary>
/// Pictures from the Icons folder. They are plain SVG files limited to rect, circle and path; the colour names
/// "accent", "muted" and "text" stand for the theme colours, so those parts follow Windows.
/// </summary>
public static class Icons
{
    private static readonly Dictionary<string, ImageSource> Cache = [];

    public static ImageSource Get(string name)
    {
        if (Cache.TryGetValue(name, out var cached)) return cached;
        using var stream = typeof(Icons).Assembly.GetManifestResourceStream(name + ".svg")
            ?? throw new FileNotFoundException("Lipsește imaginea " + name);
        var svg = XDocument.Load(stream).Root!;
        var box = svg.Attribute("viewBox")!.Value.Split(' ').Select(Number).ToArray();
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(box[0], box[1], box[2], box[3]))));
        foreach (var e in svg.Elements())
        {
            double A(string attribute) => Number(e.Attribute(attribute)!.Value);
            Geometry shape = e.Name.LocalName switch
            {
                "rect" => new RectangleGeometry(new Rect(A("x"), A("y"), A("width"), A("height")), A("rx"), A("rx")),
                "circle" => new EllipseGeometry(new Point(A("cx"), A("cy")), A("r"), A("r")),
                _ => Geometry.Parse(e.Attribute("d")!.Value),
            };
            var stroke = e.Attribute("stroke") is { } s ? new Pen(Paint(s.Value), A("stroke-width")) : null;
            group.Children.Add(new GeometryDrawing(Paint(e.Attribute("fill")!.Value), stroke, shape));
        }
        return Cache[name] = new DrawingImage(group);
    }

    public static Image Image(string name, double size) => new()
    { Source = Get(name), Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };

    public static string For(HardwareType type, string name) => type switch
    {
        HardwareType.Cpu => "cpu",
        HardwareType.GpuAmd or HardwareType.GpuIntel or HardwareType.GpuNvidia => "gpu",
        HardwareType.Memory => "ram",
        HardwareType.Storage => "disc",
        HardwareType.Network => name.Contains("Wi-Fi", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Wireless", StringComparison.OrdinalIgnoreCase) ? "wifi" : "ethernet",
        _ => "placa",
    };

    public static string For(SensorType type, string name) => type switch
    {
        SensorType.Temperature => "s-temperatura",
        SensorType.Load => name.Contains("Space") ? "s-spatiu" : "s-utilizare",
        SensorType.Clock => "s-frecventa",
        SensorType.Power or SensorType.Energy => "s-putere",
        SensorType.Fan or SensorType.Control => "s-ventilator",
        SensorType.Voltage or SensorType.Current => "s-tensiune",
        SensorType.Data or SensorType.SmallData => "s-memorie",
        SensorType.Throughput => name.Contains("Upload") || name.Contains("Write") ? "s-sus" : "s-jos",
        _ => "s-altele",
    };

    private static double Number(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    private static Brush? Paint(string value) => value switch
    {
        "none" => null, "accent" => Ui.Accent, "muted" => Ui.Muted, "text" => Ui.Text,
        _ => new SolidColorBrush((Color)ColorConverter.ConvertFromString(value)),
    };
}

/// <summary>A fan whose blades turn at a pace that follows the measured speed.</summary>
public sealed class FanIcon : Grid
{
    private readonly RotateTransform _turn = new();
    private double _seconds; // per turn; 0 = still
    private float? _rpm;

    public FanIcon(double size)
    {
        (Width, Height, VerticalAlignment) = (size, size, VerticalAlignment.Center);
        Children.Add(Icons.Image("ventilator", size));
        var blades = Icons.Image("ventilator-palete", size);
        blades.RenderTransform = _turn;
        blades.RenderTransformOrigin = new Point(.5, .5);
        Children.Add(blades);
        // WPF keeps animating hidden windows, so the dashboard would use the processor behind the widget.
        IsVisibleChanged += (_, _) => SetSpeed(_rpm);
    }

    public void SetSpeed(float? rpm)
    {
        _rpm = rpm;
        // Slowed down a lot (1200 RPM is drawn as one turn a second) and in steps, so small changes don't restart it.
        double next = !IsVisible || !Settings.Current.AnimateFans || rpm is not > 0 ? 0 : 1 / Math.Clamp(Math.Round(rpm.Value / 300) / 4, .25, 2);
        if (next == _seconds) return;
        _seconds = next;
        if (next == 0) { _turn.BeginAnimation(RotateTransform.AngleProperty, null); return; }
        double from = _turn.Angle % 360;
        var spin = new DoubleAnimation(from, from + 360, TimeSpan.FromSeconds(next)) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(spin, 20);
        _turn.BeginAnimation(RotateTransform.AngleProperty, spin);
    }
}
