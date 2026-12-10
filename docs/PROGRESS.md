# Progress

Updated at every gate (SPEC 8.1) and whenever a blocker, deferral or temporary change is made. Beads (`bd ready`) is the work queue; this file is the narrative state. ADRs live in `docs/decisions/`.

Per-milestone template (copy for M1..M8):

```
## Mn <name>  (status: not started | in progress | gate passed, tag mN)
### Built
### Deferred (each item: what, why, Beads id)
### Known issues
### Decisions (ADR links, owner decisions)
```

Temporary changes: any "temporary" removal/replacement/workaround must be listed under Known issues with its Beads issue and the plan for the real fix.

Blockers needing the owner (SPEC 9.4) go in the "Blockers" section below and in a Beads issue.

## Blockers
None.

---

## M0 Scaffold  (status: gate passed, tag m0, 2026-12-09)

### Built
- Repo hygiene: global.json (SDK 10.0.302), build props with warnings as errors, central package pins, .gitattributes keeping `fixtures/**` byte-exact, MIT license (folio-53h.1).
- `docs/ARCHITECTURE.md` with bridge v1 design (folio-53h.4); 32 ADRs in `docs/decisions/` (folio-53h.5).
- `CLAUDE.md`, `AGENTS.md`, this file (folio-53h.6). `docs/EXECUTION_PLAN.md`. Beads graph for M0-M8 (92 issues).
- Fixture corpus, 68 files incl. 13 byte-exact encoding variants with SHA-256 manifest (folio-53h.7).
- Agent simulator (11 save patterns) and large-file generator, 42 tests (folio-53h.8).
- `Folio.slnx`: Folio.Core (ContentHash), Folio.ViewModels (empty), Folio.App.Wpf (launchable window), tests: Core 7, Architecture 4, FlaUI UI 2 (folio-53h.2). xUnit v3 on Microsoft.Testing.Platform v2.
- Folio.Web: Vite 8 / TS 6 / pnpm, ESLint markdown isolation rule, Vitest 8 tests, Playwright e2e asserting no non-local requests (folio-53h.3).
- Web bundle built into the app output as `web/` by MSBuild, incremental (folio-53h.13).
- Graphify graph and `.graphifyignore` (folio-53h.10).
- GitHub Actions CI on windows-latest + Dependabot (folio-53h.9); repo bbuehne/Folio (folio-53h.11). First CI run green, including FlaUI on the hosted runner.

### Gate M0 results (2026-12-09)
- `dotnet build Folio.slnx`: 0 warnings, 0 errors.
- .NET tests 13/13 (Core 7, Architecture 4, UI 2); Vitest 8/8; Playwright 1/1; tools 42/42. CI run 48414371026 green.
- Screenshots: not applicable in M0 (Folio.Snap is an M1 task, folio-72m.12).

### Deferred
None.

### Known issues / follow-ups
- `Folio.ViewModels.Tests` removed until ViewModels has code: MTP fails zero-test runs (exit 8). Recreated in folio-72m.7.
- `graphify path` cannot prove absence of WPF references; layering is enforced by the architecture test only (ADR 0029).
- Remark plugins must accept the syntax in `fixtures/markdown/emoji-deflist-subsup-mark-abbr.md` (folio-7aq.4).
- `error.tex` line 10 unverified against real Tectonic output (folio-7kw.3).
- Windows: readers without FileShare.Delete break agents' atomic saves; Folio must open files with ReadWrite|Delete sharing (notes on folio-72m.1, folio-e33.1).
- Commits use the GitHub noreply author email (repo-local git config), because the owner's account blocks pushes exposing the private email.

### Decisions
- Owner q1: repository bbuehne/Folio, private, MIT (ADR 0002).
- Owner q2: bridge, WebView2 hosting and Monaco moved into M1 (ADR 0003; SPEC 7 updated).
- Owner q3: make bbuehne/Folio public before M7; Velopack feed = its GitHub Releases (ADR 0033).
- ADR index: `docs/decisions/README.md`.

---

## M1 Shell  (status: gate passed, tag m1, 2026-12-10)

