using Avalonia;
using Avalonia.Animation;
using LeagueCompanion.App.Audio;

namespace LeagueCompanion.App.Effects;

/// <summary>
/// Screen-to-screen transition that moves the way the active theme does: Hextech slides in sharp,
/// Luxe settles from a slow zoom, Neon pops with a glitch, Frost floats up out of a blur.
/// </summary>
public sealed class ThemedPageTransition : IPageTransition
{
    public async Task Start(Visual? from, Visual? to, bool forward, CancellationToken cancellationToken)
    {
        if ((to ?? from) is not { } anchor)
            return;

        if (from is not null && to is not null)
            Sfx.Play(SoundCue.Navigate);

        var motion = MotionProfile.Current;
        var exit = from is null ? null : new MotionAnimator(from);
        var enter = to is null ? null : new MotionAnimator(to);
        var startOpacity = from?.Opacity ?? 1;
        if (to is not null)
            to.IsVisible = true;

        var total = motion.Enter > motion.Exit ? motion.Enter : motion.Exit;
        await Tween.RunAsync(anchor, total, progress =>
        {
            var elapsed = total * progress;
            exit?.Exit(Part(elapsed, motion.Exit), motion, startOpacity);
            enter?.Enter(Part(elapsed, motion.Enter), motion.OffsetX, motion.OffsetY, motion.Scale, motion.Blur, motion);
        }, cancellationToken);

        // When cancelled, a newer transition has taken over these visuals and will finish them.
        if (cancellationToken.IsCancellationRequested)
            return;

        enter?.Finish();
        if (from is not null)
        {
            exit!.Finish();
            from.IsVisible = false;
        }
    }

    private static double Part(TimeSpan elapsed, TimeSpan duration) =>
        duration <= TimeSpan.Zero ? 1 : Math.Clamp(elapsed / duration, 0, 1);
}
