using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Threading;
using LeagueCompanion.App.Theming;

namespace LeagueCompanion.App.Controls;

/// <summary>
/// The animated layer behind everything, drawn in the active theme's style (see <see cref="BackdropStyle"/>).
/// Animates at up to 30 fps while the window is active; when it's inactive or minimized (say, you're in game)
/// it holds a still frame and costs nothing.
/// </summary>
public sealed class ThemeBackdrop : Control
{
    public static readonly StyledProperty<ThemePalette?> PaletteProperty =
        AvaloniaProperty.Register<ThemeBackdrop, ThemePalette?>(nameof(Palette));

    public static readonly StyledProperty<bool> IsAnimatedProperty =
        AvaloniaProperty.Register<ThemeBackdrop, bool>(nameof(IsAnimated), true);

    private static readonly TimeSpan FrameInterval = TimeSpan.FromSeconds(1 / 30.0);
    private static readonly TimeSpan PausedPoll = TimeSpan.FromMilliseconds(400);

    // The moment shown while still: picked so every style looks composed, not mid-glitch.
    private const double StillTime = 13;

    private TopLevel? _top;
    private bool _scheduled;
    private TimeSpan? _lastTick;
    private double _time = StillTime;
    private Kit? _kit;

    static ThemeBackdrop()
    {
        IsHitTestVisibleProperty.OverrideDefaultValue<ThemeBackdrop>(false);
    }

    public ThemePalette? Palette
    {
        get => GetValue(PaletteProperty);
        set => SetValue(PaletteProperty, value);
    }