Written for Gate M1 (folio-72m.16) on 2026-12-10 from the Beads closes, notes and ADRs. Gate results are only in "Gate M1 results"; other test counts below are figures reported when each task closed.

### Built

**File I/O and exact preservation (SPEC 5.3)**
- `folio-72m.1`: open and save with byte-exact preservation of encoding, BOM, per-line terminators and trailing-newline state; open-time round-trip check (a file that does not round-trip opens read-only); binary refusal and Windows-1252 fallback; atomic save (temp file plus `File.Replace` with backup, in-place for hard-linked files, read-only files refused). ADR 0016, 0031, 0034. At close: 50 MB loads in about 140 ms and retains about 97 MiB.
- `folio-72m.17`: `AtomicFile` and `SharedFile` (read with `ReadWrite|Delete` sharing, no handle held across saves, so agents' atomic saves are never blocked) shared by documents, settings and recents.
- `folio-72m.3`: recent files (20) and folders (10), pins exempt, path identity, pruning after first paint. ADR 0058 to 0061, 0182. `folio-72m.19`: `RecentPath` identity, Save As onto an already open path refused, in-flight save tests (ADR 0063 amendment).
- `folio-72m.21`: Alt+F4 per window, folder argument shows a "folders arrive later" notice (ADR 0181), prune recents at startup, the Windows read-only attribute shown as file state from first paint (ADR 0180).

**Windows, tabs, drag and tear-off (SPEC 5.1)**
- `folio-72m.7`: window, tab, app and command view models and the command registry (CommunityToolkit.Mvvm 8.4.2). ADR 0062 to 0064.
- `folio-72m.8`: WPF shell: windows, tabs, menus, status bar, Fluent theme, light and dark. ADR 0070 to 0072, 0183.
- `folio-72m.10`, `folio-72m.28`: reorder, tear-off, cross-window moves, "Move to new window", "Merge all windows". Mouse capture with the rules in `TabDragTracker`; a moved tab's editor is recreated in the target window after draining its last edits. ADR 0140 to 0142, 0130.

**Single instance, CLI, `--wait` (SPEC 5.9)**
- `folio-72m.5`: hand-written CLI parser, exit codes, mutex election, current-user named pipe, protocol v1 with hello/welcome and capabilities. ADR 0040 to 0042. 12 in-process and 6 real-process launches give exactly one primary.
- `folio-72m.18`: a `--wait` launch never becomes the primary; it starts a background primary and waits as a client; Ctrl+C exits 6. Verified end to end by a UI test that runs a real `git commit`. ADR 0150.
- `folio-72m.33`: pipe security keyed on the token's user SID, server-side same-user and same-elevation check. `folio-72m.34`: a foreign pipe or mutex ends the launch with exit 3. `folio-6rf`: the client checks the server process's user and elevation. ADR 0041 amendments.

**Session restore and hot exit (SPEC 5.1, 5.10)**
- `folio-72m.4`: content-addressed hot-exit buffers, atomic session file, window placement in DIPs. ADR 0080 to 0082. At close: a 20 MB buffer flushes in 37 ms and restores in 52 ms.
- `folio-72m.20`: restore into the view models, exit flow with hot exit, window placement in the shell, snapshot updates. ADR 0100 to 0103.
- `folio-72m.24`, `folio-72m.26`: view state (caret, scroll, zoom) round-trips through Monaco and the session; Ln/Col shows at once.

**Settings, autosave, logging**
- `folio-72m.2`: settings schema and live JSON store (tolerant read, key-level atomic write, never overwrite an unreadable file). ADR 0050 to 0052. `folio-72m.14`: Settings window applying changes immediately, optional autosave (off by default). ADR 0160 to 0164. `folio-72m.30`: an autosave-blocked reason shows in the status bar.
- `folio-72m.6`: logging through Microsoft.Extensions.Logging with an in-house rolling file sink. ADR 0055.
- `folio-72m.31`: `.tex` opens as text with highlighting, no rendered view, no association toggle (owner q7, ADR 0200).

**Message bridge v1, WebView2 hosting, Monaco (owner q2)**
- `folio-7aq.1`: protocol v1 with TypeScript types as source, generated C# records, golden contract files, envelope-level chunked transfers, origin validator. ADR 0045 to 0049.
- `folio-7aq.2`: one lazy WebView2 environment, per-tab lockdown, recovery from Core, suspension. 50 MB `doc.open` end to end 2.0 to 2.6 s with a longest UI wait of 9 to 32 ms at the time. Microsoft.Web.WebView2 1.0.4370.26. ADR 0090 to 0092.
- `folio-7aq.3`: Monaco 0.58.0 raw editor, selected features and Monarch languages, host edits echoed once, render state, themes. ADR 0120 to 0124.
- `folio-72m.22`: one editor per tab hosted by `WindowEditorHost`, `BridgeSession`, flush-and-hash check before every save, live-editor cap of 8 (owner q5), one build id for host and page. ADR 0130 to 0133.
- `folio-72m.27`: pre-warmed spare editor; open to render-complete went from 336 to 447 ms to 53 to 194 ms (median, Debug, one machine). ADR 0018 and 0130 amendments.
- `folio-72m.23`, `folio-72m.29`: CI stalls diagnosed. The UI-latency assertion now measures a posted message, and `WebViewBridgeTransport` wakes the UI thread without taking the dispatcher lock. ADR 0092 and 0134. The limit stayed at 250 ms.
- `folio-72m.9`: interim editor surface, closed with no close reason recorded; the Monaco editor is the editor.
- `folio-6oh`: the WebView2 environment, controllers and transport run on a dedicated STA thread; the UI thread only hosts a child window as the controller's parent (ADR 0135). It removed the UI-thread waits during controller creation that failed CI (a frozen-browser test went from 1148 ms to 61 ms of UI wait). `folio-72m.35`: UI Automation searches in the FlaUI tests are scoped so they cannot time out on a slow runner.
- `folio-72m.36`: Alt access keys, lone Alt, F10 and focus return from the palette, dialogs, Alt+Tab and the menu bar, on the ADR 0135 thread layout (ADR 0136, including the one-press Esc amendment).

**Command palette, jump list**
- `folio-72m.15`: command palette (Ctrl+Shift+P) over the command registry, new default shortcuts. ADR 0165. `folio-72m.11`: taskbar jump list from the recent store through the `IJumpListSink` seam. ADR 0184.

**Folio.Snap and automation**
- `folio-72m.12`: `tools/Folio.Snap` driven by `tools/Folio.Snap/m1.snap.json`; eight automation commands on the pipe behind `--automation` and a data-dir override; `PrintWindow` capture; no-activate mode so test and Snap runs never take the foreground. ADR 0110 to 0114. Screenshots are in `docs/screenshots/m1/` (12 files) and `docs/screenshots/m1/wip/`.

**Test infrastructure**
- `Folio.App.Wpf.Tests`: real WebView2 and WPF controls in process, with a UI-latency probe and a stall sampler (ADR 0134).
- `Folio.UiTests` (`folio-72m.13`): FlaUI smoke tests per M1 feature (map in `tests/Folio.UiTests/README.md`), UI Automation patterns only (ADR 0072), serial.
- `folio-72m.32`: `ForegroundGuard` fails a test when a launched Folio takes the foreground. `folio-72m.25`: a flaky session test fixed.
- `Folio.Core.IpcTestHost` for real-process single-instance tests; `ReferenceRulesTests` in `Folio.Architecture.Tests`.
- Last counts reported at task close (not a gate run): Core 804, ViewModels 297, Architecture 4, App.Wpf 146, UiTests 47 of 47.

### Gate M1 results
Gate run 3, 2026-12-10, at `d2c7952` (after `folio-6oh`, `folio-72m.35`, `folio-72m.36` and the one-press Esc fix), owner's machine, `FOLIO_NO_ACTIVATE=1`:
- `dotnet build Folio.slnx -c Debug`: 0 warnings, 0 errors (warnings as errors).
- xUnit, per project: Core 804, ViewModels 297, Architecture 4, App.Wpf 196, UiTests (FlaUI) 47, all passed. The solution-level summary of run 2 reported 1292 against a per-project 1299 with the same tests discovered; that gap is unexplained and is why counts are taken per project.
- Web: `pnpm run ci` (typecheck, lint, Vitest 190 in 12 files, build) passed; Playwright 26 passed; `node --test` tools 42 passed.
- Folio.Snap: 12 shots regenerated from `tools/Folio.Snap/m1.snap.json`. Ten are byte-identical to those inspected by eye at gate run 2; the two restore-notice shots differ only in the random temp folder in their paths and were inspected again (light and dark correct). `settings-light/dark.png` come from `SettingsWindowTests` with `FOLIO_SETTINGS_SHOTS`, inspected at run 2. Seen by eye: a small chevron artifact next to the Theme combo box in the settings shots (cosmetic, not filed separately); the restore-notice paths show the local user name (`folio-a3w`).
- `graphify update .` run and `graphify-out/GRAPH_REPORT.md` committed. Layering: `Folio.Architecture.Tests` 4/4.
- CI: run 48481840495 for `d2c7952` (the gate code) green; the run for the tag commit is recorded in the `folio-72m.16` notes.
- Owner real-key check: first pass 2026-12-10 found two failures (`folio-72m.36`), fixed by ADR 0136. Re-check, same night, with a real keyboard on the gate build: Alt+F, Alt+V, Alt+W open their menus, but Esc first left the header in menu mode (fail), fixed by the one-press Esc amendment of ADR 0136 (`d2c7952`). After the fix every step passed: Alt+F/V/W then one Esc returns typing to the editor; lone Alt then F, and lone Alt then Esc; F10 and Shift+F10 (Monaco's context menu); Ctrl+Shift+P then Esc, and after running a palette command; Alt+click adds a cursor and Alt+Up/Down moves a line without highlighting the menu bar; Alt+Tab away and back, closing Settings, and cancelling the Ctrl+W save prompt all return typing to the editor; Tab, Shift+Tab and Ctrl+Z. Not checked: AltGr and IME (no such layout or input method installed).

### Deferred (each item: what, why, Beads id)
- **LaTeX document support is out of 1.0.** Owner decision 2026-12-10 (ADR 0200). Moved to the post-1.0 epic `folio-06s` (P4, deferred) with `folio-7kw.1` to `.5` (Tectonic acquisition, compile service, log parser, PDF view and error panel, SyncTeX). ADR 0013 stays Proposed. Math in Markdown (KaTeX) is not affected.
- **Interactive launch that exits 3 shows a message** (`folio-lt8`, M8). A launch with no console that cannot reach or become the primary logs and exits 3 with nothing visible. Also maps `AutomationClient.ConnectAsync`'s `UnauthorizedAccessException` to a defined error. Why deferred: needs shell UI and its own FlaUI coverage; the condition is rare.
- **High integrity label on the elevated instance pipe** (`folio-sp0`, M8). Closes the small time-of-check window of the client's server-process check (ADR 0041 amendment, `folio-6rf`). Needs an elevated test run.
- **Built-in MCP server `folio mcp`** (`folio-8mi`, M7). Owner decision q8, 2026-12-10 (SPEC 5.9).
- **Encoding and line-ending commands** (`folio-7aq.16`, M2). The status bar already shows both; changing them is M2.
- **Rendered and split views, link opening, remote-content opt-in, `render.completed`, `fs.readRelative`, clipboard image paste** (M2 epic `folio-7aq`). In M1 the View menu and the saved view mode exist, but only the raw editor has content. `link.open` is not built, so links in pages are only denied.
- **External change detection, the change monitor and diff view** (M3). Only the settings file is watched in M1. A tab restored from a file that changed while Folio was closed is the one case that asks before overwriting (ADR 0100).
- **Folders on the command line and folder entries in the jump list and recents** (M5, ADR 0181): a folder shows a notice.
- **Seams not built as interfaces:** `IShellIntegration` and `IWebSurfaceFactory` (ARCHITECTURE section 2); print and capture of the page arrive with M6.
- **Hibernation of long-hidden editors** (ADR 0018): not needed so far, kept as an M8 option.
- **Follow-ups filed at the gate:** user keybinding overrides (`folio-lxc`, ADR 0064, 0165); `hc-light` Monaco theme and a high-contrast and accent-colour check (`folio-1zp`, ADR 0071, 0124); the page-side error view for an incompatible bridge version (`folio-chl`, ARCHITECTURE 6.3); keeping a user edit that races an in-flight host edit (`folio-4mr`, M3, see Known issues); Monaco large-file mode with a 50 MB model (`folio-3ep`, ARCHITECTURE 4.5); the spare in a Release build and on slower hardware (`folio-fh3`, ADR 0018 amendment); neutral paths in Snap's restore-notice shots (`folio-a3w`).

### Known issues
**Never verified with real input or real hardware (all UI tests are forbidden real input, ADR 0072, and run in no-activate mode, ADR 0114):**
- A real mouse drag of a tab (reorder, tear-off, drop onto another window). The decision logic, the event conversion and the window moves are tested in process and by UI Automation; real mouse capture, `WindowFromPoint` over overlapping windows and a drag across monitors are not (ADR 0140).
- Ctrl+C or Ctrl+Break in a real console for a `--wait` launch. Exit 6 is exercised below the handler only; generating console control events from a test would hit the test runner (ADR 0150). `AttachConsole` with redirected handles was checked on Windows 11 build 26200 only.
- Mixed-DPI multi-monitor setups and a taskbar at the left or top for window placement restore; only one monitor was tried (ADR 0102).
- The command palette with real keys: Escape, focus loss and focus returning to a real WebView2 editor after the palette closes. Gestures are checked as bindings and as UI Automation `AcceleratorKey` values, not as key presses (ADR 0064, 0072, 0165). The owner's real-key check of 2026-12-10 found two failures: Alt menu keys from the editor, and focus not returning after the palette (`folio-72m.36`). Both are fixed on the ADR 0135 design in ADR 0136. The routing table and the focus logic are unit tested; the owner's real-key re-check passed (see Gate M1 results); AltGr and IME remain unchecked.
- The jump list applied to a real taskbar. Mapping, quoting, the cap and the service with a fake sink are tested; `WpfJumpListSink` is not exercised, and the jump list is never applied with a data-dir override (ADR 0184).
- The normal activating path: every test and Snap run uses no-activate mode, and `AllowSetForegroundWindow` against the foreground lock is not tested (ADR 0114). `ForegroundGuard` polls every 25 ms and can miss a shorter flash.
- High-contrast and accent-colour changes were checked by eye only for light and dark (ADR 0071).
- The exit-3 path through `Folio.exe` end to end, a real other account's pipe and an older build's pipe (`folio-72m.34` close note; Core tests use stand-in pipes).
- A real elevated server against a non-elevated client could not be produced without UAC changes; `folio-6rf` is covered by rule and stub tests.

**CI-only verification:** the elevated pipe fix (`folio-72m.33`, ADR 0041 amendment). On an elevated runner the pipe owner differs from the default owner a git-launched process has; locally (not elevated) the old and new code cannot be told apart. The CI run 48450698603 for the commit that closed `folio-72m.33` finished green; runs for later commits were still pending when this was drafted. The gate must re-check CI.

**WebView2 creation waits** (`folio-6oh`) were fixed by ADR 0135 and no longer block the UI thread. The 250 ms foreground-wait limit in the 50 MB and new-tab tests can still fail intermittently on a slow or loaded machine with a document of any size; the log then shows the wait before `doc.open` with near-zero UI CPU (ADR 0092 amendment). Background-priority WPF work can be delayed by up to about 270 ms during a 50 MB transfer on a slow machine; shell code must not depend on it. Other cross-thread `Dispatcher.InvokeAsync` callers (`AutomationHost`, `PrimaryShell`, `WpfUiDispatcher`, `BridgeSession`) could still cause the lock inversion of ADR 0134 if they ever run in a hot loop; the fix there rests on 2 to 3 local runs per setup, not on a captured transport-held stall.

**Memory cost of the spare:** one idle spare adds one renderer, about 61 to 64 MiB private (ADR 0018 amendment). Monaco costs about 50 MiB private per live tab. With 20 tabs and the cap at 8, 823 to 853 MiB private was measured before the spare existed; suspension did not lower private bytes. The disposal thresholds (90 percent memory load, under 1 GiB free) are a judgment call and were not tuned; a user who alternates windows rebuilds the spare on each switch. `MemoryUsageTargetLevel = Low` on the idle spare was not tried. All figures are Debug builds on one machine.

**Other**
- A user edit that arrives while a host edit is in flight is dropped (logged) and the page is reopened from Core (ADR 0131). In M1 the host edits only on revert, so the window is small; M3 auto-reload must not lose a keystroke this way.
- A moved or cap-evicted tab loses the page's undo history (ADR 0130). Reparenting a WebView2 was never tried (ADR 0019 amendment).
- Monaco `isFlush` and `isEolChange` events are not forwarded; the page reports `error.report` and the next flush hash check finds any real difference (ADR 0120). A lone CR left directly before a LF saves as one CRLF break.
- Editor font family, tab size and insert-spaces are fixed defaults because the settings schema has none yet (ADR 0131).
- A page suspended by the operating system under memory pressure, as opposed to `TrySuspendAsync`, is not covered by any test (ADR 0142). `log.write` and `error.report` from the spare before adoption are dropped (ADR 0018 amendment).
- Restoring a dirty tab reads its file twice (ADR 0100). The session on disk can trail the UI by up to 5 s (ADR 0103).
- Screenshots: the restore-notice shots were regenerated with the current wording at the gate. The autosave-blocked status-bar item is covered by view model tests (`AutosaveStatusTests`) but is not in any Snap shot, so it has still not been seen by eye.
- Temporary changes: none recorded in M1.

### Decisions (ADR links, owner decisions)
- Owner q1 (2026-12-09): repository `bbuehne/Folio`, private, MIT (ADR 0002).
- Owner q2 (2026-12-09): bridge, WebView2 hosting and Monaco moved from M2 into M1 (ADR 0003).
- Owner q3 (2026-12-09): make the repository public before M7; Velopack feed is its GitHub Releases (ADR 0033).
- Owner q4 (2026-12-09): "Start M1 and continue through the gate" (answered in CC-Docket; the queue itself is not stored in the repository).
- Owner q5 (2026-12-09): at most 8 live editors (ADR 0130).
- Owner q6 (2026-12-10): after main's CI was fixed, comment `@dependabot rebase` on Dependabot PR #2 (@types/node 24 to 26) only, not #3; done. Dependabot config: `.github/dependabot.yml` (weekly, grouped, GitHub Actions, NuGet and npm; TypeScript >= 6.1 ignored until typescript-eslint supports it).
- Owner q7 (2026-12-10): `.tex` opens as text with highlighting, no rendered view, no association toggle (ADR 0200, `folio-72m.31`).
- Owner q8 (2026-12-10): built-in MCP server, scheduled for M7 (SPEC 5.9, `folio-8mi`).
- Owner, 2026-12-10: LaTeX out of the initial release (ADR 0200).
- ADR ranges added in M1, all index entries in `docs/decisions/README.md`: 0040 to 0042, 0045 to 0052, 0055, 0058 to 0064 (Core and view model contracts); 0070 to 0072 (shell); 0080 to 0082 and 0100 to 0103 (session and hot exit); 0090 to 0092 and 0130 to 0136 (WebView2 hosting and editors); 0110 to 0114 (automation and no-activate); 0120 to 0124 (Monaco); 0140 to 0142 (tab drag); 0150 (`--wait`); 0160 to 0165 (settings, autosave, palette); 0180 to 0184 (shell follow-ups); 0200 (LaTeX). Amended in M1: 0018, 0019, 0041, 0092, 0124, 0130, 0131, 0135, 0136.
- ARCHITECTURE.md was reconciled with the code at this gate: sections 4 to 10 no longer carry `[intent]` for anything M1 built, and sections for later milestones say "Not built (Mn)".
