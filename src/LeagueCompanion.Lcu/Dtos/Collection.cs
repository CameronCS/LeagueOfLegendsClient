namespace LeagueCompanion.Lcu.Dtos;

// Collection screen data. ChampionDetails comes from static game data and is well known; the skin
// inventory's shape (ownership.owned) is from community docs and not yet confirmed against a live client.

/// <summary><c>/lol-game-data/assets/v1/champions/{id}.json</c>: a champion's title and every skin.</summary>
public sealed record ChampionDetails
{
    public int Id { get; init; }

    public string? Name { get; init; }

    /// <summary>e.g. "the Nine-Tailed Fox".</summary>
    public string? Title { get; init; }

    public List<ChampionSkinData>? Skins { get; init; }
}

public sealed record ChampionSkinData
{
    public int Id { get; init; }

    public string? Name { get; init; }

    /// <summary>The default skin (id = championId * 1000).</summary>
    public bool IsBase { get; init; }

    /// <summary>Full-size splash art, e.g. "/lol-game-data/assets/ASSETS/Characters/Ahri/Skins/Base/Images/ahri_splash_centered_0.jpg".</summary>
    public string? SplashPath { get; init; }

    public string? UncenteredSplashPath { get; init; }

    /// <summary>Square crop used for skin tiles.</summary>
    public string? TilePath { get; init; }

    /// <summary>Tall loading-screen portrait.</summary>
    public string? LoadScreenPath { get; init; }

    public List<ChromaData>? Chromas { get; init; }
}

public sealed record ChromaData
{
    public int Id { get; init; }
}

/// <summary>One entry of <c>/lol-champions/v1/inventories/{summonerId}/champions/{championId}/skins</c>.</summary>
public sealed record InventorySkin
{
    public int Id { get; init; }

    public SkinOwnership? Ownership { get; init; }
}

public sealed record SkinOwnership
{
    public bool Owned { get; init; }
}

// Cosmetics. Static lists are from /lol-game-data (well known); the inventory shape (itemId,
// purchaseDate) is from community docs and not yet confirmed against a live client.

/// <summary>One entry of <c>/lol-inventory/v2/inventory/{type}</c>: something I own.</summary>
public sealed record InventoryItem
{
    public int ItemId { get; init; }

    public string? InventoryType { get; init; }

    /// <summary>e.g. "20231105T123456.000Z": sorts as text, newest last.</summary>
    public string? PurchaseDate { get; init; }
}

/// <summary>A value of <c>/lol-game-data/assets/v1/skins.json</c> (an object keyed by skin id).</summary>
public sealed record SkinJson
{
    public int Id { get; init; }

    public string? Name { get; init; }

    public bool IsBase { get; init; }

    public string? TilePath { get; init; }

    public string? SplashPath { get; init; }

    /// <summary>"kNoRarity", "kEpic", "kLegendary", "kMythic", "kUltimate"...</summary>
    public string? Rarity { get; init; }
}

/// <summary>One entry of <c>/lol-game-data/assets/v1/summoner-icons.json</c>.</summary>
public sealed record SummonerIconJson
{
    public int Id { get; init; }

    public string? Title { get; init; }

    public int YearReleased { get; init; }
}

/// <summary>One entry of <c>/lol-game-data/assets/v1/ward-skins.json</c>.</summary>
public sealed record WardSkinJson
{
    public int Id { get; init; }

    public string? Name { get; init; }

    public string? WardImagePath { get; init; }
}

/// <summary>One entry of <c>/lol-game-data/assets/v1/summoner-emotes.json</c>.</summary>
public sealed record EmoteJson
{
    public int Id { get; init; }

    public string? Name { get; init; }

    public string? InventoryIcon { get; init; }
}

/// <summary>
/// <c>GET /lol-honor-v2/v1/profile</c>: my Honor level (0–5) and progress through it. Shape from community docs,
/// not yet confirmed live.
/// </summary>
public sealed record HonorProfile
{
    public int HonorLevel { get; init; }

    /// <summary>Progress checkpoints reached within the level.</summary>
    public int Checkpoint { get; init; }

    /// <summary>Honor rewards withheld (low honor or a recent penalty).</summary>
    public bool RewardsLocked { get; init; }
}
