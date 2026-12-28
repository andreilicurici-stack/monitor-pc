using System.Globalization;
using System.Xml.Linq;
using Avalonia.Threading;

namespace PcMonitor;

/// <summary>
/// Pictures from the Icons folder. They are plain SVG files limited to rect, circle and path; the colour names
/// "accent", "muted" and "text" stand for the theme colours, so those parts follow the system.
/// </summary>
public static class Icons
{
    private static readonly Dictionary<string, DrawingImage> Cache = [];

    public static DrawingImage Get(string name)
    {
        if (Cache.TryGetValue(name, out var cached)) return cached;
        using var stream = typeof(Icons).Assembly.GetManifestResourceStream(name + ".svg")
            ?? throw new FileNotFoundException("Lipsește imaginea " + name);
        var svg = XDocument.Load(stream).Root!;
        var box = svg.Attribute("viewBox")!.Value.Split(' ').Select(Number).ToArray();
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing { Brush = Brushes.Transparent, Geometry = new RectangleGeometry(new Rect(box[0], box[1], box[2], box[3])) });
        foreach (var e in svg.Elements())
        {
            double A(string attribute) => Number(e.Attribute(attribute)!.Value);
            Geometry shape = e.Name.LocalName switch
            {
                "rect" => new RectangleGeometry(new Rect(A("x"), A("y"), A("width"), A("height"))) { RadiusX = A("rx"), RadiusY = A("rx") },
                "circle" => new EllipseGeometry(new Rect(A("cx") - A("r"), A("cy") - A("r"), 2 * A("r"), 2 * A("r"))),
                _ => Geometry.Parse(e.Attribute("d")!.Value),
            };
            var stroke = e.Attribute("stroke") is { } s ? new Pen(Paint(s.Value), A("stroke-width")) : null;
            group.Children.Add(new GeometryDrawing { Brush = Paint(e.Attribute("fill")!.Value), Pen = stroke, Geometry = shape });
        }
        return Cache[name] = new DrawingImage(group);
    }

    public static Image Image(string name, double size) => new()
    { Source = Get(name), Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };

    private static double Number(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    private static IBrush? Paint(string value) => value switch
    {
        "none" => null, "accent" => Ui.Accent, "muted" => Ui.Muted, "text" => Ui.Text, _ => Brush.Parse(value),
    };
}

/// <summary>A fan whose blades turn at a pace that follows the measured speed.</summary>
public sealed class FanIcon : Grid
{
    private const double Step = .08; // seconds between two pictures
    private static readonly List<FanIcon> Shown = [];
    private static readonly DispatcherTimer Clock = new(TimeSpan.FromSeconds(Step), DispatcherPriority.Background, (_, _) => TurnAll());
    private readonly RotateTransform _turn = new();
    private float? _rpm;

    public FanIcon(double size)
    {
        (Width, Height, VerticalAlignment) = (size, size, VerticalAlignment.Center);
        Children.Add(Icons.Image("ventilator", size));
        var blades = Icons.Image("ventilator-palete", size);
        blades.RenderTransform = _turn;
        blades.RenderTransformOrigin = RelativePoint.Center;
        Children.Add(blades);
        AttachedToVisualTree += (_, _) => Shown.Add(this);
        DetachedFromVisualTree += (_, _) => Shown.Remove(this);
    }

    private bool Turns => _rpm > 0 && Settings.Current.AnimateFans && IsEffectivelyVisible
        && TopLevel.GetTopLevel(this) is Window { IsVisible: true, WindowState: not WindowState.Minimized };

    public void SetSpeed(float? rpm)
    {
        _rpm = rpm;
        if (Turns) Clock.Start(); // stops by itself when nothing on screen turns
    }

    private static void TurnAll()
    {
        bool any = false;
        foreach (var fan in Shown)
        {
            if (!fan.Turns) continue;
            any = true;
            // Slowed down a lot: 1200 RPM is drawn as one turn a second.
            fan._turn.Angle = (fan._turn.Angle + 360 * Step * Math.Clamp(fan._rpm!.Value / 1200, .25, 2)) % 360;
        }
        if (!any) Clock.Stop();
    }
}
