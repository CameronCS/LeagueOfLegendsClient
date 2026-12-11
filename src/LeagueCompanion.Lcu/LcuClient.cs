using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;
using LeagueCompanion.Lcu.Connection;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Lcu;

/// <summary>
/// Owns the connection to the League client (or the Riot Client, which has the same kind of API): finds the lockfile, connects, reconnects after
/// restarts, and is the single place HTTP requests and WebSocket events go through.
/// Endpoint wrappers (e.g. <see cref="Endpoints.GameflowApi"/>) build on top of this.
/// </summary>
public sealed class LcuClient : ILcuConnection
{
    private readonly LcuOptions _options;
    private readonly LockfileReader _lockfileReader;
    private readonly ILogger<LcuClient> _logger;
    private readonly TimeProvider _time;

    private volatile LcuSession? _session;
    private volatile LcuConnectionState _state = LcuConnectionState.WaitingForClient;

    public LcuClient(LcuOptions options, ILogger<LcuClient> logger, TimeProvider? timeProvider = null)
    {
        _options = options;
        _lockfileReader = new LockfileReader(options.LockfilePath);
        _logger = logger;
        _time = timeProvider ?? TimeProvider.System;
    }

    public LcuConnectionState State => _state;

    public event Action<LcuConnectionState>? StateChanged;

    /// <summary>Every WebSocket event, raised on the receive thread. Handlers should be quick.</summary>
    public event Action<LcuEvent>? EventReceived
    {
        add
        {
            _eventReceived += value;
            Interlocked.Increment(ref _rawSubscribers);
        }
        remove
        {
            _eventReceived -= value;
            Interlocked.Decrement(ref _rawSubscribers);
        }
    }

    private Action<LcuEvent>? _eventReceived;

    // Anyone on EventReceived directly (the Probe) sees everything. The app's own subscriptions say which URIs
    // they want, so every other event can be dropped before it's copied.
    private int _rawSubscribers;
    private readonly ConcurrentDictionary<string, byte> _wantedUris = new();
    private readonly object _prefixLock = new();
    private volatile string[] _wantedPrefixes = [];

