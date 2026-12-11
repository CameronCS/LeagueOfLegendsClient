using System.Text.Json;
using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

/// <summary>Hextech crafting: what I have, what I can make with it, and making it.</summary>
public interface ILootApi
{
    Task<LcuResult<List<LootItem>>> GetPlayerLootAsync(CancellationToken ct = default);

    Task<LcuResult<List<LootRecipe>>> GetRecipesAsync(string lootId, CancellationToken ct = default);

    /// <summary>
    /// Runs a recipe <paramref name="repeat"/> times with one loot id per slot, in slot order. The reply
    /// (what was added and removed) comes back raw: its shape isn't relied on to tell success.
    /// </summary>
    Task<LcuResult<JsonElement>> CraftAsync(string recipeName, IReadOnlyList<string> lootIds, int repeat, CancellationToken ct = default);
}

public sealed class LootApi(LcuClient client) : ILootApi
{
    public Task<LcuResult<List<LootItem>>> GetPlayerLootAsync(CancellationToken ct = default) =>
        client.GetAsync<List<LootItem>>("/lol-loot/v1/player-loot", ct);

    public Task<LcuResult<List<LootRecipe>>> GetRecipesAsync(string lootId, CancellationToken ct = default) =>
        client.GetAsync<List<LootRecipe>>($"/lol-loot/v1/recipes/initial-item/{Uri.EscapeDataString(lootId)}", ct);

    public Task<LcuResult<JsonElement>> CraftAsync(string recipeName, IReadOnlyList<string> lootIds, int repeat, CancellationToken ct = default) =>
        client.SendAsync<JsonElement>(HttpMethod.Post,
            $"/lol-loot/v1/recipes/{Uri.EscapeDataString(recipeName)}/craft?repeat={Math.Max(1, repeat)}", lootIds, ct);
}