    public bool IsAnimated
    {
        get => GetValue(IsAnimatedProperty);
        set => SetValue(IsAnimatedProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PaletteProperty)
        {
            _kit = Palette is { } theme ? new Kit(theme) : null;
            InvalidateVisual();
        }
        else if (change.Property == IsAnimatedProperty)
        {
            if (!IsAnimated)
            {
                _time = StillTime;
                InvalidateVisual();
            }
            ScheduleFrame();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        ScheduleFrame();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _top = null;
    }

    private bool IsPaused =>
        _top is WindowBase { IsActive: false } || _top is Window { WindowState: WindowState.Minimized };

    private void ScheduleFrame()
    {
        if (_scheduled || _top is null || !IsAnimated)
            return;

        _scheduled = true;
        if (IsPaused)
        {
            // Check back now and then instead of asking for frames we won't draw.
            DispatcherTimer.RunOnce(() =>
            {
                _scheduled = false;
                ScheduleFrame();
            }, PausedPoll);
        }
        else
        {
            _top.RequestAnimationFrame(OnFrame);
        }
    }

    private void OnFrame(TimeSpan now)
    {
        _scheduled = false;
        if (_top is null || !IsAnimated)
            return;

        if (_lastTick is { } last)
        {
            var elapsed = now - last;
            if (elapsed < FrameInterval)
            {
                ScheduleFrame();
                return;
            }

            // Capped, so coming back from a pause continues smoothly instead of jumping ahead.
            _time += Math.Min(elapsed.TotalSeconds, 0.1);
        }

        _lastTick = now;
        InvalidateVisual();
        ScheduleFrame();
    }

    public override void Render(DrawingContext context)
    {
        if (_kit is not { } kit || Bounds.Width < 1 || Bounds.Height < 1)
            return;

        var size = Bounds.Size;
        switch (kit.Theme.Backdrop)
        {
            case BackdropStyle.HexGrid:
                DrawHexGrid(context, size, _time, kit);
                break;
            case BackdropStyle.FilmGrain:
                DrawFilmGrain(context, size, _time, kit);
                break;
            case BackdropStyle.NeonFloor:
                DrawNeonFloor(context, size, _time, kit);
                break;
            case BackdropStyle.Aurora:
                DrawAurora(context, size, _time, kit);
                break;
            case BackdropStyle.Embers:
                DrawEmbers(context, size, _time, kit);
                break;
            case BackdropStyle.Petals:
                DrawPetals(context, size, _time, kit);
                break;
        }
    }

    // ================= Ember: heat bed, rising embers =================

    private static void DrawEmbers(DrawingContext ctx, Size size, double t, Kit kit)
    {
        // The forge glow breathing along the bottom edge.
        var bedHeight = size.Height * 0.5;
        using (ctx.PushOpacity(0.8 + 0.2 * Math.Sin(t * 0.9) * Math.Sin(t * 0.37 + 1)))
            ctx.DrawRectangle(kit.HeatBed, null, new Rect(0, size.Height - bedHeight, size.Width, bedHeight));

        for (var i = 0; i < 54; i++)
        {
            var mote = kit.Particles[i];
            var p = Frac(mote.Y + t * (0.018 + mote.Speed * 0.0014)); // 0 at the bed, 1 gone
            var y = size.Height + 10 - p * (size.Height + 30);
            var x = mote.X * size.Width + Math.Sin(t * mote.Freq * 1.4 + mote.Phase) * mote.Amp * (0.4 + p) + p * 36;
            var flicker = 0.55 + 0.45 * Math.Sin(t * (4 + mote.Freq * 6) + mote.Phase);
            var alpha = Math.Clamp((1 - p) * 1.4, 0, 1) * flicker;
            if (alpha < 0.03)
                continue;

            var hot = i % 3 == 0; // a third burn in the energy colour
            var radius = mote.Size * (1 - 0.6 * p);
            using (ctx.PushOpacity(alpha))
            {
                ctx.DrawEllipse(hot ? kit.EnergyGlow : kit.AccentGlow, null, new Point(x, y), radius * 5, radius * 5);
                ctx.DrawLine(hot ? kit.EnergyStreak : kit.AccentStreak, new Point(x, y), new Point(x - 3, y + radius * 5));
                ctx.DrawEllipse(hot ? kit.EnergyBrush : kit.AccentBrush, null, new Point(x, y), radius * 0.7, radius * 0.7);
            }
        }

        ctx.DrawRectangle(kit.Vignette, null, new Rect(size));
    }

    // ================= Sakura: light washes, tumbling petals =================

    private static void DrawPetals(DrawingContext ctx, Size size, double t, Kit kit)
    {
        for (var i = 0; i < 2; i++)
        {
            var cx = size.Width * (0.5 + 0.4 * Math.Sin(t * (0.02 + i * 0.008) + i * 2.3));
            var cy = size.Height * (0.4 + 0.35 * Math.Cos(t * (0.016 + i * 0.006) + i * 1.4));
            var radius = Math.Max(size.Width, size.Height) * (0.38 + 0.08 * i);
            ctx.DrawEllipse(kit.AuroraBlobs[i], null, new Point(cx, cy), radius, radius * 0.7);
        }

        for (var i = 0; i < 44; i++)
        {
            var petal = kit.Particles[i];
            var length = 5 + petal.Size * 3.2;
            var x = Wrap(petal.X * size.Width + t * 7 + Math.Sin(t * petal.Freq + petal.Phase) * petal.Amp * 1.6, size.Width + 60) - 30;
            var y = Wrap(petal.Y * size.Height + t * (12 + petal.Speed * 0.9), size.Height + 60) - 30;

            // Tumbling: spin, plus a squash as it turns edge-on.
            var spin = t * (0.5 + petal.Freq) + petal.Phase;
            var turn = 0.3 + 0.7 * Math.Abs(Math.Cos(t * (0.7 + petal.Freq * 0.5) + petal.Phase));
            var transform = Matrix.CreateRotation(spin) * Matrix.CreateTranslation(x, y);
            using (ctx.PushTransform(transform))
                ctx.DrawEllipse(kit.PetalBrushes[i % kit.PetalBrushes.Length], null, new Point(0, 0), length * 0.5, length * 0.28 * turn);
        }

        ctx.DrawRectangle(kit.Vignette, null, new Rect(size));
    }

    // ================= Hextech: drifting hex grid, scanning sweep, sparks =================

    private const double HexRadius = 34;
    private const int Levels = 4;

    private static void DrawHexGrid(DrawingContext ctx, Size size, double t, Kit kit)
    {
        var w = Math.Sqrt(3) * HexRadius;
        var h = 1.5 * HexRadius;
        var driftY = (t * 6) % (2 * h); // the lattice repeats every two rows, so wrapping is seamless
        var driftX = Math.Sin(t * 0.05) * 12;
        var sweepY = Frac(t / 9) * (size.Height + 400) - 200;
        var reach = Math.Sqrt(size.Width * size.Width + size.Height * size.Height);

        var calm = new StreamGeometry[Levels];
        var hot = new StreamGeometry[Levels];
        var calmCtx = new StreamGeometryContext[Levels];
        var hotCtx = new StreamGeometryContext[Levels];
        for (var i = 0; i < Levels; i++)
        {
            calm[i] = new StreamGeometry();
            hot[i] = new StreamGeometry();
            calmCtx[i] = calm[i].Open();
            hotCtx[i] = hot[i].Open();
        }

        var rows = (int)(size.Height / h) + 4;
        var cols = (int)(size.Width / w) + 3;
        for (var row = -2; row < rows; row++)
        {
            for (var col = -1; col < cols; col++)
            {
                var cx = col * w + ((row & 1) == 1 ? w / 2 : 0) + driftX;
                var cy = row * h - driftY;

                // Brightest near the two ambient glows, faint in between.
                var focus = Math.Max(
                    Near(cx, cy, size.Width * 0.12, size.Height * 0.08, reach * 0.55),
                    Near(cx, cy, size.Width * 0.92, size.Height * 0.95, reach * 0.5));
                AddHex(calmCtx[Level(0.25 + 0.75 * focus)], cx, cy, HexRadius - 1.5);

                var heat = Math.Exp(-Math.Pow((cy - sweepY) / 80, 2));
                if (heat > 0.06)
                    AddHex(hotCtx[Level(heat)], cx, cy, HexRadius - 1.5);
            }
        }

        for (var i = 0; i < Levels; i++)
        {
            calmCtx[i].Dispose();
            hotCtx[i].Dispose();
            ctx.DrawGeometry(null, kit.GridPens[i], calm[i]);
            ctx.DrawGeometry(null, kit.HotPens[i], hot[i]);
        }

        // Sparks: lattice corners that flare and fade.
        for (var n = 0; n < 18; n++)
        {
            var spark = kit.Particles[n];
            var alpha = Math.Pow(Math.Max(0, Math.Sin(t * (0.5 + spark.Speed * 0.04) + spark.Phase)), 8);
            if (alpha < 0.02)
                continue;

            var row = Math.Round((spark.Y * size.Height + driftY) / h);
            var col = Math.Round(spark.X * size.Width / w);
            var cx = col * w + (((int)row & 1) == 1 ? w / 2 : 0) + driftX;
            var cy = row * h - driftY - HexRadius + 1.5; // the hex's top corner
            using (ctx.PushOpacity(alpha))
            {
                ctx.DrawEllipse(kit.EnergyGlow, null, new Point(cx, cy), 14, 14);
                ctx.DrawEllipse(kit.EnergyBrush, null, new Point(cx, cy), 1.8, 1.8);
            }
        }
    }

    private static void AddHex(StreamGeometryContext g, double cx, double cy, double r)
    {
        for (var k = 0; k < 6; k++)
        {
            var angle = Math.PI / 180 * (60 * k - 90);
            var point = new Point(cx + r * Math.Cos(angle), cy + r * Math.Sin(angle));
            if (k == 0)
                g.BeginFigure(point, false);
            else
                g.LineTo(point);
        }
        g.EndFigure(true);
    }

    // ================= Luxe: light shafts, gold dust, film grain, vignette =================

    private const int GrainSize = 200;
    private static WriteableBitmap[]? s_grain;

    private static void DrawFilmGrain(DrawingContext ctx, Size size, double t, Kit kit)
    {
        // Two slow light shafts swaying from the top-left, breathing.
        for (var i = 0; i < 2; i++)
        {
            var angle = -28 + i * 9 + Math.Sin(t * 0.07 + i * 2) * 3;
            var breathe = 0.55 + 0.45 * Math.Sin(t * 0.2 + i * 1.7);
            var origin = new Point(size.Width * (0.08 + i * 0.22), -size.Height * 0.15);
            var transform = Matrix.CreateRotation(Math.PI / 180 * angle) * Matrix.CreateTranslation(origin.X, origin.Y);
            using (ctx.PushTransform(transform))
            using (ctx.PushOpacity(breathe))
                ctx.DrawRectangle(kit.Shaft, null, new Rect(-size.Width * 0.12, 0, size.Width * 0.24, size.Height * 1.8));
        }

        // Gold dust drifting upward.
        for (var n = 0; n < 46; n++)
        {
            var mote = kit.Particles[n];
            var span = size.Height + 40;
            var y = size.Height + 20 - (t * (6 + mote.Speed * 0.6) + mote.Y * span) % span;
            var x = mote.X * size.Width + Math.Sin(t * mote.Freq + mote.Phase) * mote.Amp;
            var edge = Math.Min(1, Math.Min(y / 120, (size.Height - y) / 120 + 0.4));
            var alpha = Math.Clamp(edge, 0, 1) * (0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(t * 1.3 + mote.Phase)));
            if (alpha < 0.02)
                continue;

            using (ctx.PushOpacity(alpha))
            {
                ctx.DrawEllipse(kit.AccentGlow, null, new Point(x, y), mote.Size * 5, mote.Size * 5);
                ctx.DrawEllipse(kit.AccentBrush, null, new Point(x, y), mote.Size * 0.6, mote.Size * 0.6);
            }
        }

        // Grain, flickering at film speed.
        s_grain ??= MakeGrain();
        var frame = (int)(t * 24);
        var bitmap = s_grain[frame % s_grain.Length];
        var ox = frame * 73 % GrainSize;
        var oy = frame * 131 % GrainSize;
        using (ctx.PushOpacity(0.7))
        {
            for (double y = -oy; y < size.Height; y += GrainSize)
                for (double x = -ox; x < size.Width; x += GrainSize)
                    ctx.DrawImage(bitmap, new Rect(x, y, GrainSize, GrainSize));
        }

        ctx.DrawRectangle(kit.Vignette, null, new Rect(size));
    }

