using System.Net;
using System.Text.RegularExpressions;
using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Core.Runes;

/// <summary>A rune tree: its keystones, three rune rows and three shard rows.</summary>
public sealed record RuneTree(
    int Id,
    string Name,
    string? IconPath,
    IReadOnlyList<int> AllowedSubStyles,
    IReadOnlyList<int> Keystones,
    IReadOnlyList<IReadOnlyList<int>> Rows,
    IReadOnlyList<IReadOnlyList<int>> ShardRows,
    IReadOnlyList<int> DefaultPerks,
    int DefaultSubStyle)
{
    internal static RuneTree? From(RuneStyle style)
    {
        var slots = style.Slots ?? [];
        var keystones = slots.FirstOrDefault(s => s.Type == "kKeyStone")?.Perks ?? [];
        var rows = slots.Where(s => s.Type == "kMixedRegularSplashable").Select(s => (IReadOnlyList<int>)(s.Perks ?? [])).ToList();
        var shards = slots.Where(s => s.Type == "kStatMod").Select(s => (IReadOnlyList<int>)(s.Perks ?? [])).ToList();
        if (keystones.Count == 0 || rows.Count == 0)
            return null;

        return new RuneTree(style.Id, style.Name ?? $"Tree {style.Id}", style.IconPath, style.AllowedSubStyles ?? [],
            keystones, rows, shards, style.DefaultPerks ?? [], style.DefaultSubStyle);
    }

    /// <summary>Which of the three rune rows holds <paramref name="perkId"/>, or -1.</summary>
    public int RowOf(int perkId)
    {
        for (var i = 0; i < Rows.Count; i++)
        {
            if (Rows[i].Contains(perkId))
                return i;
        }

        return -1;
    }
}

