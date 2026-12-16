using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using LeagueCompanion.App.Services;
using LeagueCompanion.Core.GameData;

namespace LeagueCompanion.App.ViewModels;

/// <summary>A champion with its icon, reused everywhere a champion is shown (grid, team slots, bans).</summary>
public sealed partial class ChampionTile : ObservableObject
{
    public ChampionTile(ChampionInfo info, AssetImageCache images)
    {
        Info = info;
        _ = LoadIconAsync(images);
    }

    public ChampionInfo Info { get; }

    public int Id => Info.Id;

    public string Name => Info.Name;

    [ObservableProperty]
    public partial Bitmap? Icon { get; set; }

    /// <summary>Can be hovered for my current action.</summary>
    [ObservableProperty]
    public partial bool IsSelectable { get; set; }

    /// <summary>Banned in this champ select (drawn greyed and struck through).</summary>
    [ObservableProperty]
    public partial bool IsBanned { get; set; }

    /// <summary>Already locked in by someone this champ select (drawn greyed out).</summary>
    [ObservableProperty]
    public partial bool IsPicked { get; set; }

    /// <summary>Currently hovered by my action.</summary>
    [ObservableProperty]
    public partial bool IsHovered { get; set; }

    private async Task LoadIconAsync(AssetImageCache images)
    {
        var icon = await images.GetAsync(Info.IconPath);
        Dispatcher.UIThread.Post(() => Icon = icon);
    }
}
