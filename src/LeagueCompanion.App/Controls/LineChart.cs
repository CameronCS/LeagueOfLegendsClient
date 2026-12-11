using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace LeagueCompanion.App.Controls;

/// <param name="Values">One value per entry of <see cref="LineChart.XValues"/>.</param>
public sealed record ChartSeries(string Name, IBrush Stroke, IReadOnlyList<double> Values);

/// <summary>A point event drawn on the baseline (e.g. a dragon), listed in the tooltip at its minute.</summary>
public sealed record ChartMarker(double X, IBrush Fill, string Label);

/// <summary>
/// A small line chart drawn by hand: hairline grid, 2px lines, a crosshair that snaps to the nearest X
/// and one tooltip listing every series there. In <see cref="Diverging"/> mode the single series is a
/// lead around zero, drawn in <see cref="PositiveBrush"/> above and <see cref="NegativeBrush"/> below.
/// </summary>
public sealed class LineChart : Control
{
    // Dark-mode chart tokens (the app is always dark): text and grid one step off the surface.
    private static readonly IBrush TextPrimary = new SolidColorBrush(Color.Parse("#ECEFF4"));
    private static readonly IBrush TextSecondary = new SolidColorBrush(Color.Parse("#9AA6BA"));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.Parse("#243044")), 1);
    private static readonly IPen CrosshairPen = new Pen(new SolidColorBrush(Color.Parse("#5F6B80")), 1);
    private static readonly IBrush TooltipBackground = new SolidColorBrush(Color.Parse("#1A2333"));
    private static readonly Typeface Font = new(FontFamily.Default);

    private const double LeftPad = 52, RightPad = 12, TopPad = 10, BottomPad = 22;
    private const double AxisFontSize = 11, TooltipFontSize = 12;

    public static readonly StyledProperty<IReadOnlyList<ChartSeries>?> SeriesProperty =
        AvaloniaProperty.Register<LineChart, IReadOnlyList<ChartSeries>?>(nameof(Series));

    public static readonly StyledProperty<IReadOnlyList<double>?> XValuesProperty =
        AvaloniaProperty.Register<LineChart, IReadOnlyList<double>?>(nameof(XValues));

    public static readonly StyledProperty<IReadOnlyList<ChartMarker>?> MarkersProperty =
        AvaloniaProperty.Register<LineChart, IReadOnlyList<ChartMarker>?>(nameof(Markers));

    /// <summary>Fixed top of the Y scale, so two charts can share one scale. Null fits the data.</summary>
    public static readonly StyledProperty<double?> YMaxProperty =
        AvaloniaProperty.Register<LineChart, double?>(nameof(YMax));

    public static readonly StyledProperty<bool> DivergingProperty =
        AvaloniaProperty.Register<LineChart, bool>(nameof(Diverging));

    public static readonly StyledProperty<IBrush?> PositiveBrushProperty =
        AvaloniaProperty.Register<LineChart, IBrush?>(nameof(PositiveBrush));

    public static readonly StyledProperty<IBrush?> NegativeBrushProperty =
        AvaloniaProperty.Register<LineChart, IBrush?>(nameof(NegativeBrush));

    /// <summary>The chart's background, used for the ring around dots so they stay legible on lines.</summary>
    public static readonly StyledProperty<IBrush?> SurfaceProperty =
        AvaloniaProperty.Register<LineChart, IBrush?>(nameof(Surface));

    /// <summary>How values read on the axis and in the tooltip, e.g. 10389 → "10.4k".</summary>
    public static readonly StyledProperty<Func<double, string>?> ValueFormatProperty =
        AvaloniaProperty.Register<LineChart, Func<double, string>?>(nameof(ValueFormat));

    private int? _hoverIndex;

    static LineChart()
    {
        AffectsRender<LineChart>(SeriesProperty, XValuesProperty, MarkersProperty, YMaxProperty, DivergingProperty,
            PositiveBrushProperty, NegativeBrushProperty, SurfaceProperty, ValueFormatProperty);
    }

    public IReadOnlyList<ChartSeries>? Series { get => GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }

    public IReadOnlyList<double>? XValues { get => GetValue(XValuesProperty); set => SetValue(XValuesProperty, value); }

    public IReadOnlyList<ChartMarker>? Markers { get => GetValue(MarkersProperty); set => SetValue(MarkersProperty, value); }

    public double? YMax { get => GetValue(YMaxProperty); set => SetValue(YMaxProperty, value); }

    public bool Diverging { get => GetValue(DivergingProperty); set => SetValue(DivergingProperty, value); }

    public IBrush? PositiveBrush { get => GetValue(PositiveBrushProperty); set => SetValue(PositiveBrushProperty, value); }

    public IBrush? NegativeBrush { get => GetValue(NegativeBrushProperty); set => SetValue(NegativeBrushProperty, value); }

    public IBrush? Surface { get => GetValue(SurfaceProperty); set => SetValue(SurfaceProperty, value); }

    public Func<double, string>? ValueFormat { get => GetValue(ValueFormatProperty); set => SetValue(ValueFormatProperty, value); }

    private Rect Plot => new(LeftPad, TopPad, Math.Max(0, Bounds.Width - LeftPad - RightPad), Math.Max(0, Bounds.Height - TopPad - BottomPad));

    private string Format(double value) => ValueFormat?.Invoke(value) ?? value.ToString("N0", CultureInfo.InvariantCulture);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var index = NearestIndex(e.GetPosition(this).X);
        if (index != _hoverIndex)
        {
            _hoverIndex = index;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverIndex = null;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        // Transparent fill so the whole area takes the pointer, not just the painted lines.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        var xs = XValues;
        var series = Series;
        var plot = Plot;
        if (xs is not { Count: > 1 } || series is not { Count: > 0 } || plot.Width < 10 || plot.Height < 10)
            return;

        var (yMin, yMax, ticks) = YScale(series);
        var xMax = xs[^1] > 0 ? xs[^1] : 1;
        double X(double x) => plot.Left + plot.Width * x / xMax;
        double Y(double y) => plot.Bottom - plot.Height * (y - yMin) / (yMax - yMin);

        DrawGrid(context, plot, ticks, Y, xMax, X);

        if (Diverging && series.Count == 1)
            DrawDiverging(context, plot, series[0], xs, X, Y);
        else
            foreach (var s in series)
                context.DrawGeometry(null, LinePen(s.Stroke), Line(s.Values, xs, X, Y));

        DrawMarkers(context, xs, X, Y(Math.Max(yMin, 0)));

        if (_hoverIndex is { } i && i < xs.Count)
            DrawHover(context, plot, i, series, xs, X, Y);
    }

    private (double Min, double Max, IReadOnlyList<double> Ticks) YScale(IReadOnlyList<ChartSeries> series)
    {
        var values = series.SelectMany(s => s.Values).DefaultIfEmpty(0).ToList();
        if (Diverging)
        {
            // Symmetric around zero, fitted to the data: a 5.8k lead gets a ±6k axis, not ±10k.
            var largest = Math.Max(values.Max(v => Math.Abs(v)), 1);
            var step = Nice(largest / 3);
            var extent = Math.Ceiling(largest / step) * step;
            var ticks = new List<double>();
            for (var t = -extent; t <= extent + step / 2; t += step)
                ticks.Add(t);
            return (-extent, extent, ticks);
        }

        var max = Math.Max(YMax ?? values.Max(), 1);
        var stepUp = Nice(max / 4);
        var top = Math.Ceiling(max / stepUp) * stepUp;
        var upTicks = new List<double>();
        for (var t = 0.0; t <= top + stepUp / 2; t += stepUp)
            upTicks.Add(t);
        return (0, top, upTicks);
    }

    /// <summary>Rounds a step up to 1, 2, 2.5 or 5 times a power of ten, so gridlines land on round numbers.</summary>
    internal static double Nice(double step)
    {
        if (step <= 0)
            return 1;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(step)));
        var fraction = step / magnitude;
        return (fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 2.5 ? 2.5 : fraction <= 5 ? 5 : 10) * magnitude;
    }

    private void DrawGrid(DrawingContext context, Rect plot, IReadOnlyList<double> ticks, Func<double, double> y, double xMax, Func<double, double> x)
    {
        foreach (var tick in ticks)
        {
            var py = Math.Round(y(tick)) + 0.5;
            context.DrawLine(GridPen, new Point(plot.Left, py), new Point(plot.Right, py));
            var label = Text(Format(tick), AxisFontSize, TextSecondary);
            context.DrawText(label, new Point(plot.Left - 8 - label.Width, py - label.Height / 2));
        }

        // Minute labels every 5 minutes (every 10 in long games).
        var every = xMax > 45 ? 10 : 5;
        for (var minute = 0; minute <= xMax; minute += every)
        {
            var label = Text($"{minute}m", AxisFontSize, TextSecondary);
            context.DrawText(label, new Point(x(minute) - label.Width / 2, plot.Bottom + 5));
        }
    }

    private void DrawDiverging(DrawingContext context, Rect plot, ChartSeries s, IReadOnlyList<double> xs, Func<double, double> x, Func<double, double> y)
    {
        var zero = y(0);
        var line = Line(s.Values, xs, x, y);
        var area = Area(s.Values, xs, x, y, zero);
        var above = new Rect(plot.Left, plot.Top, plot.Width, Math.Max(0, zero - plot.Top));
        var below = new Rect(plot.Left, zero, plot.Width, Math.Max(0, plot.Bottom - zero));

        foreach (var (clip, brush) in new[] { (above, PositiveBrush ?? s.Stroke), (below, NegativeBrush ?? s.Stroke) })
        {
            using (context.PushClip(clip))
            {
                // A light wash under the line: the area says "who's ahead", the line carries the value.
                using (context.PushOpacity(0.16))
                    context.DrawGeometry(brush, null, area);
                context.DrawGeometry(null, LinePen(brush), line);
            }
        }
    }

    private void DrawMarkers(DrawingContext context, IReadOnlyList<double> xs, Func<double, double> x, double baseline)
    {
        foreach (var marker in Markers ?? [])
            Dot(context, new Point(x(Math.Min(marker.X, xs[^1])), baseline), marker.Fill);
    }

    private void DrawHover(DrawingContext context, Rect plot, int i, IReadOnlyList<ChartSeries> series,
        IReadOnlyList<double> xs, Func<double, double> x, Func<double, double> y)
    {
        var px = Math.Round(x(xs[i])) + 0.5;
        context.DrawLine(CrosshairPen, new Point(px, plot.Top), new Point(px, plot.Bottom));

        foreach (var s in series.Where(s => i < s.Values.Count))
        {
            var brush = Diverging && series.Count == 1
                ? (s.Values[i] >= 0 ? PositiveBrush : NegativeBrush) ?? s.Stroke
                : s.Stroke;
            Dot(context, new Point(px, y(s.Values[i])), brush);
        }

        // Tooltip: the time, then every series' value (value strong, name secondary), then events.
        var rows = new List<(IBrush? Key, FormattedText Value, FormattedText? Name)>();
        var minute = xs[i];
        rows.Add((null, Text(TimeText(minute), TooltipFontSize, TextSecondary), null));
        foreach (var s in series.Where(s => i < s.Values.Count))
        {
            var key = Diverging && series.Count == 1 ? (s.Values[i] >= 0 ? PositiveBrush : NegativeBrush) ?? s.Stroke : s.Stroke;
            var value = Diverging ? (s.Values[i] > 0 ? "+" : "") + Format(s.Values[i]) : Format(s.Values[i]);
            rows.Add((key, Text(value, TooltipFontSize, TextPrimary, FontWeight.SemiBold), Text(s.Name, TooltipFontSize, TextSecondary)));
        }

        var previous = i > 0 ? xs[i - 1] : double.NegativeInfinity;
        foreach (var marker in (Markers ?? []).Where(m => m.X > previous && m.X <= minute))
            rows.Add((marker.Fill, Text(marker.Label, TooltipFontSize, TextPrimary), null));

        const double pad = 8, keyWidth = 12, gap = 6, rowGap = 3;
        var width = rows.Max(r => (r.Key is null ? 0 : keyWidth + gap) + r.Value.Width + (r.Name is null ? 0 : gap + r.Name.Width)) + pad * 2;
        var height = rows.Sum(r => r.Value.Height + rowGap) - rowGap + pad * 2;

        // Beside the crosshair, flipped to the left near the right edge; kept inside the control.
        var left = px + 12 + width > Bounds.Width ? px - 12 - width : px + 12;
        var box = new Rect(Math.Max(0, left), Math.Clamp(plot.Top, 0, Math.Max(0, Bounds.Height - height)), width, height);
        context.DrawRectangle(TooltipBackground, GridPen, box, 6, 6);

        var top = box.Top + pad;
        foreach (var (key, value, name) in rows)
        {
            var cursor = box.Left + pad;
            if (key is not null)
            {
                // A short stroke of the series color, not a filled box.
                var mid = top + value.Height / 2;
                context.DrawLine(LinePen(key), new Point(cursor + 1, mid), new Point(cursor + keyWidth - 1, mid));
                cursor += keyWidth + gap;
            }

            context.DrawText(value, new Point(cursor, top));
            if (name is not null)
                context.DrawText(name, new Point(cursor + value.Width + gap, top));
            top += value.Height + rowGap;
        }
    }

    private int? NearestIndex(double pointerX)
    {
        var xs = XValues;
        var plot = Plot;
        if (xs is not { Count: > 1 } || plot.Width <= 0 || pointerX < plot.Left - 4 || pointerX > plot.Right + 4)
            return null;

        var target = (pointerX - plot.Left) / plot.Width * xs[^1];
        var best = 0;
        for (var i = 1; i < xs.Count; i++)
            if (Math.Abs(xs[i] - target) < Math.Abs(xs[best] - target))
                best = i;
        return best;
    }

    private void Dot(DrawingContext context, Point center, IBrush fill)
    {
        // 8px dot with a 2px ring in the surface color, so it reads where it crosses a line.
        context.DrawEllipse(fill, new Pen(Surface ?? Brushes.Black, 2), center, 4, 4);
    }

    private static IPen LinePen(IBrush brush) => new Pen(brush, 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    private static StreamGeometry Line(IReadOnlyList<double> values, IReadOnlyList<double> xs, Func<double, double> x, Func<double, double> y)
    {
        var geometry = new StreamGeometry();
        using var g = geometry.Open();
        var count = Math.Min(values.Count, xs.Count);
        for (var i = 0; i < count; i++)
        {
            var point = new Point(x(xs[i]), y(values[i]));
            if (i == 0)
                g.BeginFigure(point, false);
            else
                g.LineTo(point);
        }

        if (count > 0)
            g.EndFigure(false);
        return geometry;
    }

    private static StreamGeometry Area(IReadOnlyList<double> values, IReadOnlyList<double> xs, Func<double, double> x, Func<double, double> y, double baseline)
    {
        var geometry = new StreamGeometry();
        using var g = geometry.Open();
        var count = Math.Min(values.Count, xs.Count);
        if (count == 0)
            return geometry;

        g.BeginFigure(new Point(x(xs[0]), baseline), true);
        for (var i = 0; i < count; i++)
            g.LineTo(new Point(x(xs[i]), y(values[i])));
        g.LineTo(new Point(x(xs[count - 1]), baseline));
        g.EndFigure(true);
        return geometry;
    }

    private static string TimeText(double minutes)
    {
        var time = TimeSpan.FromMinutes(minutes);
        return $"{(int)time.TotalMinutes}:{time.Seconds:00}";
    }

    private static FormattedText Text(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Font.FontFamily, FontStyle.Normal, weight), size, brush);
}
