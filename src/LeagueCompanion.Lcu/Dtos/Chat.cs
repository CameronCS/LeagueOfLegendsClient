namespace LeagueCompanion.Lcu.Dtos;

/// <summary>
/// One entry of <c>GET /lol-chat/v1/conversations</c>, also pushed on <c>/lol-chat/v1/conversations/{id}</c>.
/// Confirmed against a live client and captures.
/// </summary>
public sealed record ChatConversation
{
    /// <summary>
    /// DMs: the other player's chat id, "{puuid}@eu1.pvp.net" (same as their friend id).
    /// Rooms: "{uuid}@lol-champ-select.eu1.pvp.net", "{uuid}@lol-pre-game…" (lobby), "{gameId}-eog@lol-post-game…".
    /// </summary>
    public string? Id { get; init; }

    /// <summary>"chat" (DM), "championSelect", "customGame", "postGame"… Lobby rooms weren't seen with a type yet.</summary>
    public string? Type { get; init; }

    /// <summary>For DMs, the other player's Riot ID.</summary>
    public string? GameName { get; init; }

    public string? GameTag { get; init; }

    public int UnreadMessageCount { get; init; }

    public bool IsMuted { get; init; }
}

/// <summary>A message in a conversation; pushed on <c>/lol-chat/v1/conversations/{id}/messages/{messageId}</c>.</summary>
public sealed record ChatMessageDto
{
    /// <summary>"1794166685629:27" for server messages, "m_ae6162f2800005e8" for ones the client made locally.</summary>
    public string? Id { get; init; }

    /// <summary>"chat" in DMs, "groupchat" in rooms, "system" for notices like joined_room / left_room.</summary>
    public string? Type { get; init; }

    public string? Body { get; init; }

    /// <summary>Sender. Use this, not FromId, which is sometimes a bare puuid and sometimes "{puuid}@eu1.pvp.net".</summary>
    public string? FromPuuid { get; init; }

    /// <summary>ISO 8601, e.g. "2026-11-08T19:38:24.394Z". Kept as text so one odd value can't fail a whole list.</summary>
    public string? Timestamp { get; init; }

    /// <summary>True for messages from before this client session.</summary>
    public bool IsHistorical { get; init; }
}

/// <summary>A member of a room; pushed on <c>/lol-chat/v1/conversations/{id}/participants/{pid}</c>.</summary>
public sealed record ChatParticipant
{
    public string? Puuid { get; init; }

    /// <summary>Empty when the client hides names (e.g. ranked champ select).</summary>
    public string? GameName { get; init; }

    public string? GameTag { get; init; }
}
