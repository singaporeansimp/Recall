# Client integration and release checks

Recall connects to the local League client. Riot describes the [League Client API](https://developer.riotgames.com/docs/lol#league-client-api) as unsupported and requests details of integrations through the Developer Portal. Review the [general developer policies](https://developer.riotgames.com/policies/general) before distribution. No approval, account safety or patch compatibility is implied.

| Purpose | Local client resource | Use |
| --- | --- | --- |
| Game flow | lol-gameflow/v1/session, gameflow-phase and draft event topics | Read phase, mode and queue. Events wake the polling loop. |
| Ready check | lol-matchmaking/v1/ready-check | Read state and previous response. |
| Acceptance | lol-matchmaking/v1/ready-check/accept | Opt-in POST, subject to ready-check rules. The desktop app's only League write. |
| Lobby | lol-lobby/v2/lobby | Read member count and position preferences. |
| Champion select | lol-champ-select/v1/session and pickable-champion-ids | Read visible draft actions, team, timer, exclusions and selections. |
| Profile and inventory | lol-summoner/v1/current-summoner, lol-perks/v1/pages, lol-champions/v1/inventories/{id}/skins-minimal | Match accounts and display available loadouts. |
| Patch | lol-patch/v1/game-version | Choose a compatible catalogue. |
| Session results | lol-ranked/v1/current-ranked-stats, lol-end-of-game/v1/eog-stats-block, lol-match-history/v1/products/lol/current-summoner/matches | Reconcile local history, statistics and estimated solo LP. |

The original console project is retained for source compatibility. Automatic picks, bans, trades, spell and rune changes, chat, declines and requeueing remain outside the desktop application. Riot's game integrity guidance calls for preserving player decisions. The original console application's claims about regional safety have not been verified.

## Release checklist

- Run the headless suite and Windows packaging workflow. Check the unsigned preview on an attended Windows machine, including launching before and after League.
- Test one-shot acceptance, decline preservation, expired timers, party-size failure and account switching. Confirm the actual accepted status in League. Test keyboard conflicts, tray exit and native alerts.
- Verify primary, secondary and autofill assignments. Check draft data against League with an empty role pool, a missing inventory and an unavailable rune page.
- Compare completed game IDs, item and combat totals, notes and LP after promotion. Confirm streamer privacy in OBS. Verify that disabling remote messages stops delivery.
- Check update fallback with no network. Test migration and restore on a copy of existing settings and history. Exercise the signed installer on a trusted machine before publishing a signed release.
