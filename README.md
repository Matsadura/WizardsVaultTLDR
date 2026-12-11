# Wizard's Vault TLDR

A [Blish HUD](https://blishhud.com) module that shows your Wizard's Vault objectives in game, with tips from the GW2 Wiki's [Easy objectives](https://wiki.guildwars2.com/wiki/Wizard%27s_Vault/Easy_objectives) page on how to finish each one quickly.

![Daily tab](docs/daily.png)

## Features

- Daily, Weekly and Special objectives with your current progress and claim state
- Wiki tips under each objective, with waypoint and point of interest links you can click to copy into chat
- Tips for the map you're on are listed first
- Meta reward progress and time until reset
- Astral Acclaim balance (needs the optional Wallet permission)
- A notification when something is ready to claim
- A small tracker you can drag anywhere on screen
- Filters for PvE, PvP and WvW objectives, and an option to hide claimed ones
- A condensed daily block for the [Home Tab](https://github.com/entrhopi/Blish-HUD-Home-Tab) module
- Objective titles in your Blish HUD language

Progress refreshes every 5 minutes, after each map change and at reset. The wiki tips are cached for a day; use Reload Wiki to fetch them sooner.

![Weekly tab](docs/weekly.png)

![Mini tracker](docs/tracker.png)

## Installation

Download `WizardsVaultTLDR.bhm` from the [latest release](https://github.com/Matsadura/WizardsVaultTLDR/releases/latest) and put it in Blish HUD's `modules` folder, then enable it under Manage Modules.

The module needs the **Account** and **Progression** API permissions. **Wallet** is optional and only used for the Astral Acclaim balance.

## Home Tab

If [Home Tab](https://github.com/entrhopi/Blish-HUD-Home-Tab) is installed, **Wizard's Vault Daily** is available as an external block. Assign it to any quadrant in Home Tab's module settings.

The block is a condensed, read-only daily view: meta progress, objective progress and rewards. It follows this module's PvE/PvP/WvW filters and Hide Claimed setting, and clicking an objective opens the full window.

Home Tab is optional: this module loads normally without it, and the block becomes available when Home Tab is installed and enabled.

## Settings

![Settings](docs/settings.png)

You can set a key to open the window from the module settings. It isn't bound by default.

## Notes

The objectives come from the official GW2 API. If the list still shows yesterday's objectives after a reset, change maps once: the API only switches over after your account loads into a map.

Tips and locations come from the [Guild Wars 2 Wiki](https://wiki.guildwars2.com) and are only as complete as the wiki page. If an objective has no tip, consider adding one there.

## Building

Requires the .NET SDK and the .NET Framework 4.8 targeting pack.

```
dotnet build WizardsVaultTLDR.sln -c Release
dotnet test tests/WizardsVaultTLDR.Tests --filter "Category!=Live"
```

The module is written to `bin/Release/net48/WizardsVaultTLDR.bhm`.

## Feedback and contributing

- Found a bug? Open a [bug report](https://github.com/Matsadura/WizardsVaultTLDR/issues/new?template=bug_report.yml).
- Have an idea? Open a [suggestion](https://github.com/Matsadura/WizardsVaultTLDR/issues/new?template=suggestion.yml).
- A tip is missing or wrong? Edit the [wiki page](https://wiki.guildwars2.com/wiki/Wizard%27s_Vault/Easy_objectives); the module picks it up within a day.

Pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md) for how to build, test and submit changes.

## License

[MIT](LICENSE). Tips shown in the module come from the Guild Wars 2 Wiki. Guild Wars 2 is a trademark of ArenaNet.
