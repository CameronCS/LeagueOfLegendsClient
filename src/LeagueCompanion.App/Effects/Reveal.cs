using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using LeagueCompanion.App.Audio;

namespace LeagueCompanion.App.Effects;

/// <summary>
/// Animates an overlay in each time it becomes visible: the element fades in and its child (the card)
/// arrives the way the active theme moves, with an open (and later close) sound. Use on the element whose
/// IsVisible toggles:
/// <c>fx:Reveal.OnShow="True"</c>. Add <c>fx:Reveal.Sound="False"</c> for in-page panels that shouldn't make
/// the overlay open/close sounds.
/// </summary>
public sealed class Reveal : AvaloniaObject
{
    public static readonly AttachedProperty<bool> OnShowProperty =
        AvaloniaProperty.RegisterAttached<Reveal, Visual, bool>("OnShow");

    static Reveal()
    {
        OnShowProperty.Changed.AddClassHandler<Visual>((visual, _) =>
        {
            visual.PropertyChanged -= OnVisualPropertyChanged;
            if (GetOnShow(visual))
                visual.PropertyChanged += OnVisualPropertyChanged;
        });
    }

    public static readonly AttachedProperty<bool> SoundProperty =
        AvaloniaProperty.RegisterAttached<Reveal, Visual, bool>("Sound", defaultValue: true);

    public static bool GetSound(Visual visual) => visual.GetValue(SoundProperty);

    public static void SetSound(Visual visual, bool value) => visual.SetValue(SoundProperty, value);

    public static bool GetOnShow(Visual visual) => visual.GetValue(OnShowProperty);

    public static void SetOnShow(Visual visual, bool value) => visual.SetValue(OnShowProperty, value);

    // Overlays that have been shown, so hiding one at startup (its binding settling) makes no sound.
    private static readonly ConditionalWeakTable<Visual, object> Shown = new();

    private static void OnVisualPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != Visual.IsVisibleProperty || sender is not Visual visual)
            return;

        if (e.NewValue is true)
        {
            Shown.AddOrUpdate(visual, true);
            if (GetSound(visual))
                Sfx.Play(SoundCue.Open);
            _ = PlayAsync(visual);
        }
        else if (Shown.Remove(visual) && GetSound(visual))
        {
            Sfx.Play(SoundCue.Close);
        }
    }

    private static async Task PlayAsync(Visual scrim)
    {
        var motion = MotionProfile.Current;
        var card = (scrim as Decorator)?.Child;
        var animator = card is null ? null : new MotionAnimator(card);

        scrim.Opacity = 0;
        await Tween.RunAsync(scrim, motion.Enter, progress =>
        {
            scrim.Opacity = Ease.OutCubic(Math.Min(1, progress * 2));
            animator?.Enter(progress, 0, motion.OverlayOffsetY, motion.OverlayScale, motion.OverlayBlur, motion);
        });

        scrim.Opacity = 1;
        animator?.Finish();
    }
}
