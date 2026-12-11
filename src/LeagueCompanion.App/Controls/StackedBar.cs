using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace LeagueCompanion.App.Controls;

public sealed record BarSegment(double Value, IBrush Fill);

/// <summary>
/// One horizontal bar, optionally split into parts, scaled against <see cref="Max"/> so a list of these
/// shares one axis. Square at the baseline, 4px round at the data end, 2px gaps between parts.
/// </summary>
public sealed class StackedBar : Control
{
    private const double BarHeight = 16, Gap = 2, EndRadius = 4;

    public static readonly StyledProperty<IReadOnlyList<BarSegment>?> SegmentsProperty =
        AvaloniaProperty.Register<StackedBar, IReadOnlyList<BarSegment>?>(nameof(Segments));

    public static readonly StyledProperty<double> MaxProperty =
        AvaloniaProperty.Register<StackedBar, double>(nameof(Max));

    static StackedBar()
    {
        AffectsRender<StackedBar>(SegmentsProperty, MaxProperty);
    }

    public IReadOnlyList<BarSegment>? Segments { get => GetValue(SegmentsProperty); set => SetValue(SegmentsProperty, value); }

    public double Max { get => GetValue(MaxProperty); set => SetValue(MaxProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(0, BarHeight);

    public override void Render(DrawingContext context)
    {
        // Transparent fill so hovering anywhere on the row's bar area shows its tooltip.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        var parts = (Segments ?? []).Where(s => s.Value > 0).ToList();
        if (parts.Count == 0 || Max <= 0 || Bounds.Width <= 0)
            return;

        var top = (Bounds.Height - BarHeight) / 2;
        var x = 0.0;
        for (var i = 0; i < parts.Count; i++)
        {
            var width = Bounds.Width * parts[i].Value / Max;
            var isLast = i == parts.Count - 1;

            // The gap comes out of this part's own width, so the bar's total length stays true to the value.
            var drawn = isLast ? width : Math.Max(0, width - Gap);
            if (drawn > 0)
            {
                var rect = new Rect(x, top, drawn, BarHeight);
                var radius = isLast ? Math.Min(EndRadius, drawn) : 0;
                context.DrawRectangle(parts[i].Fill, null, new RoundedRect(rect, new CornerRadius(0, radius, radius, 0)));
            }

            x += width;
        }
    }
}