    private static WriteableBitmap[] MakeGrain()
    {
        var random = new Random(11);
        var frames = new WriteableBitmap[3];
        var row = new int[GrainSize];
        for (var f = 0; f < frames.Length; f++)
        {
            var bitmap = new WriteableBitmap(new PixelSize(GrainSize, GrainSize), new Vector(96, 96),
                PixelFormat.Bgra8888, AlphaFormat.Premul);
            using (var buffer = bitmap.Lock())
            {
                for (var y = 0; y < GrainSize; y++)
                {
                    for (var x = 0; x < GrainSize; x++)
                    {
                        // Sparse specks, half light and half dark; premultiplied, so a light speck's colour equals its alpha.
                        var alpha = random.Next(100) < 55 ? random.Next(4, 30) : 0;
                        var value = random.Next(2) == 0 ? alpha : 0;
                        row[x] = (alpha << 24) | (value << 16) | (value << 8) | value;
                    }
                    Marshal.Copy(row, 0, buffer.Address + y * buffer.RowBytes, GrainSize);
                }
            }
            frames[f] = bitmap;
        }
        return frames;
    }

    // ================= Neon: perspective floor, scanlines, twinkles, glitches =================

    private static void DrawNeonFloor(DrawingContext ctx, Size size, double t, Kit kit)
    {
        var horizon = size.Height * 0.62;
        var vanish = new Point(size.Width / 2, horizon);

        // Twinkles above the horizon.
        for (var n = 0; n < 32; n++)
        {
            var star = kit.Particles[n];
            var alpha = 0.06 + 0.3 * Math.Pow(0.5 + 0.5 * Math.Sin(t * (0.8 + star.Freq) + star.Phase), 3);
            using (ctx.PushOpacity(alpha))
                ctx.DrawEllipse(kit.TextBrush, null, new Point(star.X * size.Width, star.Y * horizon * 0.95), star.Size * 0.5, star.Size * 0.5);
        }

        // Floor: lines running to the vanishing point...
        ctx.DrawGeometry(null, kit.RayPen, kit.Rays(size, vanish));

        // ...and cross lines rushing toward you, spaced for perspective.
        const int Lines = 14;
        for (var i = 0; i < Lines; i++)
        {
            var z = Frac((i + t * 0.35) / Lines);
            var y = horizon + (size.Height - horizon) * Math.Pow(z, 2.4);
            var pen = kit.FloorPens[Math.Min(kit.FloorPens.Length - 1, (int)(z * kit.FloorPens.Length))];
            ctx.DrawLine(pen, new Point(0, y), new Point(size.Width, y));
        }

        // The horizon burns.
        ctx.DrawRectangle(kit.HorizonGlow, null, new Rect(0, horizon - 60, size.Width, 120));
        ctx.DrawLine(kit.HorizonPen, new Point(0, horizon), new Point(size.Width, horizon));

        // Scanlines, plus a brighter band rolling down like a CRT refresh.
        ctx.DrawGeometry(null, kit.ScanPen, kit.Scanlines(size));
        var band = Frac(t / 7) * (size.Height + 240) - 120;
        ctx.DrawRectangle(kit.RefreshBand, null, new Rect(0, band - 60, size.Width, 120));

        // Glitch bursts: a few colour-split bars for a split second, every few seconds.
        if (Frac(t / 5.3) < 0.035 || Frac(t / 8.7 + 0.37) < 0.02)
        {
            var random = new Random((int)(t * 30));
            for (var i = 0; i < 5; i++)
            {
                var y = random.NextDouble() * size.Height;
                var height = 2 + random.NextDouble() * 12;
                var x = random.NextDouble() * size.Width * 0.5 - size.Width * 0.1;
                var width = size.Width * (0.3 + random.NextDouble() * 0.7);
                ctx.DrawRectangle(random.Next(2) == 0 ? kit.GlitchA : kit.GlitchB, null, new Rect(x, y, width, height));
            }
            ctx.DrawLine(kit.GlitchLinePen, new Point(0, horizon + 3), new Point(size.Width, horizon + 3));
        }
    }

