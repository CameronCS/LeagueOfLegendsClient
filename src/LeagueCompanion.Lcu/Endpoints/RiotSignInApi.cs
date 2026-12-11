using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

/// <summary>
/// Sign-in status and window control on the Riot Client's own API (not the League client's).
/// We never send credentials: the player signs in through Riot's own window.
/// </summary>
public interface IRiotSignInApi
{
    /// <summary>
    /// 404 "Invalid URI format" while the Riot Client runs in background mode: that mode only serves a
    /// handful of endpoints and doesn't load the sign-in plugin.
    /// </summary>
    Task<LcuResult<RsoSession>> GetSessionAsync(CancellationToken ct = default);

    /// <summary>Brings the Riot Client window (e.g. its sign-in screen) to the front.</summary>
    Task<LcuResult> ShowWindowAsync(CancellationToken ct = default);
}

/// <param name="riotClient">An <see cref="LcuClient"/> watching the Riot Client's lockfile.</param>
public sealed class RiotSignInApi(LcuClient riotClient) : IRiotSignInApi
{
    public Task<LcuResult<RsoSession>> GetSessionAsync(CancellationToken ct = default) =>
        riotClient.GetAsync<RsoSession>("/rso-auth/v1/session", ct);

    public Task<LcuResult> ShowWindowAsync(CancellationToken ct = default) =>
        riotClient.SendAsync(HttpMethod.Post, "/riot-client-lifecycle/v1/show", ct: ct);
}
