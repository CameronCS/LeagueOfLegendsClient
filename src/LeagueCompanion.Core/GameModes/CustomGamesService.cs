using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.GameModes;

public sealed record CustomGameRow(
    string PartyId,
    string Name,
    string Owner,
    string MapName,
    int Players,
    int MaxPlayers,
    bool HasPassword)
{
    public bool IsFull => MaxPlayers > 0 && Players >= MaxPlayers;

    public string PlayersText => $"{Players}/{MaxPlayers}";
}

/// <summary>The list of open custom games, fetched when asked for (it's long and changes constantly).</summary>
public sealed class CustomGamesService(ILobbyApi api, ILogger<CustomGamesService> logger)
{
    public IReadOnlyList<CustomGameRow> Games { get; private set; } = [];

    public FeatureStatus Status { get; private set; } = FeatureStatus.Available;

    /// <summary>Asks the server for a fresh list, then reads it.</summary>
    public async Task RefreshAsync(CancellationToken ct = default)
    {
        // The refresh call only nudges the server; the list is read either way.
        var refresh = await api.RefreshCustomGamesAsync(ct);
        if (!refresh.IsSuccess)
            logger.LogInformation("Custom games refresh didn't go through: {Error}", refresh.Error);

        var result = await api.GetCustomGamesAsync(ct);
        if (!result.IsSuccess)
        {
            logger.LogWarning("Couldn't list custom games: {Error}", result.Error);
            Status = FeatureStatus.Unavailable($"Couldn't list custom games ({result.Error.Message}).");
            return;
        }

        Games = ToRows(result.Value);
        Status = FeatureStatus.Available;
    }

    /// <summary>Games whose name or owner contains <paramref name="search"/>; joinable ones first.</summary>
    public static IReadOnlyList<CustomGameRow> Filter(IEnumerable<CustomGameRow> games, string? search, bool hidePassworded, bool hideFull) =>
        games.Where(g => string.IsNullOrWhiteSpace(search)
                         || g.Name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)
                         || g.Owner.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(g => !hidePassworded || !g.HasPassword)
            .Where(g => !hideFull || !g.IsFull)
            .OrderBy(g => g.IsFull)
            .ThenBy(g => g.HasPassword)
            .ThenByDescending(g => g.Players)
            .ToList();

    internal static IReadOnlyList<CustomGameRow> ToRows(IEnumerable<CustomGameListing> listings) =>
        listings.Where(l => !string.IsNullOrEmpty(l.PartyId))
            .Select(l => new CustomGameRow(
                l.PartyId!,
                string.IsNullOrWhiteSpace(l.LobbyName) ? "Custom game" : l.LobbyName!.Trim(),
                l.OwnerDisplayName?.Trim() ?? "",
                MapName(l.MapId),
                l.FilledPlayerSlots,
                l.MaxPlayerSlots,
                l.HasPassword))
            .ToList();

    internal static string MapName(int mapId) => mapId switch
    {
        11 => "Summoner's Rift",
        12 => "Howling Abyss",
        22 => "Teamfight Tactics",
        30 => "Arena",
        453 => "Classic Rift",
        _ => $"Map {mapId}",
    };
}
