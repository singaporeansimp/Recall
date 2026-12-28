# Recall

**Optional auto-accept and a queue dashboard for League of Legends on Windows x64.** Recall runs in the system tray, tracks the current session and shows your champion preferences during draft.

> **0.3 preview** · Auto-accept starts off. Automated tests cover a simulated client. Live League behavior still needs verification.

[Profiles](#profiles) · [Champion pool fields](#champion-pool-fields) · [Notifications](#notifications) · [Build from source](#build-from-source) · [Windows builds](https://github.com/singaporeansimp/Recall/actions/workflows/recall.yml)

![Recall dashboard with client status, session score and active profile](docs/overview.jpg)

## Language and navigation

Choose **System**, **English**, **Português (Brasil)**, **简体中文** or **Español** at the bottom of the sidebar. Scroll down in a short window. System follows the Windows display language at launch and defaults to English on unsupported systems. Save unfinished edits before switching. The view reloads immediately and Recall remembers the choice on this computer.

- **Play** groups Overview, ready checks, live draft and Mayhem. Use the sidebar switch to arm or pause auto-accept from any page. The dashboard shows the live profile and reveals team and bench information when available.
- **Champion pool** is directly under Overview. Select a role, then click any champion or ban slot to search by English or localized name. Changes save immediately.
- **System** groups notifications, streaming, desktop options and diagnostics. Expand **Event sounds** to configure individual alerts or **Desktop** for shortcuts, scaling and window behavior.

The interface, tray, event messages and OBS status follow the selected language. Recall bundles translated game labels for champions, items, spells, skins and augments. Newly added content falls back to English until a matching translation is available. Profile names, variant names, notes, client rune pages and existing saved reminders stay as written. Profile exports keep the same IDs across languages.

## Quick start

1. Install the .NET 10 SDK and run the following commands in PowerShell.

   ```powershell
   git clone https://github.com/singaporeansimp/Recall.git
   cd Recall
   dotnet run --project src/Recall.csproj
   ```

2. Start League and check the connection status in **Overview**.
3. Turn on **Auto-accept** from the sidebar or tray when you want Recall to accept matches. Stay at your computer for the first test.
4. By default, closing the window keeps Recall in the tray. Choose **Quit** from the tray menu to stop it.

If you have a packaged build, extract the entire portable ZIP and launch the top-level `Recall.exe`, or run the installer. These self-contained builds include the runtime. Preview binaries are unsigned.

## How auto-accept works

The desktop app discovers the local client through its lockfile, retries after failures and uses gameflow events with a polling fallback. The global switch and queue filters are independent of profile selection. Untimed, recurring arming persists across restarts. When enabled, Recall checks for an unanswered ready check and posts the acceptance to the local client. A successful response suppresses further attempts until a phase change. There are at most three POST attempts per observed check. Disabling cancels pending work but cannot undo an acceptance already sent.

Recall does not decline, requeue, write chat, pick, ban, trade or change client loadouts. Preferences are reminders. The legacy console app still contains its original automation. Riot does not endorse Recall. The LCU is unofficial, behavior may change, and account risk has not been ruled out. Review Riot's [policies](https://developer.riotgames.com/policies/general) before enabling automation.

## Profiles

**One ranked profile can cover all five roles.** Keep **Match account, queue and assigned position automatically** enabled. Start with a blank Default profile and choose **Save as new** after making these changes.

| Field | Ranked example | Effect |
| --- | --- | --- |
| Name | Ranked Solo | Unique label. Saving as new copies the current pools, variants and ban lists independently. |
| Saved accounts / Riot ID | Shared, or `Example#SG2` | Shared matches any account. Connected IDs appear in the list when streamer mode is off. A typed ID works too. |
| Queue | Ranked Solo/Duo | Type in the queue filter and select the mode. Any queue also works. Numbered Mayhem variants are distinct queues. |
| Position filter | All role tabs | Keeps the profile eligible for any assigned role. Select a single role only if the entire profile should be restricted. |
| Bans | Draven, then Samira | Free-text backup reminder. Build a per-role list under Champion pool. |
| Alerts | Checked | Enables configured event alerts for this profile. Ready-check rules are independent. |

**Save** edits the current profile. **Remove profile** deletes its pools and notes. Keep at least one profile. **Export profiles** includes Riot IDs and loadouts. **Import profiles** merges new names, skipping duplicates. Review the JSON before sharing.

### Ranked example with two roles

In League select ADC and support as usual. In Recall open **Champion pool** and check the editing profile at the top. Enter the pools separately.

| Tab | Example priority | Used when |
| --- | --- | --- |
| Fallback | Flexible picks | Role unknown or the assigned tab is empty |
| ADC | Jinx → Caitlyn → Kai'Sa | League assigns BOTTOM |
| Support | Thresh → Nami → Leona | League assigns UTILITY |
| Top, Jungle, Mid | Your picks for each | Assigned that role, including autofill |

All filled profile filters must match. Account specificity takes precedence over queue, then position. Ties favour the manually selected profile, then list order. If no profile matches or matching is disabled, the selected profile is used. The assigned position then chooses a tab. The profile check mark controls **editing**. Overview and Live draft follow the **live** profile. An empty tab inherits Fallback until you add its first champion.

## Champion pool fields

1. Select **Top**, **Jungle**, **Mid**, **ADC** or **Support**. The role tab you edit has no effect on which role League assigns.
2. Click **1st choice**, **2nd choice** or **3rd choice** and search for a champion. Selecting one already in a different slot swaps the two. Choose **Remove** to clear a slot.
3. Set the **D** and **F** summoner spells on each card. Click a slot to see the spell icons together. The spell in the other slot is disabled. Choose **No preference** to clear a slot.
4. Choose each champion’s **Rune page** by name. If no pages appear, sign in to League and reopen Champion pool.
5. Set **Primary ban** and **Backup ban** below the cards. They apply to the whole role.

Every change saves immediately. You can set up both ranked roles in the default profile. When League assigns a role, Recall displays that role’s picks and bans in Live draft. Empty pick and ban lists inherit from **Fallback** independently. Existing pools start with the first three distinct champions and the first two bans. Extra champions and variants remain stored. Replacing a champion keeps its saved setup available if you select it again.

## Ready checks

Expand **Allowed queues**, choose your queues and click **Save rules**. Clearing every queue allows all queues. A filtered list skips unknown queues. **Solo** requires exactly one lobby member and **Party** requires at least two. Neither accepts if party size is unknown.

- **Accept next match only** disarms after a successful acceptance request.
- **Expiry** starts when armed or when saving rules while armed. Zero means unlimited. Timed and one-shot arming do not persist across restarts.
- **Pause after draft** handles a direct return from champion select to matchmaking. **Pause on failure** disarms after a failed or unconfirmed acceptance request.
- **Pause now** and the tray pause action disarm immediately. A request already delivered to League cannot be recalled. Rearm from the sidebar or tray.

The sidebar shows the last observed state. A successful request means the local API acknowledged it. Confirm actual client behavior before relying on it. An HTTP success does not guarantee everyone accepted.

## Live draft

Open **Live draft** or allow automatic switching from Overview under **Ready checks**. The dashboard shows the current action, countdown, assigned position, pick order, allies, revealed opponents, bans and availability. **Unconfirmed** means no usable pickable list was received. The checklist compares your selected champion’s D/F slots and rune page with the client. **Unknown** means Recall could not verify that field. Make changes yourself in League. The display can lag the client.

## Mayhem

In **Tier list**, select the editing tab and drag portraits between tiers or use the grade menu. Rating a champion leaves the three priority slots unchanged. Ratings apply to every variant for that champion in the tab. Your three choices remain favourites at any tier. Overview stars favourites on the bench.

In **Mayhem**, select a champion, filter by rarity and search effect text. The bundled catalogue has 226 named effects. The guide, class keyword matches and saved combinations are prompts for exploration. They do not validate patch legality, calculate interactions or estimate a win rate. An ellipsis means the game supplies a dynamic value. Icons load on demand. The team estimate on Overview counts primary marksmen as physical and primary mages as magic, with other classes unclassified.

## Statistics

A session begins at launch. History is grouped by Riot ID. Existing 0.1 rows remain under **Local / legacy**. Account renames can split history. In lobby, Recall attempts to reconcile the latest 20 current-summoner matches, skipping ambiguous multi-player responses. Match details depend on client availability.

- Choose an account, then **Refresh**. To add a missing result for the active account, choose a champion, optionally enter signed LP and click **Win** or **Loss**.
- Click a recent match for items, combat totals and notes. Add the augments you actually took, your duo partner and any LP correction, then **Save match**. Augment results count recorded games only.
- Draft coverage reports how often at least one of your first one, two or three choices appeared in an observed pickable list. Missing observations are excluded. Queue time, dodges and assignment type depend on observed transitions. A draft returning directly to matchmaking is counted as a dodge.
- Ranked LP estimates use snapshots, including adjacent division boundaries. Delayed updates can produce stale totals. Unknown deltas are excluded. Imported games do not provide queue timings.

## Notifications

Check **Alerts for this profile** and save the profile. Enable desktop popups, Windows notifications or audio in **Notifications**. Choose an event, optionally enter a local WAV path such as `C:\Sounds\ready.wav`, set the volume and click **Save event**. **Test saved sound** uses local settings. Custom volume applies to WAV playback where supported. An empty path uses the default sound.

Existing optional external channels use Windows user environment variables. Restart after changes. **Send test to enabled channels** sends a real message. Keep credentials private.

| Channel | Variables |
| --- | --- |
| Discord | `RECALL_DISCORD_WEBHOOK` beginning with `https://discord.com/api/webhooks/` |
| Telegram | `RECALL_TELEGRAM_TOKEN` and `RECALL_TELEGRAM_CHAT` |

## Stream & settings

- **Desktop** — Choose monitor, scale, light theme, always-on-top, close-to-tray behavior and hidden startup. Compact mode is also available from the tray. Window bounds are saved on normal exit.
- **Launch** — Enable sign-in startup, hidden startup and show-when-League-opens to keep a background watcher available. Quit-with-League exits after a 12-second disconnect grace period. A fully exited app must be restarted.
- **Shortcuts** — Opt in to Ctrl+Alt+R to toggle and Ctrl+Alt+P to pause. If registration fails, use the tray.
- **OBS** — Enable the browser source, set the displayed local HTML file in OBS, and enter an accent such as `#69E4CA`. Streamer mode hides rank and Riot ID in Overview and rank in OBS. Keep profiles, notes and diagnostics off stream.

## Diagnostics and recovery

**Diagnostics** shows connection transport, last session response, profile filters, party size, queue ID, patch and recent errors. The event connection retries with polling fallback. Automatic catalogue checks run when the client supplies a patch. **Refresh game data** can also check manually. Data Dragon and CommunityDragon must have matching data for the new patch. The last usable catalogue or bundled snapshot stays available on failure.

**Open data folder** opens `%APPDATA%\Recall`. It contains settings, account names, local SQLite history, cached images, overlay files and rotating diagnostics. Keep the folder private. Settings snapshots are saved up to once a minute when settings change, retaining 15. Restore from Diagnostics, then relaunch. Restore disarms auto-accept. Back up the database separately while Recall is closed.

On first launch with no JSON settings, Recall can import named picks, backups, bans, spells, rune page names and Arena favourites from the legacy `Leauge Auto Accept Config.txt`. Legacy chat and automation settings remain separate.

## Build from source

With the .NET 10 SDK, run from this folder.

    dotnet test tests -c Release
    dotnet publish src -c Release -r win-x64 --self-contained true -o dist

The Windows workflow builds test and Velopack artifacts. It does not publish a release. For a release, enable Actions on the fork and attach the resulting feed and packages together to a GitHub release. CI preview builds are unsigned. On a trusted Windows machine with the SDK, Velopack CLI and your own installed code-signing certificate, run [the signing script](tools/pack-signed.ps1) with the certificate thumbprint and release version. It verifies the installer signature. Never commit certificate files or private keys.

See [client integration and release checks](CLIENT.md) before distribution.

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

Upstream code and icon retain the original MIT notice in LICENSE. League of Legends and related game data belong to Riot Games. Game translations are bundled in `src/Locales` and can be rebuilt with [the locale generator](tools/localize_game.py). English search data is derived from [Riot Data Dragon 16.24.1](https://ddragon.leagueoflegends.com/cdn/16.24.1/data/en_US/champion.json) and the [CommunityDragon English string table](https://raw.communitydragon.org/latest/game/en_us/data/menu/en_us/lol.stringtable.json). The [reference generator](tools/reference.py) consumes Data Dragon item and summoner data plus CommunityDragon skins, Kiwi mode data and English strings. The original [catalogue script](tools/catalog.py) regenerates the fallback champion list and earlier tooltip snapshot. Game content and availability change by patch.
