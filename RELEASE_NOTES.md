## Lol Better Client 1.0.0

The first packaged release. Download and run **`LolBetterClient-win-Setup.exe`**: it installs for your user (no admin needed) and adds Desktop and Start Menu shortcuts. After that the app updates itself.

> Windows may show "Windows protected your PC" because the installer isn't code-signed. Click **More info**, then **Run anyway**.

### New
- **Auto update.** The app checks for new versions in the background and downloads them quietly. When one is ready, an **UPDATE** button appears in the left rail; click it to restart into the new version. Turn it off any time in **Themes > Updates**.
- **Auto ban is now separate from Autopilot.** Auto ban bans your planned champion on your ban turn. Autopilot only declares and locks in your picks. Use either one, both, or neither.
- **Join a friend's party.** A **JOIN** button appears on a friend in the Friends panel when their party is open. *(Early support: let us know if it doesn't show up for an open party.)*
- **Profile links in champ select.** Right-click a player to add them as a friend or open their profile on Blitz or OP.GG.
- **UI scale** from 75% to 150% (Themes tab, or Ctrl + / Ctrl - / Ctrl 0).

### Improved
- Champ select is smoother: the champion grid no longer rebuilds on every update, and the tiles no longer flash.
- Lower memory use from image caching.
- Draft plans work per lane, with a "show all champions" option for picks.
- Post-game honor and lane/role swapping fixes; you can re-enter chat after someone dodges.
- The "your turn" banner no longer covers the top of champ select.

### Known issues
- The installer and app aren't code-signed yet (see the note above).
- Join, skin ownership and a few other features rely on client data we haven't verified on every account. Report anything that looks wrong.
