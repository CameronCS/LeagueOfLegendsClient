namespace LeagueCompanion.App.Audio;

/// <summary>Every sound the app makes.</summary>
public enum SoundCue
{
    // Interface: only in Full mode
    Hover,
    Click,
    Toggle,
    Open,
    Close,
    Navigate,

    // Big moments: Full and Moments modes
    ThemeSwitch,
    QueueStart,
    MatchFound,
    Accept,
    Decline,
    YourTurn,
    LockIn,
    Ban,
    GameStart,
    Victory,
    Defeat,
    Message,
    Invite,
    Error,
}

public static class SoundCueExtensions
{
    /// <summary>True for big moments, which still play when sounds are set to "big moments only".</summary>
    public static bool IsMoment(this SoundCue cue) => cue >= SoundCue.ThemeSwitch;

    /// <summary>The least time between two plays of a cue, so sweeping the mouse over a grid doesn't machine-gun.</summary>
    public static TimeSpan MinInterval(this SoundCue cue) => cue switch
    {
        SoundCue.Hover => TimeSpan.FromMilliseconds(45),
        SoundCue.Click or SoundCue.Toggle => TimeSpan.FromMilliseconds(30),
        _ => TimeSpan.FromMilliseconds(80),
    };
}

/// <summary>Plays sounds from anywhere in the UI without passing the service around. Does nothing until it's set up.</summary>
public static class Sfx
{
    internal static SoundService? Service { get; set; }

    public static void Play(SoundCue cue) => Service?.Play(cue);
}
