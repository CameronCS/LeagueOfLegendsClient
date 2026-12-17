using Avalonia.Threading;
using System.Text.Json;
using LeagueCompanion.App.ViewModels;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Endpoints;

namespace LeagueCompanion.App.Services;

public enum ProfileSite { Blitz, OpGg }

/// <summary>Opens a player's page on blitz.gg or op.gg in the default browser, using the region the client is signed in to.</summary>
public sealed class ExternalProfileLinks(LcuClient client, ISocialApi social, BrowserViewModel browser)
{
    // LCU region code -> (op.gg, blitz.gg)
    private static readonly Dictionary<string, (string OpGg, string Blitz)> Regions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["NA"] = ("na", "NA1"), ["EUW"] = ("euw", "EUW1"), ["EUNE"] = ("eune", "EUN1"), ["EUN"] = ("eune", "EUN1"),
        ["KR"] = ("kr", "KR"), ["BR"] = ("br", "BR1"), ["LAN"] = ("lan", "LA1"), ["LAS"] = ("las", "LA2"),
        ["OCE"] = ("oce", "OC1"), ["OC"] = ("oce", "OC1"), ["TR"] = ("tr", "TR1"), ["RU"] = ("ru", "RU"),
        ["JP"] = ("jp", "JP1"), ["SG"] = ("sg", "SG2"), ["PH"] = ("ph", "PH2"), ["TH"] = ("th", "TH2"),
        ["TW"] = ("tw", "TW2"), ["VN"] = ("vn", "VN2"),
    };

    private string? _region;

    /// <summary>Sends a friend request to "Name#Tag".</summary>
    public Task<LcuResult> AddFriendAsync(string? riotId)
    {
        var hash = riotId?.IndexOf('#') ?? -1;
        return riotId is null || hash <= 0
            ? Task.FromResult<LcuResult>(new LcuError(LcuErrorKind.InvalidRequest, "No Riot ID for this player."))
            : social.SendFriendRequestAsync(riotId[..hash], riotId[(hash + 1)..]);
    }

    public async Task OpenAsync(string? riotId, ProfileSite site)
    {
        var hash = riotId?.IndexOf('#') ?? -1;
        if (riotId is null || hash <= 0)
            return;

        var region = await GetRegionAsync();
        var key = region.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        var (opgg, blitz) = Regions.TryGetValue(key, out var found) ? found : Regions["NA"];

        var slug = $"{Uri.EscapeDataString(riotId[..hash])}-{Uri.EscapeDataString(riotId[(hash + 1)..])}";
        var url = site == ProfileSite.OpGg
            ? $"https://op.gg/lol/summoners/{opgg}/{slug}"
            : $"https://blitz.gg/lol/profile/{blitz}/{slug}";

        Dispatcher.UIThread.Post(() => browser.OpenInTab(url));
    }

    private async Task<string> GetRegionAsync()
    {
        if (_region is not null)
            return _region;

        var result = await client.GetRawAsync("/riotclient/region-locale");
        if (result.IsSuccess && result.Value.ValueKind == JsonValueKind.Object
            && result.Value.TryGetProperty("region", out var region) && region.GetString() is { Length: > 0 } code)
            return _region = code;

        return "NA";
    }
}
