using System.Globalization;
using System.Text;

namespace LeagueCompanion.Core.Matchmaking;

/// <summary>Something that stops (or slows) the party from queueing: a dodge timer, overlapping roles...</summary>
/// <param name="Title">Short, e.g. "Dodge timer".</param>
/// <param name="Detail">What it means or what to do about it.</param>
/// <param name="Until">When it runs out, for a countdown; null if it doesn't run out by itself.</param>
/// <param name="BlocksQueue">False for warnings: shown, but Find Match still works.</param>
/// <param name="SummonerId">The player it's on, when the client says (search errors); 0 otherwise.</param>
/// <param name="Puuids">The players it's on, when the client says (lobby restrictions).</param>
public sealed record QueueBlock(
    string Code,
    string Title,
    string Detail,
    DateTimeOffset? Until,
    bool BlocksQueue,
    long SummonerId = 0,
    IReadOnlyList<string>? Puuids = null)
{
    public bool IsActive(DateTimeOffset now) => Until is not { } until || until > now;
}

/// <summary>Turns the client's restriction codes and search errors into something a player can read.</summary>
public static class QueueBlocks
{
    /// <summary>From the lobby's <c>restrictions</c> (blocking) or <c>warnings</c> (not).</summary>
    public static QueueBlock FromRestriction(
        string? code, IReadOnlyList<string> puuids, IReadOnlyDictionary<string, string> args, DateTimeOffset? until, bool blocks)
    {
        code ??= "UnknownRestriction";
        var (title, detail) = code switch
        {
            "QPPartyPositionCoverageRestriction" =>
                ("Pick different roles", "Party members' roles overlap. Change positions so each of you can get a different role."),
            "QPPlayerScarcePositionsNotAvailableRestriction" or "QPScarcePositionsNotAvailableRestriction" =>
                ("Role not available", "One of the picked roles can't be queued for right now. Try another position."),
            "PlayerDodgeRestriction" or "QueueDodger" =>
                ("Dodge timer", "Someone left champ select recently and has to wait before queueing again."),
            "PlayerTimedRestriction" =>
                ("Queue timer", "A player has to wait before queueing again."),
            "PlayerLeaverBustedRestriction" =>
                ("Leaver penalty", "A player has a leaver penalty: there's a wait before each search."),
            "PlayerLeaverQueueLockoutRestriction" =>
                ("Queue lockout", "A player is locked out of queueing after leaving games."),
            "PlayerLeaverTaintedWarningRestriction" =>
                ("Leaver warning", "A player left a recent game. Leaving again brings a penalty."),
            "PlayerBannedRestriction" or "PlayerRankedSuspensionRestriction" =>
                ("Suspended", "A player is suspended from this queue."),
            "PlayerInGameRestriction" =>
                ("Still in a game", "A player is still in a game."),
            "PlayerLevelRestriction" or "PlayerMinLevelRestriction" =>
                ("Level too low", Arg(args, "minLevel") is { } min
                    ? $"This queue needs summoner level {min}."
                    : "A player's summoner level is too low for this queue."),
            "PlayerMaxLevelRestriction" =>
                ("Level too high", "A player's level is too high for this queue."),
            "PlayerAvailableChampionRestriction" =>
                ("Not enough champions", Arg(args, "minChampions") is { } min
                    ? $"This queue needs {min} champions owned."
                    : "A player doesn't own enough champions for this queue."),
            "PrerequisiteQueuesNotPlayedRestriction" =>
                ("Unlock it first", "A player needs to play more games before this queue unlocks."),
            "TeamDivisionRestriction" or "TeamSkillRestriction" or "TeamHighMMRMaxSizeRestriction" =>
                ("Ranks too far apart", "The party's ranks are too far apart to queue together here."),
            "TeamMaxSizeRestriction" =>
                ("Party too big", "Too many players for this queue."),
            "TeamMinSizeRestriction" =>
                ("Party too small", "This queue needs more players in the party."),
            "QueueDisabled" or "QueueUnsupported" =>
                ("Queue unavailable", "This queue is turned off right now."),
            "PlayerMinorRestriction" =>
                ("Play time limit", "A player has reached their play time limit."),
            "GameVersionMismatch" or "GameVersionMissing" or "GameVersionNotSupported" =>
                ("Patch mismatch", "Someone's game needs updating before you can queue."),
            "SeasonVersionLockout" =>
                ("Season break", "Ranked is locked while the season rolls over."),
            _ => (Humanize(code.EndsWith("Restriction", StringComparison.Ordinal) ? code[..^"Restriction".Length] : code),
                "The client won't queue this party yet."),
        };
        return new QueueBlock(code, title, detail, until, blocks, Puuids: puuids);
    }

    /// <summary>From the search's <c>errors</c>.</summary>
    public static QueueBlock FromSearchError(string? type, string? message, long summonerId, DateTimeOffset? until)
    {
        type ??= "UNKNOWN";
        var (title, detail) = type switch
        {
            "QUEUE_DODGER" => ("Dodge timer", "Left champ select recently, so queueing is on hold until the timer runs out."),
            "LEAVER_BUSTED" => ("Leaver penalty", "Left or went AFK in a recent game, so there's a wait before searching."),
            "QUEUE_LOCKOUT" or "LEAVER_BUSTER_QUEUE_LOCKOUT" => ("Queue lockout", "Locked out of queueing after leaving games."),
            "RANKED_RESTRICTED" or "RANKED_RESTRICTION" => ("Ranked restricted", "Can't play ranked right now: play normal games first."),
            "RANKED_MIN_LEVEL" => ("Level too low", "Ranked needs a higher summoner level."),
            _ => (Humanize(type), string.IsNullOrWhiteSpace(message) ? "The client couldn't start the search." : message!),
        };
        return new QueueBlock(type, title, detail, until, true, summonerId);
    }

    /// <summary>"QUEUE_DODGER" → "Queue dodger"; "PlayerTimed" → "Player timed".</summary>
    internal static string Humanize(string code)
    {
        var text = new StringBuilder();
        for (var i = 0; i < code.Length; i++)
        {
            var ch = code[i];
            if (ch == '_')
            {
                text.Append(' ');
                continue;
            }
            if (i > 0 && char.IsUpper(ch) && char.IsLower(code[i - 1]))
                text.Append(' ');
            text.Append(char.ToLowerInvariant(ch));
        }
        var result = text.ToString().Trim();
        return result.Length == 0 ? "Can't queue" : char.ToUpper(result[0], CultureInfo.InvariantCulture) + result[1..];
    }

    private static string? Arg(IReadOnlyDictionary<string, string> args, string key) =>
        args.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
}
