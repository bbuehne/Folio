# Contributing to Folio

Thank you for wanting to help. Folio is a Windows app for reading and editing Markdown and HTML, built to be a safe, live window onto files that AI agents rewrite. It is in beta, so good bug reports are as useful as code.

## Ways to help

- **Try it and report what breaks.** Use the [bug report form](https://github.com/bbuehne/Folio/issues/new/choose). It asks for your Folio version, Windows build, the steps, and a sample file if you can share one.
- **Ask questions and share ideas** in Discussions.
- **Check the known limits.** The README and [docs/PROGRESS.md](docs/PROGRESS.md) list what is already known. Real screen reader testing and Windows 10 testing are especially welcome.
- **Send a pull request.** Read the rules below first.

Do not report security problems in a public issue. See [SECURITY.md](SECURITY.md).

## Before you write code

For anything bigger than a small fix, open an issue or a discussion first so we can agree on the approach. The product is defined by [SPEC.md](SPEC.md), which wins over everything else. The design is in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md). Past decisions are in [docs/decisions/](docs/decisions/). A change that goes against one of them needs a new decision record that says why.

If you use an AI coding agent, point it at [CLAUDE.md](CLAUDE.md) first. It holds the rules the agents in this repo follow. Those rules apply to you too.

## The rules for a pull request

1. **Tests are required.** Every change in behaviour comes with tests. Core logic gets unit tests. Rendering changes get snapshot tests against the fixtures. A user-facing shell feature gets at least one UI Automation (FlaUI) smoke test. A bug fix gets a test that fails without the fix.
2. **Never weaken, skip or delete a test to make it pass.** If a test is wrong, fix it and say why in the commit message.
3. **Pass the same gates CI runs, with zero warnings.** The .NET build treats warnings as errors. See "Run the checks" below.
4. **Do not change the originals under `fixtures/`.** Tests copy fixtures to a temporary folder first. Add a new fixture rather than editing one.
5. **Follow the file preservation rules.** Folio and its tools must never alter a user file except on an explicit save. A save must keep the encoding, byte order mark, per-line line endings and trailing-newline state exactly. Do not add code that rewrites a file on open, on reload or on view. Tests and automation use a temporary data folder (`--data-dir` or `FOLIO_DATA_DIR`), never the real app data.
6. **Keep the layers.** `Folio.Core` (no WPF, no WebView2) holds the logic. `Folio.ViewModels` references Core only. `Folio.App.Wpf` is a thin shell. `Folio.Web` talks to the host only through the versioned bridge. The Markdown module in `src/Folio.Web/src/markdown` stays free of Monaco, bridge and DOM imports. `tests/Folio.Architecture.Tests` and an ESLint rule enforce this.
7. **Mind the licenses.** New dependencies need a permissive license (MIT, Apache-2.0, BSD, ISC, MPL-2.0 or similar). No GPL or AGPL in anything that ships. Pin exact versions and add the dependency to [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) in the same commit. Check the library's current documentation instead of coding from memory.
8. **Generated files stay generated.** `Bridge/Generated/*.g.cs` is committed and never edited by hand. Regenerate it with `pnpm --dir src/Folio.Web run gen:bridge`. CI fails if the output drifts.
9. **Small commits, clear messages.** One logical change per commit. Say what changed and why. Do not force-push shared branches.
10. **Be honest in the description.** Say what you ran, what you did not run, and what you are unsure about.

## Run the checks

You need Windows 11, the .NET SDK version in `global.json`, Node.js and pnpm. Run these from the repository root:

```
dotnet build Folio.slnx -c Debug
dotnet test --solution Folio.slnx -c Debug --no-build
pnpm --dir src/Folio.Web install --frozen-lockfile
pnpm --dir src/Folio.Web run ci
pnpm --dir src/Folio.Web run test:e2e
node --test "tools/**/*.test.mjs" "connectors/**/*.test.mjs"
```

What CI runs, in order: web install and typecheck, lint, Vitest and build; bridge codegen drift check; Playwright; the tools tests; a Release .NET build with warnings as errors; the unit and architecture test projects; the FlaUI UI tests. Your pull request should pass all of them. CI is the final judge.

Notes:
- The UI tests start the real Folio and need an interactive desktop session. They use UI Automation patterns, not the real keyboard and mouse, so they should not take your focus. Set `FOLIO_NO_ACTIVATE=1` when you run them yourself.
- Some tests that depend on timing can be flaky on a busy machine. If you see one, rerun it and mention it in the pull request. Do not "fix" it by deleting it.
- If your change affects what the app looks like, take light and dark screenshots with `tools/Folio.Snap` (see its README), look at them, and attach or commit them under `docs/screenshots/`.

## Pull request checklist

- [ ] The change is described, with the reason for it.
- [ ] Tests added or updated. None weakened or skipped.
- [ ] `dotnet build` shows zero warnings. The checks above pass locally, or you say which you could not run.
- [ ] No edits to files under `fixtures/` (new fixtures are fine).
- [ ] File preservation rules respected. No write to a user file except on save.
- [ ] New dependencies are permissively licensed, pinned, and listed in `THIRD_PARTY_NOTICES.md`.
- [ ] Docs updated where behaviour changed: [docs/USER_GUIDE.md](docs/USER_GUIDE.md), [CHANGELOG.md](CHANGELOG.md).

## Licensing of contributions

Folio is released under the [MIT License](LICENSE). By sending a pull request you agree that your contribution is licensed under the same terms.

## Conduct

Be kind and be specific. Assume good faith. Criticise code and ideas, not people. Maintainers may close issues or pull requests that are abusive or off topic.
