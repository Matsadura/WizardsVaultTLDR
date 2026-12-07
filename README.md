# Wizard's Vault Guide (Blish HUD module)

Shows your Guild Wars 2 Wizard's Vault objectives (Daily, Weekly, Special) with live progress and claim state, alongside fast-completion tips and copyable waypoint chat links from the GW2 Wiki page [Wizard's Vault/Easy objectives](https://wiki.guildwars2.com/wiki/Wizard%27s_Vault/Easy_objectives).

## Features

- Corner icon toggles a resizable window with Daily / Weekly / Special tabs, a **Hide Claimed** toggle, **Refresh** and **Reload Wiki**.
- Styled after the game: Blish HUD's standard window texture with Daily / Weekly / Special as side tabs (using the game's Wizard's Vault icons), game-style buttons, and the game's Astral Acclaim, waypoint and point-of-interest icons.
- A meta banner on the Daily and Weekly tabs shows meta-chest progress, a status badge (Ready to Claim / Claimed) and the time until reset.
- Objective cards show three states: in progress, completed (gold border with a "Claim in Vault" badge) and claimed (dimmed with a checkmark). Ready-to-claim objectives sort to the top.
- Wiki tips appear under each objective in a table modelled on the wiki's: location on the left, notes on the right. Waypoints and points of interest show inline with a map marker and their `[&…]` code; click one to copy it. Objectives with more than three tips collapse behind a "Show N more tips" link.
- Progress refreshes every 5 minutes, at each daily/weekly reset, and 4 seconds after each map change, because a map load is what makes the API return objectives for the new reset.
- Objective titles follow Blish HUD's language setting. Wiki matching always uses the English titles, so tips work in every language.
- When no wiki entry matches exactly, tips are borrowed from a narrower objective whose title words all appear in this one, labelled "Tips from a similar objective".
- Tips on your current map are listed first and marked, and in-progress objectives with such tips sort near the top ("On this map" badge).
- A notification appears when objectives become ready to claim (toggle in settings).
- Settings: a keybind to toggle the window (unset by default), PvE / PvP / WvW track filters, an option to hide the corner icon, and an optional draggable mini tracker showing daily and weekly progress. The tracker hides on loading screens, character select and the world map.
- The status line shows your Astral Acclaim balance when the optional **wallet** API permission is granted. The meta banner shows how much Acclaim is left to earn.
- Right-click an objective to open its section on the wiki (or a wiki search when there are no tips).
- Follows Blish HUD's [module guidelines](https://blishhud.com/docs/modules/module-citizen/ensuring-stability): failures are caught and logged as warnings, and if a firewall or anti-virus blocks a web request or file write, Blish HUD's own notice tells the user.

## Build

Requires the .NET SDK (any recent version) and the .NET Framework 4.8 targeting pack. Builds against Blish HUD 1.3.0 (latest) and its bundled Gw2Sharp 1.7.4; the module requires Blish HUD 1.3.0 or newer.

```powershell
dotnet build -c Release
```

The output is `bin/Release/net48/WizardsVaultGuide.bhm`. The `BlishHUD` NuGet package's own build target zips the dll, `manifest.json` and `ref/` into it. Blish HUD's dependencies are excluded (`ExcludeAssets="runtime"`, `CopyLocalLockFileAssemblies=false`) because Blish HUD already ships them. Copy the `.bhm` into Blish HUD's `modules` folder.

### Tests and CI

```powershell
dotnet test tests/WizardsVaultGuide.Tests --filter "Category!=Live"
```

The tests cover the wikitext parser, title matching, and the reflection the module uses to read its API token (they fail if a Blish HUD or Gw2Sharp upgrade renames those members). Tests tagged `Live` parse the real wiki page and need network access.

GitHub Actions builds and tests every push and pull request, re-runs the live wiki test weekly to catch page layout changes, and uploads the `.bhm` as an artifact. Pushing a tag `vX.Y.Z` that matches `manifest.json`'s version publishes a GitHub release with the `.bhm` attached.

## How it works

| File | Role |
| --- | --- |
| `Services/WikitextParser.cs` | Parses the page's wikitables (`rowspan`-grouped tips, multi-line notes) and turns the markup into plain text. |
| `Services/WikiGuideService.cs` | Downloads the page through the MediaWiki API, resolves waypoints to chat links and caches the result for 24 hours in the module's `wizardsvaultguide` directory. |
| `Services/TitleMatcher.cs` | Matches API objective titles to wiki entries (exact, plural-insensitive, then the "similar objective" subset rule). |
| `Services/VaultApiService.cs` | Calls `/v2/account/wizardsvault/{daily,weekly,special}` and the wallet, localizes titles, detects stale data from before a reset and reports newly claimable objectives. |
| `UI/*` | The window, objective cards (with inline rich-text links), meta banner and empty states. |

### Choices that differ from the original spec

- **Waypoint chat links.** The wiki page contains no literal `[&…]` codes. It names places with templates such as `{{waypoint|Village Waypoint}}`. The module resolves those names with the same Semantic MediaWiki lookup the template itself uses (`Has location type` / `Has canonical name` → `Has game id`). It then encodes each id as a chat link: byte `0x04` followed by the id as a little-endian `uint32`, base64-encoded. It still picks up any literal `[&…]` codes, should the page add them.
- **Wizard's Vault API.** Gw2Sharp 1.7.4 has no Wizard's Vault endpoints, and every Blish HUD release up to 1.3.0 ships that version, so `Gw2ApiClient.V2.Account.WizardsVault` does not exist. The module calls the endpoints directly with the subtoken Blish HUD issues to it. Neither library exposes that token publicly, so the module reads it through reflection. If a future Blish HUD changes this, the module logs a warning and shows the permissions empty state.
- **Stale data after reset.** For each reset period the module stores the set of objective ids it saw, in `vault_state.json`. If the same set comes back after the next reset (daily 00:00 UTC, weekly Monday 07:30 UTC), the data counts as stale and the "Change maps in-game…" empty state appears.
