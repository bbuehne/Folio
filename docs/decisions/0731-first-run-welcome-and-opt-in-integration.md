# 0731. A first-run Welcome says what was installed; PATH and associations are opt-in choices made there or in Settings

- **Status:** Accepted (revisit); amended 2026-12-20 (the Welcome window is replaced by a notice and a document, see Amendment)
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

## Amendment (2026-12-20, owner decision): no Welcome window; a first-run notice and Getting Started

**Owner decision** (2026-12-20, folio-tdo): drop the Welcome window. On the first run after Setup Folio shows a notice bar that
does not take focus, saying what Setup installed and that nothing in Windows changed, with a button to Settings > Windows
integration, and opens a getting-started Markdown document in a tab.

**Why.** The window repeated the Windows integration page of Settings with its own copy of the switches, asked for choices
before the person had seen Folio do anything, and was a second window to place, focus and keep in step with Settings (its
wording was already read from the Settings catalogue for that reason). The facts it gave (installed for this account only,
where, nothing changed) fit in one calm line; the choices have one home, Settings; and a document teaches what Folio is for
better than a dialog. Nothing about the opt-in rule changes: PATH and file associations stay off until the person turns them on.

**What changes.**
- **When:** unchanged (`FirstRunWelcome.ShowAtStart`: Velopack's first-run flag, once per install; never in a background
  primary; the `FOLIO_TEST_INSTALL_ROOT` + `FOLIO_TEST_FIRST_RUN=1` hooks with an overridden data folder). `FirstRunWelcome`
  and `WelcomeInstallInfo` keep their names and the facts `Describe` computes (install folder, Start menu shortcut, update
  source).
- **The notice:** `RecoveryNoticeViewModel.ShowFirstRun` in the existing bar under the menu (`Controls/RecoveryBanner`, the
  bar of ADR 0800 and 0822; kind `FirstRun`). First line "Folio is installed for your Windows account only."; second line the
  install folder, the Start menu shortcut, "It did not change your file associations or your PATH", and where updates come
  from. Buttons **Windows integration...** (opens Settings on the `integration` page, `AppViewModel.ShowSettings(pageId)`, and
  hides the notice) and Dismiss. The bar never takes focus (ADR 0114) and is a polite UI Automation live region, announced
  once. It does not replace a crash notice that is still showing. It is shown before the What's new check, so a reinstall over
  an older data folder gets this notice rather than What's new.
- **The document:** `docs/GETTING_STARTED.md` (plain language: what Folio is for, open a folder, views, watch modes, change
  marks and F8, Local History, Activity and Follow Changes, Problems, Copy as Rich Text, Settings, the User Guide on F1) ships
  beside Folio.exe in `docs\` with the User Guide (folio-tdo) and opens in a tab. The tab shows a copy Folio writes into
  `<Cache>\Help` and marks read-only (Core `HelpDocuments`, ViewModels `HelpViewer`), with a notice that it is Folio's own
  help; the person cannot save over the install's copy. Help > Getting Started opens it any time.
- **The update check:** it no longer waits for a window; the startup check runs after the session as before and follows the
  saved `updates.checkOnStartup` (default on). The person turns it off in Settings > Updates and about.
- **Removed:** `Welcome/WelcomeWindow` (App.Wpf), `WelcomeViewModel`, `WelcomeChoice`, `IWelcomePresenter`,
  `AppViewModel.AttachWelcome`/`ShowWelcomeAsync`, the `app.welcome` command and File > Welcome to Folio. "Make Folio the
  default" (ADR 0735) keeps its Settings button and the once-per-run offer.
- **Tests:** the Welcome model and window tests became `HelpMenuTests` (ViewModels: the notice's text, button, dismissal,
  Settings page; the help commands), `MenuStructureTests` (App.Wpf: the bar loaded without a window, the documents in the
  build output) and `FirstRunNoticeTests` (FlaUI: a simulated first run shows the notice without focus, opens Getting Started,
  and the button opens Windows integration). `FirstRunWelcomeTests` (Core) stay as they were. Folio.Snap: the `welcome` shots
  left `m7.snap.json`; `m9-first-run.snap.json` (manifest field `simulatedFirstRun`) shoots the notice.
- **Which window (fix, 2026-12-20, found with Folio.Snap: "Main windows found: 2").** The first-run step runs after the
  session's windows, the command line's files and, in an automation run, Folio.Snap's first window (`AutomationHost
  .FirstWindowOpened`: that window is opened over the pipe after start-up) exist. `AppViewModel.ShowFirstRunAsync` puts
  Getting Started as a tab in the most recent window (`WindowViewModel.OpenBesideAsync`): at the end, not selected when the
  window already shows a document, selected when it is otherwise empty; a Getting Started tab already open stays where it is.
  The notice shows in that window's bar (the bar is shared by every main window). Only when no window exists is one opened.
  Nothing is brought forward, and a copy that cannot be written is logged, not shown as an error dialog. Tests: ViewModels
  `HelpMenuTests` (with a file, without files, no window at all, most recent of two windows, no first run, already open),
  UiTests `FirstRunNoticeTests` (a first run started with a file: one window, the file in front).

**Consequences.** Setup still changes nothing beyond Velopack's own uninstall entry and shortcut. A person who dismisses the
notice without reading it finds the same facts in Getting Started and the choices in Settings. Not verified: the notice on a
real Velopack first run (RELEASING.md 8.1, owner in Windows Sandbox).

**Alternatives considered.** Keep the window but make it informational only (still a second window that takes focus at the
moment Setup hands over); a toast notification (leaves Folio, can be suppressed by Focus Assist, and cannot open a Settings
page in Folio without activating it); only the document (the "nothing changed" fact belongs where the person looks first, under
the menu).

### Platforms

- **Logic:** Core (`FirstRunWelcome` decides when and what; `HelpDocuments` copies the shipped documents) and ViewModels
  (`RecoveryNoticeViewModel.ShowFirstRun`, `HelpViewer`, `AppViewModel.ShowFirstRunAsync`/`ShowFirstRunNotice`/`ShowHelpAsync`); the shell only
  draws the bar and opens the tab.
- **Platform services:** "first run after install" comes from the installer (Velopack's `OnFirstRun` on Windows) and the install
  facts from the install layout; both are read in the shell and handed to Core as plain values. Opening a tab and opening
  Settings are existing seams.
- **macOS:** same notice and document; the facts differ ("Folio is in Applications", no PATH or file associations changed, a
  `folio` command link offered in Settings). The first-run flag comes from the macOS installer or Sparkle; the notice text is
  built from the same record, so its wording moves with it.
- **iOS companion (iPhone, iPad):** desktop only; the companion has no install step to explain and no PATH. Getting Started
  could be shown as the companion's own first screen.
- **Data and protocol:** nothing stored or sent. The help copy lives in the cache folder and is rewritten on each show.
- **Web layer:** the document is rendered by the normal Markdown view; nothing WebView2-specific.
