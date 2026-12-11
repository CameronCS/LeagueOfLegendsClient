using System.Text.Json;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

// Diagnostic console for checking the Lcu layer against a real client.
// Read-only on purpose: it only ever GETs, so it can't change anything in your client.
//
// Usage: LeagueCompanion.Probe [path-to-lockfile]

var options = new LcuOptions();
if (args.Length > 0)
    options.LockfilePath = args[0];

using var loggerFactory = LoggerFactory.Create(builder => builder
    .AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss "; })
    .SetMinimumLevel(LogLevel.Information));

var client = new LcuClient(options, loggerFactory.CreateLogger<LcuClient>());
var gameflow = new GameflowApi(client);
var indented = new JsonSerializerOptions { WriteIndented = true };

// "save" writes responses here, and watched events are appended to events.log, so shapes can be
// shared as files instead of pasted from the console.
var captureDir = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LeagueCompanion", "captures");
Directory.CreateDirectory(captureDir);
var eventLogPath = Path.Combine(captureDir, "events.log");
var eventLogLock = new Lock();

// Event URI prefixes to print in full. Gameflow is on by default; add more with "watch".
var watched = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "/lol-gameflow/" };
var watchedLock = new Lock();

client.StateChanged += state =>
{
    if (state == LcuConnectionState.Connected)
        _ = PrintStartupInfoAsync();
};

gameflow.PhaseChanged += phase => Console.WriteLine($">>> Gameflow phase changed: {phase}");

client.EventReceived += evt =>
{
    // e.g. /lol-gameflow/v1/player-credentials carries game-server session secrets. Never print or log those.
    if (evt.Uri.Contains("credentials", StringComparison.OrdinalIgnoreCase))
        return;

    bool show;
    lock (watchedLock)
        show = watched.Contains("*") || watched.Any(prefix => evt.Uri.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    if (!show)
        return;

    var text = $"[event] {DateTime.Now:HH:mm:ss.fff} {evt.EventType} {evt.Uri}{Environment.NewLine}{Pretty(evt.Data)}";
    Console.WriteLine(text);
    // Shared write access so two Probe instances can log at the same time.
    lock (eventLogLock)
    {
        using var log = new FileStream(eventLogPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        using var writer = new StreamWriter(log);
        writer.WriteLine(text);
    }
};

using var cts = new CancellationTokenSource();
var connectionLoop = client.RunAsync(cts.Token);

PrintHelp();
Console.WriteLine($"Captures folder: {captureDir}");

while (true)
{
    var line = Console.ReadLine();
    if (line is null)
        break;

    // Redirected stdin from Windows PowerShell can start with a byte-order mark.
    var parts = line.Trim().TrimStart('﻿').Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
    if (parts.Length == 0)
        continue;

    var argument = parts.Length > 1 ? parts[1].Trim() : "";
    switch (parts[0].ToLowerInvariant())
    {
        case "get" when argument.Length > 0:
            await PrintGetAsync(argument.StartsWith('/') ? argument : "/" + argument);
            break;
        case "save" when argument.Length > 0:
            foreach (var path in argument.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                await SaveGetAsync(path.StartsWith('/') ? path : "/" + path);
            break;
        case "summoner":
            await PrintGetAsync("/lol-summoner/v1/current-summoner");
            break;
        case "phase":
            await PrintPhaseAsync();
            break;
        case "watch" when argument.Length > 0:
            lock (watchedLock) watched.Add(argument);
            Console.WriteLine($"Watching events under {argument}");
            break;
        case "unwatch" when argument.Length > 0:
            lock (watchedLock) watched.Remove(argument);
            Console.WriteLine($"Stopped watching {argument}");
            break;
        case "watching":
            lock (watchedLock) Console.WriteLine(watched.Count == 0 ? "(nothing)" : string.Join(Environment.NewLine, watched));
            break;
        case "status":
            Console.WriteLine($"Connection: {client.State}");
            break;
        case "quit" or "exit":
            await cts.CancelAsync();
            await connectionLoop;
            return;
        default:
            PrintHelp();
            break;
    }
}

async Task PrintStartupInfoAsync()
{
    Console.WriteLine("--- Current summoner (raw JSON) ---");
    await PrintGetAsync("/lol-summoner/v1/current-summoner");
    await PrintPhaseAsync();
}

async Task PrintPhaseAsync()
{
    var result = await gameflow.GetPhaseAsync();
    Console.WriteLine(result.IsSuccess ? $"Gameflow phase: {result.Value}" : $"Gameflow phase failed: {result.Error}");
}

async Task PrintGetAsync(string path)
{
    var result = await client.GetRawAsync(path);
    Console.WriteLine(result.IsSuccess ? Pretty(result.Value) : $"GET {path} failed: {result.Error}");
}

async Task SaveGetAsync(string path)
{
    var result = await client.GetRawAsync(path);
    if (!result.IsSuccess)
    {
        Console.WriteLine($"GET {path} failed: {result.Error}");
        return;
    }

    // "/lol-lobby/v2/lobby" -> "lol-lobby_v2_lobby.json"
    var fileName = string.Join('_', path.Split('/', StringSplitOptions.RemoveEmptyEntries)) + ".json";
    var filePath = Path.Combine(captureDir, fileName);
    await File.WriteAllTextAsync(filePath, Pretty(result.Value));
    Console.WriteLine($"Saved {path} -> {filePath}");
}

string Pretty(JsonElement json) =>
    json.ValueKind == JsonValueKind.Undefined ? "(no data)" : JsonSerializer.Serialize(json, indented);

static void PrintHelp() => Console.WriteLine("""
    Commands:
      get <path>        GET any LCU endpoint and print the raw JSON, e.g. get /lol-lobby/v2/lobby
      save <path> ...   GET one or more endpoints and save each to the captures folder
      summoner          GET /lol-summoner/v1/current-summoner
      phase             GET the current gameflow phase
      watch <prefix>    Print (and log to captures\events.log) events whose URI starts with <prefix> (* = all)
      unwatch <prefix>  Stop printing events for <prefix>
      watching          List watched prefixes
      status            Show connection state
      quit              Exit
    """);
