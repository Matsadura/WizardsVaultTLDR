# Contributing

Thanks for wanting to help with Wizard's Vault TLDR. Bug reports, suggestions and pull requests are all welcome.

## Reporting a bug

Open a [bug report](https://github.com/Matsadura/WizardsVaultTLDR/issues/new?template=bug_report.yml) and include:

- the module version (Manage Modules shows it next to the name) and your Blish HUD version
- what you did, what you expected and what happened instead
- a screenshot if it's a display problem
- the relevant part of Blish HUD's log, if there is an error. You'll find it in `Documents\Guild Wars 2\addons\blishhud\logs`. Lines from this module mention `WizardsVaultTLDR`.

Never post your API key. The module doesn't log it, so don't add it to a report.

## Suggesting a feature

Open a [suggestion](https://github.com/Matsadura/WizardsVaultTLDR/issues/new?template=suggestion.yml). The most useful suggestions explain the problem first: what you were trying to do in game and what got in the way. A rough idea of the solution is welcome too, but the problem matters more.

Before opening one, search the [existing issues](https://github.com/Matsadura/WizardsVaultTLDR/issues?q=is%3Aissue) in case someone already asked. If they did, add a 👍 or a comment there instead.

Some things are out of scope:

- Anything the GW2 API doesn't provide, such as claiming rewards or seeing objectives you haven't been assigned.
- Features that break ArenaNet's policy on third-party programs, such as anything that automates gameplay.

## Missing or wrong tips

Tips and waypoints come from the GW2 Wiki page [Wizard's Vault/Easy objectives](https://wiki.guildwars2.com/wiki/Wizard%27s_Vault/Easy_objectives). If a tip is missing or outdated, the best fix is to edit that page: every player of the module gets the change within a day. Open an issue here only if the wiki has a tip but the module shows it wrong or not at all.

## Pull requests

1. Open an issue first for anything bigger than a small fix, so we can agree on the approach before you spend time on it.
2. Fork the repo and create a branch from `main`.
3. Build and run the tests:

   ```
   dotnet build WizardsVaultTLDR.sln -c Release
   dotnet test tests/WizardsVaultTLDR.Tests --filter "Category!=Live"
   ```

4. Test the change in game: copy `bin/Release/net48/WizardsVaultTLDR.bhm` into Blish HUD's `modules` folder and restart Blish HUD.
5. Open the pull request and fill in the template.

A few guidelines:

- Follow Blish HUD's module guidelines on [UI/UX](https://blishhud.com/docs/modules/module-citizen/friendly-ui-ux) and [stability](https://blishhud.com/docs/modules/module-citizen/ensuring-stability).
- Use the Gw2Sharp client Blish HUD provides for any API endpoint it supports.
- Keep changes focused: one fix or feature per pull request.
- Add a test when you change the wiki parser, title matching or reset logic. Those are the parts the tests can reach without Blish HUD.
- Commit messages are short and follow [Conventional Commits](https://www.conventionalcommits.org), for example `fix: keep tracker inside the screen`.

By contributing, you agree that your contribution is released under the [MIT License](LICENSE).
