# Recall

**Optional auto-accept and a queue dashboard for League of Legends on Windows x64.** Recall runs in the system tray, tracks the current session and shows your champion preferences during draft.

> **0.1.0 preview** · Auto-accept starts off. Automated tests cover a simulated client. Live League behavior still needs verification.

[Build from source](#build-from-source) · [Windows builds](https://github.com/singaporeansimp/Recall/actions/workflows/recall.yml)

## Quick start

1. Install the .NET 10 SDK and run the following commands in PowerShell.

   ```powershell
   git clone https://github.com/singaporeansimp/Recall.git
   cd Recall
   dotnet run --project src/Recall.csproj
   ```

2. Start League and check the connection status in **Overview**.
3. Turn on **Auto-accept** from the sidebar or tray when you want Recall to accept matches. Stay at your computer for the first test.
4. Close the window to keep Recall in the tray. Choose **Quit** from the tray menu to stop it.

If you have a packaged build, extract the entire portable ZIP and launch the top-level `Recall.exe`, or run the installer. These self-contained builds include the runtime. Preview binaries are unsigned.

## How auto-accept works

The desktop app discovers the local client through its lockfile, retries after failures and uses gameflow events with a polling fallback. Recall remembers your choice across restarts. It applies to all queues, regardless of profile. When enabled, Recall checks for an unanswered ready check and posts the acceptance to the local client. A successful response suppresses further attempts until a phase change. There are at most three POST attempts per observed check. Disabling cancels pending work but cannot undo an acceptance already sent.

Recall does not decline, requeue, write chat, pick, ban, trade or change client loadouts. Preferences are reminders. The legacy console app still contains its original automation. Riot does not endorse Recall. The LCU is unofficial, behavior may change, and account risk has not been ruled out. Review Riot's [policies](https://developer.riotgames.com/policies/general) before enabling automation.

## Using Recall

* **Profiles** — Start from Default, give it a new name and choose Save as new. Optional filters match game name#tag, queue ID or game mode and assigned position (TOP, JUNGLE, MIDDLE, BOTTOM, UTILITY). Account matches get priority, then queue and role. The selected profile breaks ties and acts as fallback. Import skips duplicate names. Exports include the profile filters.
* **Champion pool** — Search and save a champion, then drag the handle or use arrows to reorder. Filtered profiles and champion reminders appear on Overview. Portraits are fetched individually from Riot Data Dragon and cached. Disable remote alerts if champion names should stay local.
* **Mayhem** — Stars flag favourites on the bench. Select a champion and filter augment text. Results use class keywords, not measured win rates. The team estimate counts primary marksmen and mages only. Damage conversion, hybrid builds and other classes are unclassified. Tooltips omit dynamic values. Reference entries can include retired effects or omit newly added ones.
* **Statistics** — A session begins at launch. SQLite stores observed results, draft time, queue time, and inferred dodges when draft returns to matchmaking. End-of-game data may be unavailable. Add a missing result manually. Solo LP uses client snapshots, which may lag or wrap on division changes. Unknown LP is excluded from the total. History is local and shared across profiles on this Windows account.
* **Notifications** — Desktop popups and audio are local. Select a local WAV path for custom audio. For optional external messages, set RECALL_DISCORD_WEBHOOK or both RECALL_TELEGRAM_TOKEN and RECALL_TELEGRAM_CHAT in your user environment, restart and enable remote events. Never commit these secrets. The test button sends to every enabled channel.
* **Stream & settings** — Add the displayed overlay.html as an OBS local browser source. Enable overlay and set its accent. Streamer mode hides the ID and rank on Overview and rank in OBS. Avoid sharing the profile editor. Startup uses the current user's Run key. Installed builds look for Velopack releases at singaporeansimp/Recall only on request. The feed needs published assets before updates work.

## Storage and diagnostics

%APPDATA%/Recall holds settings.json, its previous version, history.sqlite, portraits and the overlay. On first launch without JSON, the app can read the upstream Leauge Auto Accept Config.txt file in %APPDATA%. It imports named picks, backups, bans, spells, rune page names and Arena favourites, leaving the original intact. It does not migrate automation flags, chat messages or timers. Damaged settings are copied aside. Diagnostics record exception types without raw client bodies. The overlay writes a sanitized JavaScript file beside its HTML. It has no listening port.

## Build from source

With the .NET 10 SDK, run from this folder.

    dotnet test tests -c Release
    dotnet publish src -c Release -r win-x64 --self-contained true -o dist

The Windows workflow builds test and Velopack artifacts. It does not publish a release. For a release, enable Actions on the fork and attach the resulting feed and packages together to a GitHub release. Sign public binaries before distribution.

## Verification on Windows

1. Start Recall before League. Verify that it connects, reconnects after a client restart and keeps the switch off on first use.
2. In an attended queue, verify manual control with the switch off. Enable for another check and verify the client displays acceptance. Check a second queue after a dodge. Never rely on an unverified build while away.
3. Check profile matching, bench alerts and champion names in your client locale. Compare a completed game with the history, especially after a rank change.
4. Verify tray restore, sign-in startup, audio, optional external channels and OBS privacy before streaming.

## Project layout

| Path | Purpose |
| --- | --- |
| [src](src) | Recall desktop app, League client integration and local storage |
| [tests](tests) | xUnit tests with a simulated client and headless UI |
| [tools](tools) | Offline catalogue generator |
| [Windows workflow](.github/workflows/recall.yml) | Build, test and package the Windows app |

This fork builds on [LeagueAutoAccept](https://github.com/sweetriverfish/LeagueAutoAccept/tree/788b11e2f76f47077542551dbb3a9daddb5d7a44). The root solution still opens the original .NET 9 console project. Open [Recall.csproj](src/Recall.csproj) for the new desktop app. Run only one app at a time.

## Data and licence

Upstream code and icon retain the original MIT notice in LICENSE. League of Legends and related game data belong to Riot Games. English search data is derived from [Riot Data Dragon 16.24.1](https://ddragon.leagueoflegends.com/cdn/16.24.1/data/en_US/champion.json) and the [CommunityDragon English string table](https://raw.communitydragon.org/latest/game/en_us/data/menu/en_us/lol.stringtable.json). Run python tools/catalog.py champion.json lol.stringtable.json to regenerate. Keep the portrait version in Views.cs in sync. The local catalog is a snapshot.
