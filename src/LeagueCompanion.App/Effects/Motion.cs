using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LeagueCompanion.App.Theming;

namespace LeagueCompanion.App.Effects;

/// <summary>Easing curves: each maps progress 0..1 to eased progress (which may overshoot 1).</summary>
public static class Ease
{
    public static double OutCubic(double p) => 1 - Math.Pow(1 - p, 3);

    public static double OutExpo(double p) => p >= 1 ? 1 : 1 - Math.Pow(2, -10 * p);

    public static double InOutSine(double p) => -(Math.Cos(Math.PI * p) - 1) / 2;

    /// <summary>Overshoots slightly past 1, then settles: a springy landing.</summary>
    public static double OutBack(double p)
    {
        const double c1 = 1.70158;
        const double c3 = c1 + 1;
        return 1 + c3 * Math.Pow(p - 1, 3) + c1 * Math.Pow(p - 1, 2);
    }
}

/// <summary>
/// How things move in a theme: screen changes and overlays entering. Set from the active theme by
/// <see cref="ThemeService"/>; read when an animation starts.
/// </summary>
public sealed record MotionProfile
{
    public required TimeSpan Enter { get; init; }
    public required TimeSpan Exit { get; init; }
    public required Func<double, double> Easing { get; init; }

    // A new screen starts this far off and this scaled, and settles in place.
    public required double OffsetX { get; init; }
    public required double OffsetY { get; init; }
    public required double Scale { get; init; }
    public required double Blur { get; init; }

    // Overlays (profile, collection, ready check...) arrive the same way, with their own amounts.
    public required double OverlayOffsetY { get; init; }
    public required double OverlayScale { get; init; }
    public required double OverlayBlur { get; init; }

    /// <summary>Jitter sideways for the first moments of an entrance, like a glitch.</summary>
    public required bool Glitch { get; init; }

    public static MotionProfile Current { get; set; } = For(ThemeMotion.Sharp);

    public static MotionProfile For(ThemeMotion motion) => motion switch
    {
        ThemeMotion.Elegant => new()
        {
            Enter = TimeSpan.FromMilliseconds(650),
            Exit = TimeSpan.FromMilliseconds(320),
            Easing = Ease.InOutSine,
            OffsetX = 0,
            OffsetY = 0,
            Scale = 1.035,
            Blur = 0,
            OverlayOffsetY = 0,
            OverlayScale = 1.03,
            OverlayBlur = 0,
            Glitch = false,
        },
        ThemeMotion.Bouncy => new()
        {
            Enter = TimeSpan.FromMilliseconds(460),
            Exit = TimeSpan.FromMilliseconds(130),
            Easing = Ease.OutBack,
            OffsetX = 0,
            OffsetY = 0,
            Scale = 0.92,
            Blur = 0,
            OverlayOffsetY = 0,
            OverlayScale = 0.86,
            OverlayBlur = 0,
            Glitch = true,
        },
        ThemeMotion.Fluid => new()
        {
            Enter = TimeSpan.FromMilliseconds(520),
            Exit = TimeSpan.FromMilliseconds(220),
            Easing = Ease.OutCubic,
            OffsetX = 0,
            OffsetY = 26,
            Scale = 0.985,
            Blur = 14,
            OverlayOffsetY = 22,
            OverlayScale = 0.97,
            OverlayBlur = 12,
            Glitch = false,
        },
        _ => new()
        {
            Enter = TimeSpan.FromMilliseconds(300),
            Exit = TimeSpan.FromMilliseconds(140),
            Easing = Ease.OutExpo,
            OffsetX = 34,
            OffsetY = 0,
            Scale = 1,
            Blur = 0,
            OverlayOffsetY = 12,
            OverlayScale = 0.97,
            OverlayBlur = 0,
            Glitch = false,
        },
    };
}

/// <summary>Runs a per-frame callback with progress 0..1 over a duration, in step with the screen's refresh.</summary>
public static class Tween
{
    public static Task RunAsync(Visual anchor, TimeSpan duration, Action<double> step, CancellationToken ct = default)
    {
        var top = TopLevel.GetTopLevel(anchor);
        if (top is null || duration <= TimeSpan.Zero)
        {
            step(1);
            return Task.CompletedTask;
        }

        var done = new TaskCompletionSource();
        TimeSpan? start = null;

        void Frame(TimeSpan now)
        {
            if (ct.IsCancellationRequested)
            {
                done.TrySetResult();
                return;
            }

            start ??= now;
            var progress = Math.Clamp((now - start.Value) / duration, 0, 1);
            step(progress);
            if (progress >= 1)
                done.TrySetResult();
            else
                top.RequestAnimationFrame(Frame);
        }

        step(0);
        top.RequestAnimationFrame(Frame);
        return done.Task;
    }
}

/// <summary>Moves one visual through an entrance or exit: offset, scale, blur and fade.</summary>
internal sealed class MotionAnimator
{
    private readonly Visual _visual;
    private readonly MatrixTransform _transform = new();
    private readonly Random _random = new();
    private bool _blurred;

    public MotionAnimator(Visual visual)
    {
        _visual = visual;
        visual.RenderTransform = _transform;
    }

    public void Enter(double progress, double offsetX, double offsetY, double scale, double blur, MotionProfile motion)
    {
        var eased = motion.Easing(progress);
        var s = scale + (1 - scale) * eased;
        var x = offsetX * (1 - eased);
        var y = offsetY * (1 - eased);
        if (motion.Glitch && progress < 0.35 && _random.Next(3) == 0)
            x += _random.Next(-10, 11);

        _transform.Matrix = Matrix.CreateScale(s, s) * Matrix.CreateTranslation(x, y);
        _visual.Opacity = Ease.OutCubic(Math.Min(1, progress * 1.5));
        SetBlur(blur * (1 - Ease.OutCubic(progress)));
    }

    public void Exit(double progress, MotionProfile motion, double startOpacity)
    {
        var eased = Ease.OutCubic(progress);
        var s = 1 + (1 - motion.Scale) * -0.3 * eased;
        _transform.Matrix = Matrix.CreateScale(s, s)
            * Matrix.CreateTranslation(-motion.OffsetX * 0.35 * eased, -motion.OffsetY * 0.25 * eased);
        _visual.Opacity = startOpacity * (1 - eased);
    }

    /// <summary>Puts the visual back to normal, with no transform, blur or fade left over.</summary>
    public void Finish()
    {
        _visual.RenderTransform = null;
        _visual.Opacity = 1;
        SetBlur(0);
    }

    private void SetBlur(double radius)
    {
        if (radius > 0.5)
        {
            _visual.Effect = new ImmutableBlurEffect(radius);
            _blurred = true;
        }
        else if (_blurred)
        {
            _visual.Effect = null;
            _blurred = false;
        }
    }
}