    // ================= Frost: aurora, bokeh, snow =================

    private static void DrawAurora(DrawingContext ctx, Size size, double t, Kit kit)
    {
        for (var i = 0; i < kit.AuroraBlobs.Length; i++)
        {
            var cx = size.Width * (0.5 + 0.42 * Math.Sin(t * (0.021 + i * 0.007) + i * 1.9));
            var cy = size.Height * (0.45 + 0.38 * Math.Cos(t * (0.017 + i * 0.006) + i * 2.6));
            var radius = Math.Max(size.Width, size.Height) * (0.34 + 0.06 * i);
            ctx.DrawEllipse(kit.AuroraBlobs[i], null, new Point(cx, cy), radius, radius * 0.72);
        }

        ctx.DrawRectangle(kit.FrostSheen, null, new Rect(0, 0, size.Width, 180));

        // Bokeh: big soft discs, slowly drifting.
        for (var n = 60; n < 72; n++)
        {
            var disc = kit.Particles[n];
            var x = Wrap(disc.X * size.Width + t * (2 + disc.Speed * 0.2), size.Width + 60) - 30;
            var y = disc.Y * size.Height + Math.Sin(t * disc.Freq * 0.5 + disc.Phase) * 30;
            using (ctx.PushOpacity(0.35 + 0.25 * Math.Sin(t * 0.4 + disc.Phase)))
                ctx.DrawEllipse(kit.EnergyGlow, null, new Point(x, y), 10 + disc.Size * 7, 10 + disc.Size * 7);
        }

        // Snow, falling at a slant.
        for (var n = 0; n < 60; n++)
        {
            var flake = kit.Particles[n];
            var x = Wrap(flake.X * size.Width + t * 9 + Math.Sin(t * flake.Freq + flake.Phase) * flake.Amp, size.Width);
            var y = Wrap(flake.Y * size.Height + t * (10 + flake.Speed), size.Height + 20) - 10;
            var alpha = 0.2 + 0.5 * (0.5 + 0.5 * Math.Sin(t * 2 + flake.Phase));
            using (ctx.PushOpacity(alpha))
                ctx.DrawEllipse(kit.TextBrush, null, new Point(x, y), flake.Size * 0.45, flake.Size * 0.45);
        }
    }

