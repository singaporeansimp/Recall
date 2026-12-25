# Recall

**Optional auto-accept and a queue dashboard for League of Legends on Windows x64.** Recall runs in the system tray, tracks the current session and shows your champion preferences during draft.

> **0.1.0 preview** · Auto-accept starts off. Automated tests cover a simulated client. Live League behavior still needs verification.

[Profiles](#profiles) · [Champion pool fields](#champion-pool-fields) · [Notifications](#notifications) · [Build from source](#build-from-source) · [Windows builds](https://github.com/singaporeansimp/Recall/actions/workflows/recall.yml)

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

## Profiles

A profile holds one ordered champion pool, a ban reminder and an alerts switch. Each champion in the pool has its own saved notes. You can give the same champion different notes in different profiles.

1. Open **Profiles** and select **Default**. Keep **Match account, queue and assigned position automatically** checked for role switching.
2. Fill in the fields below and click **Save as new**. This copies the selected profile's pool. Start from an empty Default each time if you want separate empty pools.
3. Open **Champion pool** and check **Editing** at the top before adding champions.
4. To change an existing profile, select it in **Profiles**, edit the fields and click **Save**. **Remove profile** deletes that profile and its pool. At least one profile must remain.

| Field | Example | What to enter |
| --- | --- | --- |
| Name | `Ranked ADC` | A unique name. Capitalisation alone does not distinguish two names. |
| Riot ID | `Example#SG2` | Your game name and tag, including the `#`. Leave blank for any account. |
| Queue | `420` | One queue ID, such as `420` for Ranked Solo/Duo, or a mode string such as `CLASSIC`. Mode strings can cover several queues. Leave blank for any queue. |
| Position | `BOTTOM` | Use one League position code per profile. Top = `TOP`, jungle = `JUNGLE`, mid = `MIDDLE`, ADC = `BOTTOM`, support = `UTILITY`. Leave blank for any position. |
| Bans | `Draven, then Samira` | Optional plain-text reminder shown on Overview. Recall does not submit a ban. |
| Alerts for this profile | Checked | Allow event notifications through the channels you enable in **Notifications**. Auto-accept has its own global switch. |

### Ranked example with two roles

Choose your primary and secondary roles in League as usual. If you queue for ADC and support, set up these three profiles. Leave Riot ID blank on all three or use the same Riot ID on each.

| Name | Queue | Position | Example pool in priority order |
| --- | --- | --- | --- |
| Ranked ADC | `420` | `BOTTOM` | Jinx → Caitlyn → Kai'Sa |
| Ranked Support | `420` | `UTILITY` | Thresh → Nami → Leona |
| Ranked fallback | `420` | Leave blank | Your flexible picks |

**Overview follows the position League assigns in champion select.** A support assignment selects Ranked Support even if ADC was your first choice. Ranked fallback covers other positions and the time before your role is known, provided Recall already knows the queue. To give each autofill role its own pool, add profiles for the other three position codes.

All filled filters must match. Recall prioritises an account filter first, then queue, then position. For example, an account-specific fallback outranks a role profile with a blank Riot ID. For equally specific matches the manually selected profile wins if eligible, then the first matching profile in list order. If no profile matches, or automatic matching is off, Recall uses the manually selected profile.

**Editing and live selection are separate.** The check mark in **Profiles** controls the pool you edit and the personal notes shown in **Mayhem**. Automatic matching can show a different profile on **Overview**. To edit that pool, select its name in **Profiles** first.

**Export profiles** writes a JSON file including Riot IDs, filters and champion notes. **Import profiles** adds new profile names and skips duplicates. Review exports before sharing them.

## Champion pool fields

**Choose a champion from the dropdown. Every other field here accepts optional plain text.** You can write in English, use your own shorthand or leave a field blank. No SKU, skin ID, spell ID, rune page ID or special separator is required. Recall stores the text as a reminder. Entering a number simply displays that number.

| Field | Example for Jinx | How Recall uses it |
| --- | --- | --- |
| Search champions | `jin` | Filters the dropdown. Confirm that **Jinx** is selected before saving. |
| Rune page | `Jinx crit — Lethal Tempo` | A page name or a note about which runes to choose. It need not match a saved League page. Recall does not look up or equip runes. |
| Summoner spells | `D: Flash / F: Barrier` | A reminder of your two spells and preferred keys. The letters and slash are optional. |
| Preferred skin | `Star Guardian Jinx` | A cosmetic preference. Recall does not check ownership or equip the skin. |
| Tier | `S` | Your personal rating. New entries start at `A`. This label does not change priority or sort the list. |
| Build notes | `Crit build. If tanks stack armour, prioritise armour penetration.` | A short item plan, purchase order or situational reminder. Appears on the saved card, in Overview for the matching champion and in Mayhem. |
| Favourite augment combinations | `Tap Dancer + Firebrand` | A pairing or shortlist you want to remember in Mayhem. The plus sign is just punctuation. Recall does not validate the combination, change search ranking or select augments. |

Click **Save champion** before switching champions. Saving the same champion again updates that entry. Click a saved champion's name to edit it. Drag the handle or use **↑** and **↓** to set priority. **Remove** takes the champion out of this profile only.

Overview shows the ordered pool and ban reminder. When League reports a champion in that pool as your selection, Overview also shows the saved rune page, spells, skin and build notes. You still make those choices in League.

## Mayhem

Select a champion to see the manually selected profile's build notes and favourite augment combinations. Use **Search effects or items** to filter augment names and descriptions. Class keywords influence result order. Your notes and tier do not. Stars on the bench identify champions in the live profile's pool.

The team estimate counts primary marksmen as physical and primary mages as magic. Other classes are unclassified. This is a role estimate, not a damage calculation. The reference is an offline snapshot. An ellipsis marks omitted values. Check the client for current availability and effects.

## Statistics

A session begins when Recall launches. History is local and shared across profiles on this Windows account. Recall records observed results, queue and draft time, and infers a dodge when champion select returns to matchmaking.

If a result is missing, open **Statistics**, select the champion, optionally enter the signed LP change (for example, `+21` or `-18`) and click **Win** or **Loss**. Use **Refresh** to reload the view. Automatic Solo LP changes use client snapshots and can be inaccurate near division changes. Unknown LP is excluded from the total.

## Notifications

1. Enable **Alerts for this profile** in **Profiles** and click **Save**.
2. In **Notifications**, choose **Desktop popups**, **Play a sound** or both. For a custom sound, enter an absolute local WAV path such as `C:\Sounds\ready.wav` and click **Save sound**. Leave the path blank for the system sound.
3. For optional external alerts, open **Edit environment variables for your account** in Windows. Add the user variables for the channel you want, then quit Recall from the tray and relaunch it.

| Channel | User environment variables |
| --- | --- |
| Discord | `RECALL_DISCORD_WEBHOOK` with the full HTTPS webhook URL beginning with `https://discord.com/api/webhooks/` |
| Telegram | `RECALL_TELEGRAM_TOKEN` with the bot token and `RECALL_TELEGRAM_CHAT` with the destination chat ID |

Enable **Send events to configured channels** for remote delivery. **Send test to enabled channels** sends a real test to all enabled destinations. Remote events can include champion names. Keep tokens and webhook URLs private.

## Stream & settings

- **OBS** — Check **Enable OBS browser source**. In OBS add a Browser source, check **Local file** and choose the displayed `overlay.html` path. Enter a six-digit hex colour such as `#69E4CA` and click **Apply accent**.
- **Privacy** — Turn on **Hide Riot ID and rank in overview and overlay** before streaming. Keep the profile editor and exports off stream.
- **Appearance and startup** — Toggle **Light theme** or **Start Recall at sign-in** as desired. Startup uses the current Windows user's Run key.
- **Files and updates** — **Open data folder** opens the storage location below. **Check for updates** requires an installed build and published Velopack assets in this repository's releases.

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
