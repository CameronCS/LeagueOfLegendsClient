# Lol Better Client

<img src="src/LeagueCompanion.App/Assets/app-logo.png" alt="LeagueCompanion logo" width="96" align="right" />

**LeagueCompanion** is a faster, cleaner front end for the League of Legends client, built with .NET and Avalonia.

It runs alongside the official client and talks to it through the client's local API (the LCU). Everything you do here happens in your real League client, so the official window can stay hidden.

> Not endorsed by Riot Games. It uses the same local API as other community tools. Use it at your own risk.

## Features

**Launch and sign-in**
- Starts the Riot Client and the League client for you, and follows the sign-in through to the main screen.
- Can show or hide the official client's window.

**Play**
- Game mode picker: Summoner's Rift, ARAM, Arena and the rest, plus a custom games browser and creator.
- **Lobby:** party members, role picks, invites, and the lobby's own chat built into the screen.
- **Queue blockers** shown before you queue: dodge timers, leaver queue delays, and parties that need unique roles. Find Match stays disabled until they clear.
- Matchmaking with a queue timer, match accept and decline, and optional auto-accept.

**Champ select**
- A draft plan of picks and bans, with an optional autopilot that declares, bans and locks in for you from the plan.
- Rune page editor, summoner spells and loadouts.
- Champ select chat.

**After the game**
- Post-game screen with end-of-game stats, honor, and post-game chat.
- Profile with match history and game details, including timeline charts such as team gold difference.

**Social**
- Live friends list sorted by activity, party invites, and direct messages.
- Floating chat with unread badges and message toasts. You join party chat automatically.

**Collection**
- Champions with ownership and mastery, plus skins with full splash art, icons, ward skins and emotes.
- Filter by owned or all, sort by name or newest, and set your profile icon.

**Loot (Hextech crafting)**
- Every chest, key, shard and currency, grouped into sections, with search and filters for rarity, owned or not, and sort order.
- Open, disenchant, upgrade and forge, with a confirm step before anything irreversible.
- Skin rerolls: pick shards yourself or auto-fill them.
- **Opening animation:** a charge-up and burst, then the cards are dealt rarest last, with splash art, rarity glows and light rays. Rerolls show your three shards merging into the new skin.

**Look and feel**
- Four themes: Hextech Noir, Obsidian Luxe, Neon Rift and Frost Crystal, picked from the Themes tab.
- A custom window, motion throughout, and synthesized sound cues.

## Requirements

- Windows 10 or 11.
- The [.NET 10 SDK](https://dotnet.microsoft.com/download).
- League of Legends installed. The app discovers the game install from Riot's install manifest and follows its `lockfile`; a default install path is used only if discovery is unavailable.

## Getting started

Open `Lol Better Client.slnx` in Visual Studio, set **LeagueCompanion.App** as the startup project, and run it.

From the command line:

```sh
dotnet run --project src/LeagueCompanion.App
```

Run the tests with:

```sh
dotnet test
```

## Project layout

| Project | What it does |
| --- | --- |
| `src/LeagueCompanion.App` | The Avalonia desktop app: views, view models, themes, sounds. Uses MVVM via CommunityToolkit.Mvvm. |
| `src/LeagueCompanion.Core` | Feature logic and state, one folder per area (Lobby, ChampSelect, Loot, Collection, Chat…). No UI code. |
| `src/LeagueCompanion.Lcu` | The LCU client: lockfile discovery, HTTPS and WebSocket events, typed endpoints and DTOs. Also reads client UI assets straight from the plugin `.wad` archives. |
| `src/LeagueCompanion.Probe` | A **read-only** console for exploring the LCU: `get`, `save`, `watch` events, `phase`, `summoner`. It only sends GETs, so it can't change anything in your client. |
| `tests/LeagueCompanion.Tests` | xUnit tests for Core and Lcu, run against fake APIs. |

## Files on disk

| Path | Contents |
| --- | --- |
| `%APPDATA%\LeagueCompanion\settings.json` | Your settings: theme, sounds, draft plan, auto-accept, and the lockfile path if yours isn't the default. |
| `%LOCALAPPDATA%\LeagueCompanion\logs\app.log` | The app's log. Attach this to bug reports. |
| `%LOCALAPPDATA%\LeagueCompanion\captures\` | Responses and events saved by the Probe. |

## License

[MIT](LICENSE.txt)
