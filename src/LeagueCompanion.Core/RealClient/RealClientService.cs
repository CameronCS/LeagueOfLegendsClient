using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.RealClient;

/// <summary>Shows or hides the official client's window.</summary>
public sealed class RealClientService
{
    private readonly IRiotClientApi _api;
    private readonly ILogger<RealClientService> _logger;

    public RealClientService(IRiotClientApi api, ILogger<RealClientService> logger)
    {
        _api = api;
        _logger = logger;
    }

    public async Task<LcuResult> ShowAsync(CancellationToken ct = default)
    {
        var result = await _api.LaunchUxAsync(ct);
        if (!result.IsSuccess)
            _logger.LogWarning("Couldn't show the League client: {Error}", result.Error);
        return result;
    }

    public async Task<LcuResult> HideAsync(CancellationToken ct = default)
    {
        var result = await _api.KillUxAsync(ct);
        if (!result.IsSuccess)
            _logger.LogWarning("Couldn't hide the League client: {Error}", result.Error);
        return result;
    }
}
