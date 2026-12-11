using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Core.Summoner;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.Social;

/// <param name="FromName">"Name#TAG", or null while it's still being looked up.</param>
public sealed record PartyInvite(string Id, string FromPuuid, string? FromName, QueueInfo Queue, bool CanAccept);

/// <summary>Pending party invites sent to me, with accept/decline.</summary>
public sealed class InvitationsService : IDisposable
{
    private readonly ILcuConnection _connection;
    private readonly ISocialApi _api;
    private readonly SummonerNameResolver _names;
    private readonly ILogger<InvitationsService> _logger;
    private readonly Lock _lock = new();

    private List<ReceivedInvitation> _lastDtos = [];

    public InvitationsService(
        ILcuConnection connection, ISocialApi api, SummonerNameResolver names, ILogger<InvitationsService> logger)
    {
        _connection = connection;
        _api = api;
        _names = names;
        _logger = logger;

        _connection.StateChanged += OnConnectionStateChanged;
        _api.InvitationsChanged += Apply;

        if (_connection.State == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }

    /// <summary>Pending invites, oldest first.</summary>
    public IReadOnlyList<PartyInvite> Pending { get; private set; } = [];

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var result = await _api.GetReceivedInvitationsAsync(ct);
        if (result.IsSuccess)
            Apply(result.Value);
        else
            _logger.LogWarning("Couldn't read party invites: {Error}", result.Error);
    }

    public Task<LcuResult> AcceptAsync(PartyInvite invite) =>
        LogFailure(_api.AcceptInvitationAsync(invite.Id), "accept invite");

    public Task<LcuResult> DeclineAsync(PartyInvite invite) =>
        LogFailure(_api.DeclineInvitationAsync(invite.Id), "decline invite");

    public void Dispose()
    {
        _connection.StateChanged -= OnConnectionStateChanged;
        _api.InvitationsChanged -= Apply;
    }

    internal static IReadOnlyList<PartyInvite> ToPending(
        IEnumerable<ReceivedInvitation> dtos, Func<string, string?> lookupName) =>
        dtos.Where(d => d is { State: "Pending", InvitationId: not null, FromPuuid: not null })
            .Select(d => new PartyInvite(
                d.InvitationId!,
                d.FromPuuid!,
                lookupName(d.FromPuuid!),
                Queues.Get(d.GameConfig?.QueueId ?? 0),
                d.CanAcceptInvitation))
            .ToList();

    private void OnConnectionStateChanged(LcuConnectionState state)
    {
        if (state == LcuConnectionState.Connected)
            _ = RefreshAsync();
        else
            Apply([]);
    }

    private void Apply(List<ReceivedInvitation> dtos)
    {
        IReadOnlyList<PartyInvite> pending;
        lock (_lock)
        {
            _lastDtos = dtos;
            pending = Pending = ToPending(dtos, _names.TryGetCached);
        }

        Changed?.Invoke();

        foreach (var invite in pending.Where(i => i.FromName is null))
            _ = ResolveNameAsync(invite.FromPuuid);
    }

    private async Task ResolveNameAsync(string puuid)
    {
        if (await _names.ResolveAsync(puuid) is null)
            return;

        lock (_lock)
            Pending = ToPending(_lastDtos, _names.TryGetCached);
        Changed?.Invoke();
    }

    private async Task<LcuResult> LogFailure(Task<LcuResult> action, string what)
    {
        var result = await action;
        if (!result.IsSuccess)
            _logger.LogWarning("Couldn't {Action}: {Error}", what, result.Error);
        return result;
    }
}
