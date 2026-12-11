using System.Collections.Concurrent;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.Summoner;

/// <summary>
/// Turns puuids into Riot IDs ("Name#TAG"). Lobby and champ select only give us puuids, so names are
/// looked up once per player and cached for the session.
/// </summary>
public sealed class SummonerNameResolver(ISummonerApi api, ILogger<SummonerNameResolver> logger)
{
    private readonly ConcurrentDictionary<string, Task<string?>> _cache = new();

    /// <summary>The name if it's already been resolved, otherwise null (and nothing is fetched).</summary>
    public string? TryGetCached(string puuid) =>
        _cache.TryGetValue(puuid, out var task) && task.IsCompletedSuccessfully ? task.Result : null;

    /// <summary>The Riot ID, or null if the lookup failed. Concurrent calls for one puuid share a request.</summary>
    public async Task<string?> ResolveAsync(string puuid)
    {
        var task = _cache.GetOrAdd(puuid, FetchAsync);
        var name = await task;

        // Don't cache failures: the next call should retry. Only remove this exact task, in case a
        // newer attempt has already replaced it.
        if (name is null)
            _cache.TryRemove(KeyValuePair.Create(puuid, task));

        return name;
    }

    private async Task<string?> FetchAsync(string puuid)
    {
        var result = await api.GetSummonerByPuuidAsync(puuid);
        if (!result.IsSuccess)
        {
            logger.LogWarning("Couldn't resolve a player's name: {Error}", result.Error);
            return null;
        }

        return string.IsNullOrEmpty(result.Value.GameName)
            ? null
            : $"{result.Value.GameName}#{result.Value.TagLine}";
    }
}