    // ================= Helpers =================

    private static double Frac(double x) => x - Math.Floor(x);

    private static double Wrap(double x, double span) => ((x % span) + span) % span;

    private static double Near(double x, double y, double fx, double fy, double radius) =>
        Math.Clamp(1 - Math.Sqrt((x - fx) * (x - fx) + (y - fy) * (y - fy)) / radius, 0, 1);

    private static int Level(double value) => Math.Clamp((int)(value * Levels), 0, Levels - 1);

    private readonly record struct Particle(double X, double Y, double Speed, double Size, double Phase, double Amp, double Freq);

    /// <summary>Pens, brushes and particles for one theme, built once instead of every frame.</summary>
    private sealed class Kit
    {
        private Size _scanSize;
        private StreamGeometry? _scanlines;

        public Kit(ThemePalette theme)
        {
            Theme = theme;
            var random = new Random(7);
            Particles = Enumerable.Range(0, 80).Select(_ => new Particle(
                X: random.NextDouble(),
                Y: random.NextDouble(),
                Speed: random.NextDouble() * 20,
                Size: 1 + random.NextDouble() * 1.8,
                Phase: random.NextDouble() * Math.PI * 2,
                Amp: 6 + random.NextDouble() * 16,
                Freq: 0.2 + random.NextDouble() * 0.6)).ToArray();

            AccentBrush = Solid(theme.Accent, 1);
            EnergyBrush = Solid(theme.Energy, 1);
            TextBrush = Solid(theme.Text, 1);
            AccentGlow = Dot(theme.Accent, 0.45);
            EnergyGlow = Dot(theme.Energy, 0.4);

            GridPens = Enumerable.Range(0, Levels).Select(i => Pen(theme.Accent, new[] { 0.03, 0.05, 0.075, 0.1 }[i], 1)).ToArray();
            HotPens = Enumerable.Range(0, Levels).Select(i => Pen(theme.Energy, new[] { 0.08, 0.16, 0.26, 0.38 }[i], 1.2)).ToArray();

            Shaft = Linear(new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(1, 0, RelativeUnit.Relative),
                (0, ThemeResources.WithAlpha(theme.Accent, 0)), (0.5, ThemeResources.WithAlpha(theme.Accent, 0.05)),
                (1, ThemeResources.WithAlpha(theme.Accent, 0)));
            Vignette = Radial((0, ThemeResources.WithAlpha(theme.Ink, 0)), (0.62, ThemeResources.WithAlpha(theme.Ink, 0)),
                (1, ThemeResources.WithAlpha(theme.Ink, 0.6)));

            RayPen = new Avalonia.Media.Pen(Linear(new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(0, 1, RelativeUnit.Relative),
                (0, ThemeResources.WithAlpha(theme.Energy, 0)), (1, ThemeResources.WithAlpha(theme.Energy, 0.16))), 1);
            FloorPens = Enumerable.Range(0, 8).Select(i => Pen(theme.Accent, 0.03 + 0.26 * i / 7.0, 1.2)).ToArray();
            HorizonGlow = Linear(new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(0, 1, RelativeUnit.Relative),
                (0, ThemeResources.WithAlpha(theme.Energy, 0)), (0.5, ThemeResources.WithAlpha(theme.Energy, 0.14)),
                (1, ThemeResources.WithAlpha(theme.Energy, 0)));
            HorizonPen = Pen(theme.Energy, 0.55, 1.2);
            ScanPen = Pen(Colors.Black, 0.18, 1);
            RefreshBand = Linear(new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(0, 1, RelativeUnit.Relative),
                (0, ThemeResources.WithAlpha(Colors.White, 0)), (0.5, ThemeResources.WithAlpha(Colors.White, 0.025)),
                (1, ThemeResources.WithAlpha(Colors.White, 0)));
            GlitchA = Solid(theme.Accent, 0.16);
            GlitchB = Solid(theme.Energy, 0.16);
            GlitchLinePen = Pen(theme.Accent, 0.5, 1.2);

            AuroraBlobs =
            [
                Radial((0, ThemeResources.WithAlpha(theme.GlowA, 0.14)), (0.5, ThemeResources.WithAlpha(theme.GlowA, 0.05)), (1, ThemeResources.WithAlpha(theme.GlowA, 0))),
                Radial((0, ThemeResources.WithAlpha(theme.GlowB, 0.13)), (0.5, ThemeResources.WithAlpha(theme.GlowB, 0.05)), (1, ThemeResources.WithAlpha(theme.GlowB, 0))),
                Radial((0, ThemeResources.WithAlpha(theme.Energy, 0.07)), (0.5, ThemeResources.WithAlpha(theme.Energy, 0.025)), (1, ThemeResources.WithAlpha(theme.Energy, 0))),
            ];
            FrostSheen = Linear(new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(0, 1, RelativeUnit.Relative),
                (0, ThemeResources.WithAlpha(theme.Text, 0.05)), (1, ThemeResources.WithAlpha(theme.Text, 0)));

            HeatBed = Linear(new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(0, 1, RelativeUnit.Relative),
                (0, ThemeResources.WithAlpha(theme.GlowA, 0)), (0.6, ThemeResources.WithAlpha(theme.GlowA, 0.07)),
                (1, ThemeResources.WithAlpha(theme.GlowA, 0.2)));
            AccentStreak = Pen(theme.Accent, 0.5, 1);
            EnergyStreak = Pen(theme.Energy, 0.5, 1);
            PetalBrushes =
            [
                Solid(theme.Accent, 0.5),
                Solid(theme.GlowB, 0.4),
                Solid(theme.Energy, 0.45),
            ];
        }

