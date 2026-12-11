# 0731. A first-run Welcome says what was installed; PATH and associations are opt-in choices made there or in Settings

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

Owner decision q15 (2026-12-11): the owner installed Folio and it gave no warning about what it would do or change. Keep
Velopack's one-click per-user install, but on the first run after Setup show a Welcome that says what was installed and
where, and offers "Add the `folio` command to my PATH" (opt-in, unchecked), "Use Folio for Markdown files" and "... HTML
files" (the existing toggles, off), applied only when the user clicks Done, and says how to change them later.

Velopack 1.2.161 (checked 2026-12-11 with Context7, docs `integrating/hooks` and `troubleshooting/debugging`, and the
package's XML docs): `VelopackApp.OnFirstRun(VelopackHook)` "is triggered when the application is started for the first
time after installation". Setup starts the app with `VELOPACK_FIRSTRUN` set; `Run()` reads and clears it and calls the hook
**during a normal launch** (unlike the FastCallback hooks the process keeps running). So the hook can only record the fact:
it runs before the command line, logging, the single-instance election and WPF (ADR 0700).

## Decision

- **First run.** `VelopackStartup.Configure` adds `.OnFirstRun(_ => IsFirstRun = true)`. Velopack runs only in an installed
  layout or for a hook argument (ADR 0700), so dev and test builds never see it.
- **What is described** (`Folio.Core.Integration.FirstRunWelcome.Describe`): an installed copy that follows its settings
  (`ShellIntegrationPolicy.FollowsSettings`: install layout, no `--data-dir`/`FOLIO_DATA_DIR`, no `--automation`): the install
  folder, `current\bin` (what PATH would get), the Start menu shortcut "Folio" (Setup's `--packTitle`, Start menu only), and the
  update source (`https://github.com/bbuehne/Folio/releases`) with the startup-check setting. Otherwise nothing.
- **When it opens by itself** (`FirstRunWelcome.ShowAtStart`): on Velopack's first run, in the primary, never in a `--wait`
  background primary. It opens after the session's and the command line's windows, owned by the most recent window, and the
  startup update check waits for it to close (then follows the choice made in it). Once per install: Velopack sets the
  variable only on Setup's launch. If another Folio is already the primary when Setup launches this copy, the launch forwards
  and no Welcome is shown (logged); the user can open it from File > Welcome to Folio.
- **Any time later:** File > Welcome to Folio (`app.welcome`, also in the command palette), available only when there is an
  install to describe (greyed in dev builds).
- **Focus.** Shown through `ShellActivation`: on a real first run it is activated (the user just ran Setup, which started
  Folio, so Folio coming forward is expected; Windows normally lets a process started by the foreground app come forward, not
  yet verified with Velopack's Setup); in no-activate runs (tests,
  automation, Snap, ADR 0114) it never takes the foreground.
- **Choices and writes** (`Folio.ViewModels.Welcome.WelcomeViewModel`): four checkboxes start from the current settings
  (defaults: PATH off, Markdown off, HTML off, "Check for updates when Folio starts" on; after a reinstall, the choices kept in
  settings.json). Ticking writes nothing. **Done** writes the choices in one `SettingsStore.Update` (only the keys that
  differ), and the installed primary's `ShellIntegrationFollower` applies them to the registry like any settings change
  (ADR 0724). **Not now**, Escape and the title bar close it without writing anything. A settings file that cannot be used keeps
  the window open with the store's message. The window says the choices can be changed in File > Settings, and that uninstall
  removes the PATH entry and associations.
- **Settings.** New key `shell.folioOnPath` (record `ShellSettings`, default false); Settings window section "Command line"
  with `Setting_FolioOnPath`. Migration of older installs: ADR 0724 amendment.
- **Layering.** Decisions in Core (`FirstRunWelcome`, `ShellIntegration`), the model in ViewModels (`WelcomeViewModel`,
  `IWelcomePresenter`, `AppViewModel.AttachWelcome`/`ShowWelcomeAsync`), the window and presenter in App.Wpf (`Welcome/`).
- **Test hooks** (honoured only with an overridden data folder, so never on a real profile): `FOLIO_TEST_INSTALL_ROOT=<absolute
  path>` describes a simulated install (the window says "Test run"); with `FOLIO_TEST_FIRST_RUN=1` it also opens by itself. The
  registry is never touched in that mode (the follower does not run with an overridden data folder). Folio.Snap's manifest
  field `simulatedInstallRoot` sets the first; `m7.snap.json` captures the `welcome` shot through File > Welcome to Folio.

## Consequences

- A fresh install changes the registry only for the uninstall entry and shortcut Velopack itself creates; Folio adds nothing
  until the user ticks a box and presses Done (or changes Settings).
- Setup's install hook still applies settings kept from an earlier install (a reinstall restores the user's choice, ADR 0724);
  the Welcome then shows those boxes ticked.
- Not verified: Velopack's first-run flag on a real install, whether the Welcome comes to the front after Setup, and the
  focus behaviour on Windows 10/11 (RELEASING.md 8.1, done by the owner in Windows Sandbox).

## Alternatives considered

- **A Velopack installer page or a custom Setup:** Velopack's Setup has no option pages; a custom bootstrapper is a much larger
  piece of software to sign and maintain.
- **Show the Welcome from the install hook:** FastCallback hooks have no UI and 30 s; the window must belong to the running app.
- **A "shown once" marker in Folio's data folder instead of Velopack's flag:** would show the Welcome again after deleting the
  data folder, and on dev builds; Velopack's flag is exactly "first start after this install".
- **A modal Welcome:** blocks the documents Setup's launch may have opened; a non-modal owned window is enough because nothing
  happens before Done.

## References

- SPEC 5.9, 9; owner decisions q14, q15; ADR 0050, 0114, 0377, 0700, 0702, 0720 to 0724; Beads folio-4x5.12
- https://docs.velopack.io/integrating/hooks , https://docs.velopack.io/troubleshooting/debugging
