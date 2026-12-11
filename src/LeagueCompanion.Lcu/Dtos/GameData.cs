namespace LeagueCompanion.Lcu.Dtos;

// Static game data and inventory. All confirmed against a live client.

/// <summary>One entry of <c>/lol-game-data/assets/v1/champion-summary.json</c>. Id -1 is "None".</summary>
public sealed record ChampionSummary
{
    public int Id { get; init; }

    public string? Name { get; init; }

    public string? Alias { get; init; }

    /// <summary>Class roles: assassin, fighter, mage, marksman, support, tank.</summary>
    public List<string>? Roles { get; init; }

    /// <summary>LCU asset path, e.g. "/lol-game-data/assets/v1/champion-icons/21.png".</summary>
    public string? SquarePortraitPath { get; init; }
}

/// <summary>One entry of <c>/lol-champions/v1/owned-champions-minimal</c>.</summary>
public sealed record OwnedChampion
{
    public int Id { get; init; }

    public bool FreeToPlay { get; init; }

    public ChampionOwnership? Ownership { get; init; }
}

public sealed record ChampionOwnership
{
    public bool Owned { get; init; }

    /// <summary>Unlocked by Xbox Game Pass: playable, but not owned. (Field name from the client's ownership block; unverified live.)</summary>
    public bool XboxGPReward { get; init; }

    /// <summary>Anything else the client sends about ownership (rental, loyalty...); logged to see how Game Pass shows up.</summary>
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? AdditionalData { get; init; }
}

/// <summary>One entry of <c>/lol-game-data/assets/v1/summoner-spells.json</c>.</summary>
public sealed record SummonerSpell
{
    public long Id { get; init; }

    public string? Name { get; init; }

    /// <summary>Modes the spell is allowed in, e.g. "CLASSIC", "ARAM", "KIWI".</summary>
    public List<string>? GameModes { get; init; }

    /// <summary>The summoner level the spell unlocks at, e.g. Flash 7, Ignite 9.</summary>
    public int SummonerLevel { get; init; }

    public string? IconPath { get; init; }

    /// <summary>Plain text, e.g. "Teleports you a short distance toward your cursor."</summary>
    public string? Description { get; init; }
}

/// <summary>One entry of <c>/lol-perks/v1/pages</c>.</summary>
/// <summary>One entry of <c>items.json</c> (863 entries on a live client).</summary>
public sealed record ItemData
{
    public int Id { get; init; }

    public string? Name { get; init; }

    /// <summary>e.g. "/lol-game-data/assets/ASSETS/Items/Icons2D/1001_Class_T1_BootsofSpeed.png". Served as-is.</summary>
    public string? IconPath { get; init; }
}

/// <summary>A rune (<c>perks.json</c>) or a rune tree (<c>perkstyles.json</c> styles).</summary>
public sealed record PerkData
{
    public int Id { get; init; }

    public string? Name { get; init; }

    public string? IconPath { get; init; }

    /// <summary>Contains the client's markup ("&lt;lol-uikit-tooltipped-keyword …&gt;"); strip it before showing.</summary>
    public string? ShortDesc { get; init; }
}

public sealed record PerkStyles
{
    public List<PerkData>? Styles { get; init; }
}

public sealed record RunePage
{
    public long Id { get; init; }

    public string? Name { get; init; }

    /// <summary>The page that will be used for the next game.</summary>
    public bool Current { get; init; }

    public bool IsValid { get; init; }

    /// <summary>False for Riot's preset pages.</summary>
    public bool IsEditable { get; init; }

    public bool IsDeletable { get; init; }

    public int PrimaryStyleId { get; init; }

    public int SubStyleId { get; init; }

    /// <summary>Keystone, 3 primary runes, 2 secondary runes, 3 shards.</summary>
    public List<int>? SelectedPerkIds { get; init; }

    public int Order { get; init; }
}

/// <summary>One entry of <c>/lol-champ-select/v1/skin-carousel-skins</c>.</summary>
public sealed record CarouselSkin
{
    public int Id { get; init; }

    public int ChampionId { get; init; }

    public string? Name { get; init; }

    public bool IsBase { get; init; }

    /// <summary>Owned (or otherwise usable) by me.</summary>
    public bool Unlocked { get; init; }

    public bool Disabled { get; init; }

    /// <summary>Square crop, e.g. /lol-game-data/assets/v1/champion-tiles/103/103001.jpg.</summary>
    public string? TilePath { get; init; }

    public string? SplashPath { get; init; }

    public string? UncenteredSplashPath { get; init; }

    public List<CarouselChroma>? Chromas { get; init; }
}

/// <summary>A chroma of a carousel skin. Selecting one sends its id as the selected skin id.</summary>
public sealed record CarouselChroma
{
    public int Id { get; init; }

    public string? Name { get; init; }

    /// <summary>Hex colours for the swatch, e.g. ["#D9BB5A", "#D9BB5A"].</summary>
    public List<string>? Colors { get; init; }

    public string? ChromaPreviewPath { get; init; }

    public bool Unlocked { get; init; }

    public bool Disabled { get; init; }
}
