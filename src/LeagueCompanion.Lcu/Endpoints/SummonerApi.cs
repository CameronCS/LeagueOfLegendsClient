using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

public interface ISummonerApi
{
    Task<LcuResult<SummonerProfile>> GetCurrentSummonerAsync(CancellationToken ct = default);

    Task<LcuResult<SummonerProfile>> GetSummonerByPuuidAsync(string puuid, CancellationToken ct = default);

    /// <summary>Raised when the client pushes an update, e.g. a level-up after a game.</summary>
    event Action<SummonerProfile>? CurrentSummonerChanged;
}

public sealed class SummonerApi : ISummonerApi
{
    private const string CurrentSummonerPath = "/lol-summoner/v1/current-summoner";

    private readonly LcuClient _client;

    public SummonerApi(LcuClient client)
    {
        _client = client;
        _client.Subscribe<SummonerProfile>(CurrentSummonerPath, summoner =>
        {
            if (summoner is not null)
                CurrentSummonerChanged?.Invoke(summoner);
        });
    }

    public event Action<SummonerProfile>? CurrentSummonerChanged;

    public Task<LcuResult<SummonerProfile>> GetCurrentSummonerAsync(CancellationToken ct = default) =>
        _client.GetAsync<SummonerProfile>(CurrentSummonerPath, ct);

    public Task<LcuResult<SummonerProfile>> GetSummonerByPuuidAsync(string puuid, CancellationToken ct = default) =>
        _client.GetAsync<SummonerProfile>($"/lol-summoner/v2/summoners/puuid/{Uri.EscapeDataString(puuid)}", ct);
}