    private bool Wants(string uri)
    {
        if (Volatile.Read(ref _rawSubscribers) > 0 || _wantedUris.ContainsKey(uri))
            return true;

        foreach (var prefix in _wantedPrefixes)
        {
            if (uri.StartsWith(prefix, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private void WantPrefix(string prefix)
    {
        lock (_prefixLock)
            _wantedPrefixes = [.. _wantedPrefixes, prefix];
    }

    /// <summary>Runs the connect/reconnect loop until <paramref name="ct"/> is cancelled.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        _logger.LogInformation("Watching for {Client} lockfile at {Path}", _options.ClientName, _options.LockfilePath);

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var credentials = _lockfileReader.TryRead();
                if (credentials is null)
                    SetState(LcuConnectionState.WaitingForClient);
                else
                    await RunSessionAsync(credentials, ct);

                await Task.Delay(_options.PollInterval, _time, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    /// <summary>
    /// GETs any LCU path and returns the raw JSON. Meant for diagnostics (the Probe). Feature code
    /// should go through a typed endpoint wrapper so endpoint URLs stay inside this project.
    /// </summary>
    public Task<LcuResult<JsonElement>> GetRawAsync(string path, CancellationToken ct = default) =>
        GetAsync<JsonElement>(path, ct);

    /// <summary>
    /// Calls <paramref name="onChange"/> with the deserialized data whenever <paramref name="uri"/> is pushed,
    /// or with null when the resource is deleted. Malformed pushes are logged and skipped.
    /// </summary>
    internal void Subscribe<T>(string uri, Action<T?> onChange) where T : class
    {
        _wantedUris[uri] = 0;
        _eventReceived += evt =>
        {
            if (evt.Uri == uri)
                Dispatch(evt, onChange);
        };
    }

    /// <summary>
    /// Like <see cref="Subscribe{T}"/>, for collections the client pushes one item at a time,
    /// e.g. <c>/lol-chat/v1/friends/{id}</c>. The handler gets the rest of the URI after the prefix.
    /// </summary>
    internal void SubscribeItems<T>(string uriPrefix, Action<string, T?> onChange) where T : class
    {
        WantPrefix(uriPrefix);
        _eventReceived += evt =>
        {
            if (evt.Uri.Length > uriPrefix.Length && evt.Uri.StartsWith(uriPrefix, StringComparison.Ordinal))
                Dispatch<T>(evt, value => onChange(Uri.UnescapeDataString(evt.Uri[uriPrefix.Length..]), value));
        };
    }

    /// <summary>
    /// For prefixes whose sub-resources have different shapes, e.g. <c>/lol-chat/v1/conversations/</c>
    /// (conversations, their messages and participants). The handler gets the unescaped rest of the URI
    /// and the raw event, and reads it with <see cref="TryRead{T}"/>.
    /// </summary>
    internal void SubscribeTree(string uriPrefix, Action<string, LcuEvent> onEvent)
    {
        WantPrefix(uriPrefix);
        _eventReceived += evt =>
        {
            if (evt.Uri.Length > uriPrefix.Length && evt.Uri.StartsWith(uriPrefix, StringComparison.Ordinal))
                onEvent(Uri.UnescapeDataString(evt.Uri[uriPrefix.Length..]), evt);
        };
    }

    /// <summary>
    /// Deserializes an event's data. <paramref name="value"/> is null for a Delete. Returns false (and logs)
    /// when the data doesn't have the expected shape.
    /// </summary>
    internal bool TryRead<T>(LcuEvent evt, out T? value) where T : class
    {
        value = null;
        if (evt.EventType == "Delete" || evt.Data.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return true;

        try
        {
            value = evt.Data.Deserialize<T>(LcuJson.Options);
            return true;
        }
        catch (JsonException ex)
        {
            _logger.LogWarning("Couldn't parse {Uri} event: {Message}", evt.Uri, ex.Message);
            return false;
        }
    }

    private void Dispatch<T>(LcuEvent evt, Action<T?> onChange) where T : class
    {
        if (TryRead<T>(evt, out var value))
            onChange(value);
    }

    /// <summary>The client's install folder (where its lockfile lives), for reading its files on disk.</summary>
    internal string? InstallDirectory => Path.GetDirectoryName(_options.LockfilePath);

    internal Task<LcuResult<T>> GetAsync<T>(string path, CancellationToken ct = default) =>
        SendCoreAsync(HttpMethod.Get, path, body: null, ReadJsonAsync<T>, ct);

    internal Task<LcuResult<byte[]>> GetBytesAsync(string path, CancellationToken ct = default) =>
        SendCoreAsync(HttpMethod.Get, path, body: null,
            static async (response, token) => LcuResult<byte[]>.Success(await response.Content.ReadAsByteArrayAsync(token)),
            ct);

    /// <summary>Like <see cref="SendAsync"/>, for calls whose reply matters (e.g. what a craft gave).</summary>
    internal Task<LcuResult<T>> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct = default) =>
        SendCoreAsync(method, path, body, ReadJsonAsync<T>, ct);

    internal async Task<LcuResult> SendAsync(
        HttpMethod method, string path, object? body = null, CancellationToken ct = default)
    {
        var result = await SendCoreAsync(method, path, body,
            static (_, _) => Task.FromResult(LcuResult<bool>.Success(true)), ct);
        return result.IsSuccess ? LcuResult.Success() : result.Error;
    }

    private async Task RunSessionAsync(LcuCredentials credentials, CancellationToken ct)
    {
        LcuSession session;
        try
        {
            session = await LcuSession.ConnectAsync(credentials, _options.RequestTimeout, ct);
        }
        catch (Exception ex) when (IsConnectionFailure(ex, ct))
        {
            // Normal while the client is still booting, or if the lockfile is stale after a crash.
            _logger.LogDebug("Could not connect to {Client} on port {Port}: {Message}",
                _options.ClientName, credentials.Port, ex.Message);
            return;
        }

        await using (session)
        {
            _session = session;
            _logger.LogInformation("Connected to {Client} (pid {Pid}, port {Port})",
                _options.ClientName, credentials.ProcessId, credentials.Port);
            SetState(LcuConnectionState.Connected);

            try
            {
                await session.ReceiveEventsAsync(DispatchEvent, Wants, ct);
                _logger.LogInformation("{Client} closed the event connection", _options.ClientName);
            }
            catch (Exception ex) when (IsConnectionFailure(ex, ct))
            {
                _logger.LogInformation("Lost connection to {Client}: {Message}", _options.ClientName, ex.Message);
            }
            finally
            {
                _session = null;
            }
        }

        if (!ct.IsCancellationRequested)
            SetState(LcuConnectionState.Reconnecting);
    }

    private async Task<LcuResult<T>> SendCoreAsync<T>(
        HttpMethod method,
        string path,
        object? body,
        Func<HttpResponseMessage, CancellationToken, Task<LcuResult<T>>> readResponse,
        CancellationToken ct)
    {
        var session = _session;
        if (session is null)
            return new LcuError(LcuErrorKind.NotConnected, $"{_options.ClientName} is not connected.");

        if (!session.TryResolve(path, out var uri))
            return new LcuError(LcuErrorKind.InvalidRequest, $"'{path}' is not a valid LCU path.");

        try
        {
            using var request = new HttpRequestMessage(method, uri);
            if (body is not null)
                request.Content = JsonContent.Create(body, options: LcuJson.Options);

            using var response = await session.Http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                var message = await ReadErrorMessageAsync(response, ct);
                _logger.LogWarning("LCU {Method} {Path} returned {StatusCode}: {Message}",
                    method, path, (int)response.StatusCode, message);
                return new LcuError(LcuErrorKind.HttpError, message, (int)response.StatusCode);
            }

            var result = await readResponse(response, ct);
            if (!result.IsSuccess)
                _logger.LogWarning("LCU {Method} {Path}: {Error}", method, path, result.Error);
            return result;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("LCU {Method} {Path} timed out", method, path);
            return new LcuError(LcuErrorKind.Timeout, $"The {_options.ClientName} didn't respond in time.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("LCU {Method} {Path} failed: {Message}", method, path, ex.Message);
            return new LcuError(LcuErrorKind.NetworkError, ex.Message);
        }
        catch (ObjectDisposedException)
        {
            // The session was torn down (client closed) while this request was in flight.
            return new LcuError(LcuErrorKind.NotConnected, $"{_options.ClientName} disconnected.");
        }
    }

    private static async Task<LcuResult<T>> ReadJsonAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var value = await response.Content.ReadFromJsonAsync<T>(LcuJson.Options, ct);
            return value is null
                ? new LcuError(LcuErrorKind.InvalidResponse, "The response was empty.")
                : LcuResult<T>.Success(value);
        }
        catch (JsonException ex)
        {
            return new LcuError(LcuErrorKind.InvalidResponse, $"Unexpected response shape: {ex.Message}");
        }
    }

    private static async Task<string> ReadErrorMessageAsync(HttpResponseMessage response, CancellationToken ct)
    {
        // LCU errors are usually JSON with a "message" property, but don't count on it.
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("message", out var message)
                && message.ValueKind == JsonValueKind.String)
                return message.GetString()!;
        }
        catch (JsonException)
        {
        }

        return response.ReasonPhrase ?? "Request failed.";
    }

    private static bool IsConnectionFailure(Exception ex, CancellationToken ct) =>
        ex is WebSocketException or HttpRequestException or IOException or SocketException
        || (ex is OperationCanceledException && !ct.IsCancellationRequested);

    private void SetState(LcuConnectionState state)
    {
        if (_state == state)
            return;

        _state = state;
        _logger.LogInformation("{Client} connection state: {State}", _options.ClientName, state);
        RaiseSafely(StateChanged, state);
    }

    private void DispatchEvent(LcuEvent evt) => RaiseSafely(_eventReceived, evt);

    // One faulty subscriber must not kill the connection loop or starve the other subscribers.
    private void RaiseSafely<T>(Action<T>? handlers, T arg)
    {
        if (handlers is null)
            return;

        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action<T>)handler)(arg);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Subscriber threw while handling {Arg}", arg);
            }
        }
    }
}