        public ThemePalette Theme { get; }
        public Particle[] Particles { get; }
        public IBrush AccentBrush { get; }
        public IBrush EnergyBrush { get; }
        public IBrush TextBrush { get; }
        public IBrush AccentGlow { get; }
        public IBrush EnergyGlow { get; }
        public IPen[] GridPens { get; }
        public IPen[] HotPens { get; }
        public IBrush Shaft { get; }
        public IBrush Vignette { get; }
        public IPen RayPen { get; }
        public IPen[] FloorPens { get; }
        public IBrush HorizonGlow { get; }
        public IPen HorizonPen { get; }
        public IPen ScanPen { get; }
        public IBrush RefreshBand { get; }
        public IBrush GlitchA { get; }
        public IBrush GlitchB { get; }
        public IPen GlitchLinePen { get; }
        public IBrush[] AuroraBlobs { get; }
        public IBrush FrostSheen { get; }
        public IBrush HeatBed { get; }
        public IPen AccentStreak { get; }
        public IPen EnergyStreak { get; }
        public IBrush[] PetalBrushes { get; }

        private Size _raySize;
        private StreamGeometry? _rays;

        /// <summary>The floor's lines to the vanishing point, rebuilt only when the size changes.</summary>
        public StreamGeometry Rays(Size size, Point vanish)
        {
            if (_rays is not null && _raySize == size)
                return _rays;

            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                var spacing = size.Width * 0.085;
                for (var i = -16; i <= 16; i++)
                {
                    g.BeginFigure(vanish, false);
                    g.LineTo(new Point(vanish.X + i * spacing * 2.2, size.Height + 40));
                    g.EndFigure(false);
                }
            }
            _raySize = size;
            return _rays = geometry;
        }

