using LeagueCompanion.Core.Matchmaking;

namespace LeagueCompanion.Core.Lobby;

/// <summary>An immutable snapshot of the lobby, shaped for the UI.</summary>
/// <param name="Custom">Set for custom games: teams, bots and the lobby name.</param>
/// <param name="MaxPartySize">How many players the party can hold (5 on the Rift, 2 in Arena, 8 in TFT).</param>
/// <param name="ChatRoom">How to join the party's chat room; null if the client didn't say.</param>
/// <param name="Blocks">What the client says stops the party queueing (overlapping roles, timers...), warnings included.</param>
public sealed record LobbyState(
    QueueInfo Queue,
    bool UsesPositions,
    bool CanStartSearch,
    bool CanInvite,
    IReadOnlyList<PartyMember> Members,
    PartyMember? LocalMember,
    CustomLobby? Custom = null,
    int MaxPartySize = 5,
    IReadOnlyList<QueueBlock>? Blocks = null,
    RoomJoin? ChatRoom = null)
{
    public bool IsCustom => Custom is not null;

    public IReadOnlyList<QueueBlock> QueueBlocks => Blocks ?? [];

    /// <summary>Whether my own position picks are complete enough to queue.</summary>
    public bool LocalPositionsComplete =>
        !UsesPositions
        || LocalMember is null
        || LocalMember.FirstPosition == Position.Fill
        || (LocalMember.FirstPosition != Position.Unselected && LocalMember.SecondPosition != Position.Unselected);
}

/// <summary>A chat room to join: its conversation id and pass.</summary>
public sealed record RoomJoin(string Id, string Type, string? Password, LeagueCompanion.Lcu.Dtos.MucJwt? Jwt);

/// <param name="RiotId">"Name#TAG", or null while it's still being looked up.</param>
public sealed record PartyMember(
    string Puuid,
    string? RiotId,
    int Level,
    int IconId,
    bool IsLeader,
    bool IsReady,
    bool IsLocal,
    bool IsBot,
    Position FirstPosition,
    Position SecondPosition,
    int TeamId = 0,
    int BotChampionId = 0,
    string? BotDifficulty = null,
    string? BotPosition = null,
    string? BotUuid = null,
    string? BotInternalName = null,
    string? BotId = null,
    long SummonerId = 0)
{
    /// <summary>Bots: their lane; Unselected for players.</summary>
    public Position BotLane => Positions.FromLcu(BotPosition);
}

/// <summary>A custom game's lobby: its name and who's on which team.</summary>
public sealed record CustomLobby(
    string Name,
    int MapId,
    string? GameMode,
    int TeamSize,
    IReadOnlyList<PartyMember> Team100,
    IReadOnlyList<PartyMember> Team200,
    int LocalTeamId);
