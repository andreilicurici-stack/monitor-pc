using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PcMonitor;

/// <summary>Line chart of the last minute for one measure, with a crosshair and value on hover.</summary>
public sealed class HistoryChart : FrameworkElement
{
    public const int Capacity = 60;
    private readonly List<(DateTime Time, float? Value)> _points = [];
    private readonly Func<float, string> _format;
    private readonly float? _fixedMax;
    private double? _hoverX;

    private static readonly Pen Line = new(Ui.Accent, 2) { LineJoin = PenLineJoin.Round };
    private static readonly Pen Grid = new(Ui.Border, 1);
    private static readonly Pen Cross = new(Ui.Muted, 1);
    private static readonly Pen Ring = new(Ui.Card, 2);
    private static readonly Typeface Face = new("Segoe UI");

    /// <param name="fixedMax">Top of the axis; null scales to the data (transfer rates).</param>
    public HistoryChart(Func<float, string> format, float? fixedMax)
    {
        (_format, _fixedMax) = (format, fixedMax);
        Height = 62;
        MouseMove += (_, e) => { _hoverX = e.GetPosition(this).X; InvalidateVisual(); };
        MouseLeave += (_, _) => { _hoverX = null; InvalidateVisual(); };
    }

    public void Add(float? value)
    {
        _points.Add((DateTime.Now, value));
        if (_points.Count > Capacity) _points.RemoveAt(0);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 10) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); // makes the whole area hoverable
        double max = _fixedMax ?? Math.Max(1000, _points.Max(p => p.Value) * 1.15 ?? 1000);
        dc.DrawLine(Grid, new Point(0, h - .5), new Point(w, h - .5));
        dc.DrawLine(Grid, new Point(0, Math.Round(h / 2) + .5), new Point(w, Math.Round(h / 2) + .5));

        double X(int i) => w - 4 - (_points.Count - 1 - i) * (w - 8) / (Capacity - 1);
        double Y(float v) => h - 1 - Math.Clamp(v / max, 0, 1) * (h - 6);

        for (int i = 0; i < _points.Count; i++)
        {
            if (_points[i].Value is null) continue;
            int start = i;
            while (i + 1 < _points.Count && _points[i + 1].Value is not null) i++;
            var line = new StreamGeometry();
            var area = new StreamGeometry();
            using (var l = line.Open())
            using (var a = area.Open())
            {
                l.BeginFigure(new Point(X(start), Y(_points[start].Value!.Value)), false, false);
                a.BeginFigure(new Point(X(start), h), true, true);
                for (int j = start; j <= i; j++)
                {
                    var p = new Point(X(j), Y(_points[j].Value!.Value));
                    if (j > start) l.LineTo(p, true, true);
                    a.LineTo(p, false, false);
                }
                a.LineTo(new Point(X(i), h), false, false);
            }
            dc.DrawGeometry(Ui.AccentFill, null, area);
            dc.DrawGeometry(null, Line, line);
        }
        if (_hoverX is { } hx && _points.Count > 0) DrawHover(dc, hx, w, h, X, Y);
    }

    private void DrawHover(DrawingContext dc, double hx, double w, double h, Func<int, double> x, Func<float, double> y)
    {
        int i = Enumerable.Range(0, _points.Count).MinBy(k => Math.Abs(x(k) - hx));
        if (_points[i].Value is not { } v) return;
        dc.DrawLine(Cross, new Point(x(i), 0), new Point(x(i), h));
        dc.DrawEllipse(Ui.Accent, Ring, new Point(x(i), y(v)), 5, 5);
        var text = new FormattedText($"{_format(v)}  {_points[i].Time:HH:mm:ss}", CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, Face, 12, Ui.Text, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double tw = text.Width + 14, tx = x(i) + 10 + tw > w ? x(i) - 10 - tw : x(i) + 10;
        dc.DrawRoundedRectangle(Ui.Raised, Grid, new Rect(Math.Max(0, tx), 2, tw, text.Height + 6), 4, 4);
        dc.DrawText(text, new Point(Math.Max(0, tx) + 7, 5));
    }
}
