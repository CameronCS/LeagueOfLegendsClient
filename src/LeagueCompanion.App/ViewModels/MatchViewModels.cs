using System.Globalization;
using System.Windows.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using LeagueCompanion.App.Services;
using LeagueCompanion.Core.GameData;
using LeagueCompanion.Core.Profile;

namespace LeagueCompanion.App.ViewModels;

/// <summary>An item, spell or rune icon that loads its image in the background.</summary>
public sealed partial class AssetIcon : ObservableObject
{
    public AssetIcon(string name, string? iconPath, AssetImageCache images)
    {
        Name = name;
        _ = LoadAsync(iconPath, images);
    }

    public string Name { get; }

    [ObservableProperty]
    public partial Bitmap? Image { get; set; }

    private async Task LoadAsync(string? path, AssetImageCache images)
    {
        var image = await images.GetAsync(path);
        Dispatcher.UIThread.Post(() => Image = image);
    }
}

/// <summary>Turns ids from match data into icons, using the game data the client serves.</summary>
public sealed class IconFactory(GameDataService gameData, AssetImageCache images)
{
    public ChampionTile? Champion(int id) =>
        gameData.ChampionsById.TryGetValue(id, out var info) ? new ChampionTile(info, images) : null;

    public AssetIcon? Item(int id) =>
        id > 0 && gameData.ItemsById.TryGetValue(id, out var item) ? new AssetIcon(item.Name, item.IconPath, images) : null;

    public AssetIcon? Perk(int id) =>
        id > 0 && gameData.PerksById.TryGetValue(id, out var perk) ? new AssetIcon(perk.Name, perk.IconPath, images) : null;

    public AssetIcon? Spell(long id) =>
        gameData.Spells.FirstOrDefault(s => s.Id == id) is { } spell ? new AssetIcon(spell.Name, spell.IconPath, images) : null;
}

/// <summary>An item slot; Icon is null when the slot is empty.</summary>
public sealed record ItemSlot(AssetIcon? Icon)
{
    public string Tip => Icon?.Name ?? "Empty";
}

/// <summary>One player's line in one game, ready to draw: champion, loadout and numbers.</summary>
public sealed class PlayerStatsRow(PlayerStats stats, IconFactory icons)
{
    public PlayerStats Stats { get; } = stats;

    public ChampionTile? Champion { get; } = icons.Champion(stats.ChampionId);

    public string ChampionName => Champion?.Name ?? "Unknown";

    public string ChampLevelText => Stats.ChampLevel.ToString(CultureInfo.InvariantCulture);

    public AssetIcon? Spell1 { get; } = icons.Spell(stats.Spell1Id);

    public AssetIcon? Spell2 { get; } = icons.Spell(stats.Spell2Id);

    public AssetIcon? Keystone { get; } = icons.Perk(stats.KeystoneId);

    public AssetIcon? SubStyle { get; } = icons.Perk(stats.SubStyleId);

    public IReadOnlyList<ItemSlot> Items { get; } = stats.Items.Select(id => new ItemSlot(icons.Item(id))).ToList();

    public string KdaText => $"{Stats.Kills} / {Stats.Deaths} / {Stats.Assists}";

    public string KdaRatioText => Stats.KdaRatio == "Perfect" ? "Perfect KDA" : $"{Stats.KdaRatio} KDA";

    public string CsText => $"{Stats.CreepScore} CS";

    public string GoldText => Thousands(Stats.Gold);

    public string DamageText => Stats.DamageToChampions.ToString("N0", CultureInfo.InvariantCulture);

    public string VisionText => $"{Stats.VisionScore} vision";

    /// <summary>10389 → "10.4k".</summary>
    internal static string Thousands(int value) =>
        value >= 1000 ? (value / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + "k" : value.ToString(CultureInfo.InvariantCulture);
}

public sealed class GameRow(GameSummary game, IconFactory icons, string agoText, ICommand open)
{
    public GameSummary Game { get; } = game;

    public PlayerStatsRow Player { get; } = new(game.Stats, icons);

    public bool Win => Game.Win;

    public string ResultText => Game.Win ? "Victory" : "Defeat";

    public string Queue => Game.QueueName;

    public string AgoText { get; } = agoText;

    public string DurationText => $"{(int)Game.Duration.TotalMinutes}:{Game.Duration.Seconds:00}";

    /// <summary>Opens the full scoreboard.</summary>
    public ICommand Open { get; } = open;
}

public sealed record ChampionRecordRow(ChampionTile? Champion, ChampionRecord Record)
{
    public string Name => Champion?.Name ?? "Unknown";

    public string GamesText => Record.Games == 1 ? "1 game" : $"{Record.Games} games";

    public string RecordText => Record.RecordText;
}

public sealed class ScoreboardPlayerRow(ScoreboardPlayer player, int maxDamage, IconFactory icons, ICommand openProfile)
{
    public PlayerStatsRow Player { get; } = new(player.Stats, icons);

    public string RiotId { get; } = player.RiotId;

    public string Puuid { get; } = player.Puuid;

    public bool IsFocus { get; } = player.IsFocus;

    /// <summary>0–100, relative to the most damage anyone did this game.</summary>
    public double DamagePercent { get; } = maxDamage > 0 ? 100.0 * player.Stats.DamageToChampions / maxDamage : 0;

    public ICommand OpenProfile { get; } = openProfile;
}

public sealed class ScoreboardTeamRow(ScoreboardTeam team, int maxDamage, IconFactory icons, Func<string, ICommand> openProfile)
{
    public bool Win => team.Win;

    public string Title => $"{(team.Win ? "Victory" : "Defeat")} · {(team.TeamId == 100 ? "Blue" : "Red")} side";

    public string TotalsText => $"{team.Kills} / {team.Deaths} / {team.Assists} · {PlayerStatsRow.Thousands(team.Gold)} gold";

    // The end-of-game screen's data has no Voidgrub count, so it's left out rather than shown as 0.
    public string ObjectivesText =>
        $"Towers {team.Towers} · Inhibitors {team.Inhibitors} · Dragons {team.Dragons} · Barons {team.Barons}"
        + (team.Voidgrubs is { } grubs ? $" · Voidgrubs {grubs}" : "");

    public IReadOnlyList<ChampionTile> Bans { get; } = team.Bans.Select(icons.Champion).OfType<ChampionTile>().ToList();

    public bool HasBans => Bans.Count > 0;

    public IReadOnlyList<ScoreboardPlayerRow> Players { get; } =
        team.Players.Select(p => new ScoreboardPlayerRow(p, maxDamage, icons, openProfile(p.Puuid))).ToList();
}