        /// <summary>Horizontal lines every 3 pixels, rebuilt only when the size changes.</summary>
        public StreamGeometry Scanlines(Size size)
        {
            if (_scanlines is not null && _scanSize == size)
                return _scanlines;

            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                for (var y = 0.5; y < size.Height; y += 3)
                {
                    g.BeginFigure(new Point(0, y), false);
                    g.LineTo(new Point(size.Width, y));
                    g.EndFigure(false);
                }
            }
            _scanSize = size;
            return _scanlines = geometry;
        }

        private static IBrush Solid(Color color, double alpha) => new ImmutableSolidColorBrush(ThemeResources.WithAlpha(color, alpha));

        private static IPen Pen(Color color, double alpha, double thickness) =>
            new ImmutablePen(new ImmutableSolidColorBrush(ThemeResources.WithAlpha(color, alpha)), thickness);

        private static IBrush Dot(Color color, double alpha) => Radial(
            (0, ThemeResources.WithAlpha(color, alpha)), (0.4, ThemeResources.WithAlpha(color, alpha * 0.35)), (1, ThemeResources.WithAlpha(color, 0)));

        private static RadialGradientBrush Radial(params (double Offset, Color Color)[] stops)
        {
            var brush = new RadialGradientBrush();
            foreach (var (offset, color) in stops)
                brush.GradientStops.Add(new GradientStop(color, offset));
            return brush;
        }

        private static LinearGradientBrush Linear(RelativePoint start, RelativePoint end, params (double Offset, Color Color)[] stops)
        {
            var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
            foreach (var (offset, color) in stops)
                brush.GradientStops.Add(new GradientStop(color, offset));
            return brush;
        }
    }
}
