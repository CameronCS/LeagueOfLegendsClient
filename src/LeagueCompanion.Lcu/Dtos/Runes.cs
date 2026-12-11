namespace LeagueCompanion.Lcu.Dtos;

/// <summary>
/// A rune tree from <c>GET /lol-perks/v1/styles</c> (5 on a live client). Its slots are, in order: one
/// kKeyStone row, three kMixedRegularSplashable rows (also what a secondary tree picks from), and three
/// kStatMod rows (the shards).
/// </summary>
public sealed record RuneStyle
{
    public int Id { get; init; }

    public string? Name { get; init; }

    public string? IconPath { get; init; }

    /// <summary>Trees this one can take as its secondary.</summary>
    public List<int>? AllowedSubStyles { get; init; }

    public List<RuneSlot>? Slots { get; init; }

    /// <summary>A full valid selection for this tree as primary: keystone, 3 runes, 2 secondary runes, 3 shards.</summary>
    public List<int>? DefaultPerks { get; init; }

    public int DefaultSubStyle { get; init; }
}

public sealed record RuneSlot
{
    /// <summary>"kKeyStone", "kMixedRegularSplashable" or "kStatMod".</summary>
    public string? Type { get; init; }

    public List<int>? Perks { get; init; }
}

/// <summary>
/// <c>GET /lol-perks/v1/inventory</c>, e.g. {"canAddCustomPage":true,"customPageCount":0,"ownedPageCount":25}
/// on a live client.
/// </summary>
public sealed record RuneInventory
{
    public int OwnedPageCount { get; init; }

    /// <summary>The client's own answer to "may I make another page"; null on clients that don't send it.</summary>
    public bool? CanAddCustomPage { get; init; }
}

/// <summary>What to save as a rune page (create or update).</summary>
/// <param name="SelectedPerkIds">Keystone, 3 primary runes, 2 secondary runes, 3 shards, in that order.</param>
public sealed record RunePageBody(string Name, int PrimaryStyleId, int SubStyleId, IReadOnlyList<int> SelectedPerkIds);
