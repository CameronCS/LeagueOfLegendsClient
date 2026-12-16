using LeagueCompanion.App.Audio;
using LeagueCompanion.App.Services;
using LeagueCompanion.App.Theming;
using LeagueCompanion.App.ViewModels;
using LeagueCompanion.Core.ChampSelect;
using LeagueCompanion.Core.Chat;
using LeagueCompanion.Core.Collection;
using LeagueCompanion.Core.Loot;
using LeagueCompanion.Core.GameData;
using LeagueCompanion.Core.GameModes;
using LeagueCompanion.Core.Launch;
using LeagueCompanion.Core.Gameflow;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Core.Matchmaking;
using LeagueCompanion.Core.PostGame;
using LeagueCompanion.Core.Profile;
using LeagueCompanion.Core.RealClient;
using LeagueCompanion.Core.Settings;
using LeagueCompanion.Core.Social;
using LeagueCompanion.Core.Summoner;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Endpoints;
using LeagueCompanion.Lcu.Launch;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.App;

internal static class AppHost
{
    /// <summary>DI key of the second <see cref="LcuClient"/>, the one connected to the Riot Client.</summary>
    public const string RiotClientKey = "riot-client";

    public static IHost Build()
    {
        var builder = Host.CreateApplicationBuilder();

        // The default providers include the Windows Event Log; we want the VS Output window, console and a file.
        builder.Logging.ClearProviders()
            .AddDebug()
            .AddSimpleConsole(o => o.SingleLine = true)
            .AddProvider(new FileLoggerProvider());

        var services = builder.Services;
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ISettingsStore>(sp =>
            new JsonSettingsStore(JsonSettingsStore.DefaultPath, sp.GetRequiredService<ILogger<JsonSettingsStore>>()));

        // Lcu
        services.AddSingleton(sp =>
        {
            var configuredPath = sp.GetRequiredService<ISettingsStore>().Current.LockfilePath;
            return new LcuOptions
            {
                LockfilePath = configuredPath == LcuOptions.DefaultLockfilePath
                    ? LcuOptions.ResolveDefaultLockfilePath()
                    : configuredPath,
            };
        });
        services.AddSingleton<LcuClient>();
        services.AddSingleton<ILcuConnection>(sp => sp.GetRequiredService<LcuClient>());
        services.AddSingleton<IGameflowApi, GameflowApi>();
        services.AddSingleton<IGameSessionApi, GameSessionApi>();
        services.AddSingleton<ISummonerApi, SummonerApi>();
        services.AddSingleton<IRiotClientApi, RiotClientApi>();
        services.AddSingleton<ILobbyApi, LobbyApi>();
        services.AddSingleton<IMatchmakingApi, MatchmakingApi>();
        services.AddSingleton<ISocialApi, SocialApi>();
        services.AddSingleton<IChampSelectApi, ChampSelectApi>();
        services.AddSingleton<IGameDataApi, GameDataApi>();
        services.AddSingleton<IChatApi, ChatApi>();
        services.AddSingleton<IProfileApi, ProfileApi>();
        services.AddSingleton<IEndOfGameApi, EndOfGameApi>();
        services.AddSingleton<IGameQueuesApi, GameQueuesApi>();
        services.AddSingleton<IRunesApi, RunesApi>();
        services.AddSingleton<ICollectionApi, CollectionApi>();
        services.AddSingleton<ILootApi, LootApi>();
        services.AddSingleton<IChampionPositionsApi, ChampionPositionsApi>();
        services.AddHostedService<LcuConnectionWorker>();

        // The Riot Client (launcher and sign-in) has its own lockfile and an API of the same kind.
        services.AddKeyedSingleton(RiotClientKey, (sp, _) => new LcuClient(
            new LcuOptions { LockfilePath = LcuOptions.DefaultRiotClientLockfilePath, ClientName = "Riot Client" },
            sp.GetRequiredService<ILogger<LcuClient>>()));
        services.AddSingleton<IRiotSignInApi>(sp => new RiotSignInApi(sp.GetRequiredKeyedService<LcuClient>(RiotClientKey)));
        services.AddSingleton<IRiotClientLauncher, RiotClientLauncher>();
        services.AddHostedService<LaunchWorker>();

        // Core
        services.AddSingleton<GameflowService>();
        services.AddSingleton<SummonerService>();
        services.AddSingleton<SummonerNameResolver>();
        services.AddSingleton<RealClientService>();
        services.AddSingleton<LobbyService>();
        services.AddSingleton<MatchmakingService>();
        services.AddSingleton<ReadyCheckService>();
        services.AddSingleton<FriendsService>();
        services.AddSingleton<InvitationsService>();
        services.AddSingleton<GameDataService>();
        services.AddSingleton<RunesService>();
        services.AddSingleton<ChampSelectService>();
        services.AddSingleton<DraftAutopilot>();
        services.AddSingleton<CollectionService>();
        services.AddSingleton<LootService>();
        services.AddSingleton<ChampionPositionsService>();
        services.AddSingleton<ChatService>();
        services.AddSingleton<ProfileService>();
        services.AddSingleton<PostGameService>();
        services.AddSingleton<GameModesService>();
        services.AddSingleton<CustomGamesService>();
        services.AddSingleton(sp => new LaunchService(
            sp.GetRequiredService<ILcuConnection>(),
            sp.GetRequiredKeyedService<LcuClient>(RiotClientKey),
            sp.GetRequiredService<IRiotSignInApi>(),
            sp.GetRequiredService<IRiotClientLauncher>(),
            sp.GetRequiredService<ISettingsStore>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<LaunchService>>()));

        // App
        services.AddSingleton<UpdateService>();
        services.AddSingleton<SoundService>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<ThemesViewModel>();
        services.AddSingleton<AssetImageCache>();
        services.AddSingleton<IconFactory>();
        services.AddSingleton<BrowserViewModel>();
        services.AddSingleton<RosterViewModel>();
        services.AddSingleton<ExternalProfileLinks>();
        services.AddSingleton<ChampSelectViewModel>();
        services.AddSingleton<DraftPlanViewModel>();
        services.AddSingleton<CollectionViewModel>();
        services.AddSingleton<LootViewModel>();
        services.AddSingleton<LaunchViewModel>();
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<ReadyCheckViewModel>();
        services.AddSingleton<FriendsViewModel>();
        services.AddSingleton<ChatViewModel>();
        services.AddSingleton<ProfileViewModel>();
        services.AddSingleton<RuneEditorViewModel>();
        services.AddSingleton<PostGameViewModel>();
        services.AddSingleton<InvitesViewModel>();
        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<LobbyViewModel>();
        services.AddSingleton<MatchmakingViewModel>();

        return builder.Build();
    }
}

/// <summary>Runs the LCU connect/reconnect loop for the lifetime of the app.</summary>
internal sealed class LcuConnectionWorker(LcuClient client) : BackgroundService
{
    // The host is started from the UI thread. Task.Run makes sure the loop's awaits don't capture
    // Avalonia's SynchronizationContext and hop back onto the UI thread on every event.
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.Run(() => client.RunAsync(stoppingToken), stoppingToken);
}

/// <summary>Runs the Riot Client connection and the launch/sign-in tracking for the lifetime of the app.</summary>
internal sealed class LaunchWorker(
    [FromKeyedServices(AppHost.RiotClientKey)] LcuClient riotClient, LaunchService launch) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.Run(
        () => Task.WhenAll(riotClient.RunAsync(stoppingToken), launch.RunAsync(stoppingToken)), stoppingToken);
}
