namespace LeagueCompanion.Lcu.Endpoints;

/// <summary>Shows or hides the official client's window. The client process keeps running either way.</summary>
public interface IRiotClientApi
{
    Task<LcuResult> LaunchUxAsync(CancellationToken ct = default);

    Task<LcuResult> KillUxAsync(CancellationToken ct = default);
}

public sealed class RiotClientApi(LcuClient client) : IRiotClientApi
{
    public Task<LcuResult> LaunchUxAsync(CancellationToken ct = default) =>
        client.SendAsync(HttpMethod.Post, "/riotclient/launch-ux", ct: ct);

    public Task<LcuResult> KillUxAsync(CancellationToken ct = default) =>
        client.SendAsync(HttpMethod.Post, "/riotclient/kill-ux", ct: ct);
}