/// <summary>
/// A rune page being edited. Immutable: each change returns a new draft, following the official client's
/// rules (one keystone, one rune per primary row, two secondary runes from different rows, one shard per row).
/// </summary>
/// <param name="PageId">The page this edits, or null for a new page.</param>
/// <param name="PrimaryRunes">One per primary row; 0 for an empty row.</param>
/// <param name="SecondaryRunes">Up to two, oldest pick first: a third pick replaces the oldest.</param>
/// <param name="Shards">One per shard row; 0 for an empty row.</param>
public sealed record RunePageDraft(
    long? PageId,
    string Name,
    int PrimaryStyleId,
    int Keystone,
    IReadOnlyList<int> PrimaryRunes,
    int SubStyleId,
    IReadOnlyList<int> SecondaryRunes,
    IReadOnlyList<int> Shards)
{
    /// <summary>A new page, filled with the first tree's defaults so it's valid from the start.</summary>
    public static RunePageDraft New(IReadOnlyList<RuneTree> trees, string name)
    {
        var tree = trees[0];
        return FromPerks(null, name, tree.Id, tree.DefaultSubStyle, tree.DefaultPerks, trees);
    }

    /// <summary>Opens an existing page for editing.</summary>
    public static RunePageDraft FromPage(long pageId, string name, int primaryStyleId, int subStyleId, IReadOnlyList<int> perkIds,
        IReadOnlyList<RuneTree> trees) =>
        FromPerks(pageId, name, primaryStyleId, subStyleId, perkIds, trees);

    private static RunePageDraft FromPerks(long? pageId, string name, int primary, int sub, IReadOnlyList<int> perks,
        IReadOnlyList<RuneTree> trees)
    {
        int At(int i) => i < perks.Count ? perks[i] : 0;
        var primaryTree = trees.FirstOrDefault(t => t.Id == primary);
        var rowCount = primaryTree?.Rows.Count ?? 3;
        var shardCount = primaryTree?.ShardRows.Count ?? 3;

        return new RunePageDraft(
            pageId,
            name,
            primary,
            At(0),
            Enumerable.Range(1, rowCount).Select(At).ToList(),
            sub,
            new[] { At(rowCount + 1), At(rowCount + 2) }.Where(id => id > 0).ToList(),
            Enumerable.Range(rowCount + 3, shardCount).Select(At).ToList());
    }

    public RunePageDraft WithName(string name) => this with { Name = name };

    /// <summary>
    /// Switches the primary tree, filling it with that tree's defaults. If the secondary tree is now the
    /// same (or not allowed), it moves to the tree's default secondary too. Shards are kept.
    /// </summary>
    public RunePageDraft WithPrimary(RuneTree tree)
    {
        if (tree.Id == PrimaryStyleId)
            return this;

        var defaults = tree.DefaultPerks;
        int At(int i) => i < defaults.Count ? defaults[i] : 0;
        var keepSecondary = SubStyleId != tree.Id && tree.AllowedSubStyles.Contains(SubStyleId);

        return this with
        {
            PrimaryStyleId = tree.Id,
            Keystone = At(0),
            PrimaryRunes = Enumerable.Range(1, tree.Rows.Count).Select(At).ToList(),
            SubStyleId = keepSecondary ? SubStyleId : tree.DefaultSubStyle,
            SecondaryRunes = keepSecondary ? SecondaryRunes : new[] { At(tree.Rows.Count + 1), At(tree.Rows.Count + 2) }.Where(id => id > 0).ToList(),
        };
    }

    public RunePageDraft WithKeystone(int perkId) => this with { Keystone = perkId };

    public RunePageDraft WithPrimaryRune(int row, int perkId) =>
        this with { PrimaryRunes = PrimaryRunes.Select((id, i) => i == row ? perkId : id).ToList() };

    /// <summary>Switches the secondary tree; its two runes need picking again.</summary>
    public RunePageDraft WithSecondary(RuneTree tree) =>
        tree.Id == SubStyleId || tree.Id == PrimaryStyleId ? this : this with { SubStyleId = tree.Id, SecondaryRunes = [] };

    /// <summary>
    /// Picks a secondary rune. One per row: a rune in a row that already has a pick replaces it; otherwise,
    /// with two picked, the older pick goes.
    /// </summary>
    public RunePageDraft WithSecondaryRune(RuneTree secondaryTree, int perkId)
    {
        var row = secondaryTree.RowOf(perkId);
        if (row < 0 || SecondaryRunes.Contains(perkId))
            return this;

        var kept = SecondaryRunes.Where(id => secondaryTree.RowOf(id) != row).ToList();
        if (kept.Count >= 2)
            kept.RemoveAt(0);
        kept.Add(perkId);
        return this with { SecondaryRunes = kept };
    }

    public RunePageDraft WithShard(int row, int perkId) =>
        this with { Shards = Shards.Select((id, i) => i == row ? perkId : id).ToList() };

    /// <summary>What's still missing before the page can be saved; empty when complete.</summary>
    public IReadOnlyList<string> Missing
    {
        get
        {
            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(Name))
                missing.Add("Give the page a name");
            if (Keystone == 0)
                missing.Add("Pick a keystone");
            for (var i = 0; i < PrimaryRunes.Count; i++)
            {
                if (PrimaryRunes[i] == 0)
                    missing.Add($"Pick a rune in primary row {i + 1}");
            }

            if (SecondaryRunes.Count < 2)
                missing.Add($"Pick {2 - SecondaryRunes.Count} more secondary rune{(SecondaryRunes.Count == 1 ? "" : "s")}");
            if (Shards.Any(id => id == 0))
                missing.Add("Pick all three shards");
            return missing;
        }
    }

    public bool IsComplete => Missing.Count == 0;

    /// <summary>The page as the client stores it. Secondary runes go in row order.</summary>
    public RunePageBody ToBody(RuneTree? secondaryTree)
    {
        var secondary = secondaryTree is null ? SecondaryRunes : SecondaryRunes.OrderBy(secondaryTree.RowOf).ToList();
        return new RunePageBody(Name.Trim(), PrimaryStyleId, SubStyleId, [Keystone, .. PrimaryRunes, .. secondary, .. Shards]);
    }
}

public static partial class RuneText
{
    /// <summary>
    /// Rune descriptions as plain text: the client's markup ("&lt;lol-uikit-tooltipped-keyword …&gt;",
    /// "&lt;font …&gt;") stripped, line breaks kept.
    /// </summary>
    public static string Plain(string? html)
    {
        if (string.IsNullOrEmpty(html))
            return "";
        var text = LineBreak().Replace(html, "\n");
        text = Tag().Replace(text, "");
        return WebUtility.HtmlDecode(text).Trim();
    }

    [GeneratedRegex("<br\\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreak();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();
}
