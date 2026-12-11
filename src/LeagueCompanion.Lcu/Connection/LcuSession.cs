using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using LeagueCompanion.Lcu.Events;

namespace LeagueCompanion.Lcu.Connection;

/// <summary>
/// One live connection to one client process: an authenticated HttpClient plus the event socket.
/// A client restart means new port and password, so we throw the whole session away and build a new one.
/// </summary>
internal sealed class LcuSession : IAsyncDisposable
{
    private const string LoopbackHost = "127.0.0.1";

    private static readonly byte[] SubscribeMessage = "[5,\"OnJsonApiEvent\"]"u8.ToArray();

    private readonly ClientWebSocket _socket;
    private readonly Uri _baseAddress;

    private LcuSession(ClientWebSocket socket, HttpClient http, Uri baseAddress)
    {
        _socket = socket;
        Http = http;
        _baseAddress = baseAddress;
    }

    public HttpClient Http { get; }

    public static async Task<LcuSession> ConnectAsync(
        LcuCredentials credentials, TimeSpan timeout, CancellationToken ct)
    {
        var auth = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes($"riot:{credentials.Password}")));
        var baseAddress = new Uri($"https://{LoopbackHost}:{credentials.Port}/");

        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Authorization", auth.ToString());
        // The callback is set on this socket instance only, and the socket only ever connects to
        // 127.0.0.1, so trusting the client's self-signed cert here doesn't affect any other TLS in the app.
        socket.Options.RemoteCertificateValidationCallback = static (_, _, _, _) => true;

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout);
            await socket.ConnectAsync(new Uri($"wss://{LoopbackHost}:{credentials.Port}/"), timeoutCts.Token);
            await socket.SendAsync(SubscribeMessage, WebSocketMessageType.Text, endOfMessage: true, timeoutCts.Token);
        }
        catch
        {
            socket.Dispose();
            throw;
        }

        var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = AcceptLoopbackOnly };
        var http = new HttpClient(handler) { Timeout = timeout };
        http.DefaultRequestHeaders.Authorization = auth;
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        return new LcuSession(socket, http, baseAddress);
    }

    /// <summary>
    /// Turns an LCU path like <c>/lol-summoner/v1/current-summoner</c> into an absolute URI.
    /// Rejects anything else, so a typo or user input can never send our auth header to another host.
    /// </summary>
    public bool TryResolve(string path, [NotNullWhen(true)] out Uri? uri)
    {
        // "//host/x" is a valid relative reference that points at a different host.
        if (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal))
        {
            uri = null;
            return false;
        }

        uri = new Uri(_baseAddress, path);
        return uri.Host == LoopbackHost && uri.Port == _baseAddress.Port;
    }

    /// <summary>Reads events until the socket closes or <paramref name="ct"/> is cancelled.</summary>
    public async Task ReceiveEventsAsync(Action<LcuEvent> onEvent, Func<string, bool> wants, CancellationToken ct)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();

        while (_socket.State == WebSocketState.Open)
        {
            var result = await _socket.ReceiveAsync(buffer.AsMemory(), ct);
            if (result.MessageType == WebSocketMessageType.Close)
                return;

            // Large payloads (champ select session, friends list) arrive split across several frames.
            message.Write(buffer, 0, result.Count);
            if (!result.EndOfMessage)
                continue;

            if (LcuEventParser.TryParse(message.GetBuffer().AsMemory(0, (int)message.Length), wants, out var evt))
                onEvent(evt);

            message.SetLength(0);
        }
    }

    public ValueTask DisposeAsync()
    {
        _socket.Dispose();
        Http.Dispose();
        return ValueTask.CompletedTask;
    }

    private static bool AcceptLoopbackOnly(
        HttpRequestMessage request, X509Certificate2? cert, X509Chain? chain, SslPolicyErrors errors) =>
        errors == SslPolicyErrors.None || request.RequestUri?.Host == LoopbackHost;
}
