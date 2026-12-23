# 0844. Inbox panel, notifications, answer history and the connector switch

- **Status:** Accepted (revisit)
- **Date:** 2026-12-18
- **Tasks:** folio-ltg.9 (Inbox panel, the inbox wired into the app), folio-ltg.3 (Settings > Connections); epic folio-ltg
- **Builds on:** [ADR 0840](0840-claude-session-bridge-protocol.md) (protocol, `inbox` capability, decision 7),
  [ADR 0841](0841-extensions-are-out-of-process-connectors.md) (connectors, decision 3), [ADR 0842](0842-platform-targets.md)
  (Platforms section), ADR 0833 and 0835 (panel pattern), the no-activate rules (ADR 0114, 0714)
- **Owner answers used:** concept section 7, q3 (a panel), q4 (badge, toast for high priority only, no sound, never takes
  focus), q5 (status and last report: approved), q7 (answer history 30 days)

## Context

ADR 0840 built the protocol, the `folio bridge` relay and a UI-free Inbox model, and kept the primary from offering the inbox
(decision 7) until a panel exists. ADR 0841 requires every connector to be switchable in Settings > Connections. This ADR adds
the panel, notifications, the answer history, and the switch, and turns the capability on in the running app.

## Decision

1. **Panel.** View > Inbox (command `view.inbox`, **Ctrl+Shift+I**, in the palette) opens a panel at the right edge of the window,
   after the Activity panel, and it is the last F6 region (`FocusRegion.Inbox`). Every window's panel shows the one app-level
   `InboxViewModel` (`AppViewModel.Inbox`); open/closed is per window. Ctrl+Shift+I is free in the registry (the test asserts one
   user), the editor page binds Ctrl+I only, Monaco binds Ctrl+Shift+I on Linux only, and WebView2's DevTools key is off outside
   developer builds. Escape closes the panel (a draft stays in the model); Ctrl+Enter in an answer box sends that item.
2. **Content.** Sessions in connection order with name, folder and client; items by priority then arrival with kind, priority,
   title, body, the session's recommendation and reason, option toggles (single choice clears the others; multi-select as the
   item says), an answer box, Send and the delivery state; ended sessions stay, marked, with Dismiss. **Session text is plain
   text** in read-only text boxes: the sanitized Markdown renderer lives in the web layer, which a native WPF panel cannot use,
   so bodies are not rendered as Markdown. The texts themselves stay plain text; since 2026-12-22 the web addresses and the text to
   paste in them are also listed below the texts as links and Copy buttons (see the amendment folio-zsd at the end). Rendering
   bodies through the sanitizer would need a WebView in the panel; not done (revisit if bodies need formatting).
3. **Status and last report (q5): a labelled gap.** Protocol v1 carries neither, so each session shows "Status and last report:
   not sent by sessions yet (session bridge protocol 1)". No value is invented. Follow-up: folio-ltg.11.
   **Superseded 2026-12-18 (folio-ltg.11):** protocol 2 has `session.status`; the panel shows the state and the last report (ADR
   0840, amendment for `session.status`).
4. **Notifications (q4).** `Folio.ViewModels.Notifications.InboxNotifications` counts the items that wait (live sessions,
   unanswered or failed). The count shows as a badge in the panel header, in the View menu's header ("Inbox (3)"), as a status-bar
   button (visible only while something waits; a click opens the panel), and as a **taskbar overlay** (`TaskbarItemInfo.Overlay`,
   a drawn 16 px badge, 9+ above nine) on each window, with the count as its description. None of these activates, restores,
   flashes or focuses a window, and nothing plays a sound. **Toast** (built since: folio-ltg.10, "As built" at the end): the rule (high priority, item still waiting, session live,
   once per item, also when an item is raised to high) and its seam `IInboxToastPresenter` are built and tested; **no Windows
   implementation is registered yet**, so no toast is shown. An unpackaged WPF toast needs a new dependency (Windows App SDK or
   the CommunityToolkit notifications package), a per-user AppUserModelID/shortcut registration and a click behaviour that
   cannot steal focus; that is folio-ltg.10. The toast logic lives outside the Inbox namespace so the Inbox model still cannot
   show or activate anything (its structural trust tests are kept).
5. **Answer history (q7).** Every answer handed to a session's bridge is kept, with its item title, session name and folder, the
   typed text and chosen options, in `<LocalRoot>\State\inbox-history.json` (`AppPaths.InboxHistoryFile`, `InboxHistoryStore`).
   Kept 30 days and at most 1,000 answers (oldest first out), trimmed whenever the file is read or written; rewritten atomically;
   read with `SharedFile` (ADR 0832). A file this build cannot read is moved to `inbox-history.json.unreadable` and the history
   starts empty (Folio's own record, never a user file). A send that failed is not kept. The panel's "Answered" section lists
   them newest first; Clear asks inline (Clear, then Clear or Cancel) and deletes the file. Format, OS-neutral:
   `{"format":"folio.inboxHistory","version":1,"entries":[{"answeredAt":"<ISO 8601 UTC>","session","sessionName","cwd","item",
   "kind":"question|task|note","title","text"?,"choices":[...]}]}`.
6. **Connector switch (ADR 0841 decision 3).** New setting `connections.claudeSessions`, **default off** (Accepted (revisit)):
   Folio accepts nothing from sessions until the person turns it on, which matches SPEC's privacy stance and ADR 0840's reason for
   decision 7 (no questions nobody asked for); the cost is one switch before the first use, and the refusal tells the session
   where it is. Settings has a new **Connections** page (after Windows integration) listing the known connectors (only "Claude
   sessions" today, `ConnectorCatalog`), each with its switch, what it may do ("Show items in the Inbox and receive your
   answers") and its state ("Off: Folio refuses Claude sessions", "On, no session connected", "On, N sessions connected").
7. **Gating at the pipe, not by restarting.** The primary always registers the `inbox` endpoint (`InstanceServerOptions.Inbox`)
   with an `InboxGate`; the brief asked to set it only when the switch is on, but options are fixed when the pipe server starts,
   so the switch would need a restart and a hello would get a vague `inboxUnavailable`. Instead, while the gate is off every
   hello is refused with the new error **`connectorOff`** ("Claude sessions are switched off in Folio. Turn them on in Folio's
   Settings, Connections ..."), which `folio bridge` writes to the session and exits 4 (ADR 0840 decision 4); turning the switch
   off sends `connectorOff` to every live session and closes it (`InboxSessionEnd.SwitchedOff`, shown as "Claude sessions were
   switched off in Settings, Connections"). The gate starts **undecided**: the pipe starts before settings are read and a quiet
   start by `folio bridge` says hello at once, so a hello waits (with its connection's cancellation) for the setting instead of
   being accepted or refused on a guess. Every pipe check (current user, owner, elevation; ADR 0041) is unchanged; the gate is an
   extra refusal after them.
8. **"Blocked by policy" is not shown yet.** Folio cannot see an organisation policy refusing a mod's requests (concept section
   11); the mod must report it. Follow-up: folio-ltg.12.
   **Update (2026-12-23), folio-ltg.12 closed without this state:** folio-link as built (folio-ltg.7) makes no web request. The
   one thing a policy can refuse it is starting `folio bridge`, and without that program it has no way to tell Folio anything.
   Leaving Folio a note by another way would work around the policy. So the mod says it in the Claude session, where the person
   is, and its README explains the message; Folio's page goes on showing how many sessions are connected.

## Consequences

- With the default off, `folio bridge` against a running Folio now gets `connectorOff` (exit 4) instead of `inboxUnavailable`.
- The Inbox model's constructor takes the history store and a clock (`IUiDispatcher, InboxHistoryStore?, TimeProvider?`); the
  structural test that pinned the constructor was updated to say so, and its other checks (no shell seam, no events but property
  changes, the only text in is the typed answer) still hold. Three history commands were added to the allowed command list; none
  sends anything to a session.
- Tests: Core (`InboxGateTests` at the real pipe: off refuses, undecided holds, switching off ends live sessions; `InboxHistoryStoreTests`),
  ViewModels (`InboxPanelTests`: history, retention, clear, badge, toast rule, switch and state, command, F6 order, settings page),
  and a FlaUI test (`InboxPanelUiTests`, a fake session over the real pipe with `InboxClient`), which was written but not run on
  the development machine (machine-load rule); CI runs it.
- The panel and the Connections page have no Folio.Snap screenshots yet (gate work for the orchestrator).

## Platforms

- **Logic:** Core: `InboxGate`, the endpoint's gating, `InboxHistoryStore` and its file format. ViewModels: the Inbox model and its
  history, `InboxNotifications` (badge, toast rule), `ConnectionsViewModel` (gate follows the setting, state text), the settings
  row. The shell draws the panel, the menu and status-bar entries and the taskbar overlay.
- **Platform services:** IPC (named pipe today; the gate is transport-neutral); badge on the app icon (Windows taskbar overlay
  today, drawn in the shell); notifications behind `IInboxToastPresenter` (`Show`, `Withdraw`, `Activated`): on Windows the
  shell's `WindowsToastPresenter` over WinRT `Windows.UI.Notifications` (folio-ltg.10, "As built" below). The toast rule (high
  priority, once, not while Folio is foreground, taken back when the item stops waiting) and the click's target
  (`AppViewModel.ShowInboxItem`) are in ViewModels and shared by every platform.
- **macOS:** same model and history file; the badge is the Dock tile badge (`NSDockTile.badgeLabel`); toasts are
  **UserNotifications** (`UNUserNotificationCenter`, a `UNNotificationRequest` per item with the item as its identifier, no
  `sound`, `removeDeliveredNotifications(withIdentifiers:)` for `Withdraw`); the app asks for authorization the first time a
  high-priority item arrives, and a click arrives through the delegate's `didReceive` as the person's action (the app comes
  forward, the Inbox opens at the item). No registration step like the AUMID: the bundle id is the identity. The gate guards the
  Unix socket the same way.
- **iOS companion:** shows the same Inbox model (sessions, items, answering) from the desktop hub or the server (ADR 0842 decision
  3) and reads and writes the same history format; the app badge, and **push notifications through the server** (APNs) for
  high-priority items, since an iOS app cannot keep a connection to the desktop open in the background; the server sends the push,
  silent (no `sound` in the payload), with the session and item ids so a tap opens the Inbox at that item. It has no local
  connectors, so no Connections switch for local sessions; the hub's switch decides. For an item Claude went ahead
  on (`status: assumed`, ADR 0840 amendment folio-ltg.14) it shows "Claude went ahead assuming: ..." beside the answer and the same
  confirm step before sending ("Send as a correction" / "Not yet", announced to VoiceOver); only the person's confirmation marks the
  answer as a correction.
- **Data and protocol:** the history file is UTF-8 JSON with UTC ISO 8601 times, versioned (`format`, `version`), no Windows
  types; `cwd` stays the session's text, never resolved. `connectorOff` is a new error code of protocol 1 (errors are open-ended
  codes; a v1 client treats an unknown code as a refusal).
- **Web layer:** not used by this panel (native, plain text). A WKWebView rendering of bodies would come with the sanitizer if
  decision 2 is revisited.
- **Addresses and snippets (folio-zsd):** the extractor (`InboxTextParts`) is Core and has no platform dependency: the same rules on
  every platform. The shell supplies the two seams the buttons use: the system's handler for a web address (`IExternalLauncher`:
  `ShellExecute` on Windows, `NSWorkspace.open` on macOS, `UIApplication.open` on iOS, `xdg-open` on Linux) and the clipboard
  (`IClipboard`: `NSPasteboard`, `UIPasteboard`). A link row is a button with the whole address as its accessible name on every
  platform; on iOS the address opens with a tap and the Copy button copies, with no preview of the page (no iOS link-preview
  fetch). Nothing about them is stored.
- **Linux (later):** badge via the desktop's launcher API (Unity `LauncherEntry` or none); otherwise as macOS.

## Alternatives considered

- **Set `InstanceServerOptions.Inbox` only when the switch is on (as briefed):** needs a restart for the switch to work, and an off
  Folio says `inboxUnavailable` instead of saying why. Rejected for decision 7; revisit if a never-registered endpoint is wanted
  for attack surface (the gate refuses before the Inbox model sees anything).
- **Default on:** one step less for the owner, but Folio would accept questions from any session on the machine as soon as a mod is
  installed. Rejected for now (revisit).
- **Render bodies as Markdown through the web layer:** a WebView per panel, more memory and focus handling, for text sessions write
  mostly as plain sentences. Deferred.
- **Toast now through the CommunityToolkit notifications package:** new dependency, AUMID shortcut registration and activation
  handling in one go, more than this task's scope; filed as folio-ltg.10.

## References

- Concept docs/design/claude-session-bridge.md sections 6, 7 (owner answers), 10, 11; Beads folio-ltg.9, folio-ltg.3, folio-ltg.10,
  folio-ltg.11, folio-ltg.12.
- WPF `TaskbarItemInfo.Overlay`: https://learn.microsoft.com/dotnet/api/system.windows.shell.taskbariteminfo.overlay

## Amendment (owner answer q52, 2026-12-18): off by default, but an attempt asks

- **Status of this part:** Accepted (owner).
- The Claude sessions connector stays **off** by default. A session that connects while it is off is no longer refused at once:
  its hello **waits** while Folio asks the person, and the session is told it is waiting for permission.
- **The prompt never takes focus** (Folio's rule: nothing in the Inbox activates a window). It is a prompt inside Folio, in the
  active Folio window (a bar like the "Changed on disk" banner, plus the Inbox badge), with the taskbar button flashing
  without activation. It names the session and its folder as the session reported them (display text only), and offers:
  **Allow this session**, **Always allow Claude sessions** (turns the connector on), **Deny**.
- **No answer:** after a time limit (2 minutes) the hello is refused with `connectorOff` and the reason "not answered"; the prompt
  goes. **Deny** refuses that session for its lifetime, so it does not ask again until it reconnects. Several sessions asking at
  once are queued in one prompt, one at a time, never stacked dialogs.
- Allow this session admits only that session id for its connection; the setting stays off.
- Platforms (ADR 0842): the iOS companion shows the same request in its Inbox and as a push notification through the server.
- Task: folio-ltg.13.

### As built (folio-ltg.13), with what had to be decided (Accepted (revisit))

1. **Protocol 2, message `waiting {reason, message}`** (Folio -> session, only before `welcome`, at most once per hello; `reason`
   is a code of ASCII letters and digits, today only `permission`; `message` is a single line). A new type cannot be added to
   protocol 1 without breaking it: each direction accepts only its own closed set of types (ADR 0840 decision 1), so a strict
   version 1 reader would refuse it. So `SessionBridgeProtocol.Version` is now **2** and this build speaks **1 and 2**
   (`MinVersion` 1); a `hello` without `protocol` now means **1** (ADR 0840 said "the current version", which was 1). Folio
   welcomes a session with the version it said (`welcome {protocol: 1|2}`) and sends `waiting` only to a version 2 hello; a version
   1 session simply waits for its welcome or refusal. Versions outside 1..2 get `unsupportedProtocol` as before.
2. **`folio bridge` keeps standard output protocol-only.** On the pipe it always says protocol 2 (it understands `waiting`
   whatever the session speaks); to the session it writes `waiting` only when the session's own hello said 2, and the welcome at
   the session's version (never more than it said). For a version 1 session the wait goes to the log (standard error) only. An
   older Folio that refuses protocol 2 gets the session's own hello again (`PipeInboxConnector`). While Folio asks, the bridge
   keeps reading standard input: if the session ends meanwhile, the attempt is cancelled and the bridge exits 0; a line that
   arrives meanwhile is relayed after the welcome. `InboxClient` allows the welcome `PermissionAnswerTimeout` + 1 minute once it
   heard `waiting` (otherwise 30 s as before).
3. **Timing.** Each request's two minutes run from its own arrival (`SessionBridgeProtocol.PermissionAnswerTimeout`, a
   `TimeProvider` timer in `InboxGate`), not from when it is shown: a session never waits longer than two minutes whatever is
   queued before it. The refusal is `connectorOff` with a message starting "Not answered:" (the error type has no reason field;
   protocol 1 errors are `code` + `message`). Deny is `connectorOff` starting "Denied:". At most 32 hellos wait
   (`InboxGate.MaxWaiting`); more are refused at once with `connectorOff` without asking.
4. **Deny lasts for that connection.** The refusal ends the connection (the bridge exits 4), so it is not asked about again on
   it; a new connection (the mod starting a new bridge) asks again. A mod must not retry on exit 4 (ADR 0840 decision 4). Folio
   keeps no list of denied session ids (revisit if mods retry).
5. **A connection that goes away while it waits leaves the queue**: the endpoint starts the connection's first read while the
   hello waits; when the pipe closes the request is withdrawn and the prompt moves on. A session that sends anything before its
   welcome gets `helloFirst` and is closed.
6. **Where the prompt is.** `SessionPermissionPromptViewModel` (ViewModels, `Connections` namespace, outside the Inbox model so
   its structural trust tests are unchanged) holds the queue from `InboxGate.Waiting`; the bar `SessionPermissionBar` is shown
   in the **most recently active window** only (`AppViewModel.MostRecentWindow`), under the menu like the "Make Folio the
   default" bar. It is a live region (assertive) named with the session name and folder, its buttons are in the Tab order and in
   the F6 window-banner region of that window, and its access keys are Alt+A, Alt+L, Alt+Y (Alt+W is the Window menu, Alt+D the default-app bar's "Don't ask again"). It never takes focus or activates.
   "Request 1 of 3" shows the queue. The Inbox badge (status bar, View menu, taskbar overlay) counts waiting requests with the
   items ("1 Claude session asks to connect").
7. **Taskbar flash.** Shell seam `ITaskbarAttention` (ViewModels) with the Windows implementation `TaskbarAttention`:
   `FlashWindowEx` with `FLASHW_TRAY | FLASHW_TIMERNOFG` on the most recently active window (it flashes until the person brings that
   window forward; FlashWindowEx does not activate), once per new request; `FLASHW_STOP` when no request waits. A source test keeps
   `FlashWindowEx` in that class only.
8. **Always allow** writes `connections.claudeSessions = true` through the settings store (the same switch as Settings,
   Connections), which opens the gate and admits every waiting session. If the settings cannot be written, the bar says so and the
   request stays.
9. Texts changed with it: the Connections state "Off: Folio asks you before a Claude session connects", the setting's description
   and the Inbox panel's off note.
- Tests: Core `InboxGateTests` (14: at the real pipe with a fake clock, pending, waiting told to v2 only, allow once, always,
  deny, not answered at 2 min, a queue of two, a closed connection leaving the queue; the gate alone: queue of three answered and
  timed out one by one, full queue, cancellation), codec (`waiting` round trip, direction, 5 bad shapes, versions), protocol
  (welcome at 2), relay (5: forwards `waiting` to a v2 session only, welcome version, input ending while waiting, early line
  relayed); ViewModels `SessionPermissionPromptTests` (6: queue and text, the three answers, timeout, flash and stop, badge,
  the app wiring without activation and the F6 region in the asking window only); App.Wpf `SessionPermissionBarTests` (4,
  window-free); FlaUI `InboxPanelUiTests` second test rewritten (off: a fake session asks, the bar appears without the foreground,
  Allow this session, the item shows), written for CI and not run on the development machine.

## Owner decision q53 (2026-12-18): how toasts are registered

The Windows toast for high-priority items (decision deferred above, task folio-ltg.10) uses an AUMID carried by the installer's
Start-menu shortcut (Velopack), plus a small notifications library (MIT-licensed, pinned, in THIRD_PARTY_NOTICES). Folio does not
write `HKCU\Software\Classes\AppUserModelId`. Portable (non-installed) copies show no toast; the badge, overlay and taskbar flash
remain the always-available signals.

### As built (folio-ltg.10, 2026-12-18), with what had to be decided (Accepted (revisit))

1. **The app id is Velopack's, and Velopack already registers it.** Checked against the Velopack 1.2.161 sources (the version
   pinned in `Directory.Packages.props` and `dotnet-tools.json`; tag `1.2.161` of github.com/velopack/velopack) and the
   docs (docs.velopack.io, `VelopackApp.SetAppUserModelId`, `vpk pack --aumid`): `vpk pack` writes `shortcutAumid` into the
   package manifest, `velopack.<packId>` unless the hidden `--aumid` option is given
   (`src/vpk/Velopack.Packaging.Windows/Commands/WindowsPackCommandRunner.cs`); the installer puts it on every shortcut it makes
   as `System.AppUserModel.ID` and re-checks it on every update (`src/bins/src/windows/shortcuts.rs`, `Lnk::set_aumid`,
   `PKEY_AppUserModel_ID`); and `VelopackApp.Run()` calls `SetCurrentProcessExplicitAppUserModelID` with the same id
   (`src/lib-csharp/VelopackApp.cs`; manifest `shortcutAumid`, else `velopack.{AppId}`). `Pack-Folio.ps1` passes no `--aumid`
   and makes the Start menu shortcut only (`--shortcuts StartMenuRoot`), so an installed Folio's id is **`velopack.FolioApp`**
   on the shortcut and on the process. Folio changes nothing in packaging, sets no id itself, and writes nothing to the
   registry (no `HKCU\Software\Classes\AppUserModelId`, no COM server); it reads the id back from Velopack's locator
   (`VelopackStartup.ToastIdentity`, `VelopackLocator.Current.AppUserModelId`), so the toast's id is always the shortcut's. A
   source test fails if shell code writes an `AppUserModelId` key or sets the process id itself.
2. **Which copies show toasts** (`ToastAvailability`): only a Velopack install that is not the portable zip (Velopack's
   `IsPortable`, the `.portable` marker: no shortcut there) and runs with its normal data folder. Development and test builds
   (Velopack never runs, ADR 0700), the portable zip and any `--data-dir`/`FOLIO_DATA_DIR` run show none and log why; the badge,
   the overlay and the taskbar flash remain. Windows' own setting for the app id (`IToastNotifier.Setting`) is read before every
   toast, so turning Folio's notifications off or on in Windows Settings takes effect at once.
3. **No notifications library, and no target framework change.** The owner's decision named a small library. Checked: the
   CommunityToolkit notifications package (`Microsoft.Toolkit.Uwp.Notifications` 7.1.x, MIT, archived) sends toasts only from its
   `net5.0-windows10.0.17763.0` build, and its `ToastNotificationManagerCompat` registers an unpackaged app by writing
   `HKCU\Software\Classes\AppUserModelId\<aumid>` (and a COM server under `CLSID`), exactly what q53 forbids; the Windows App SDK's
   `AppNotificationManager` also registers unpackaged apps in the registry and needs its runtime. Any WinRT projection needs a
   Windows-versioned target framework (`net10.0-windows10.0.x`) on `Folio.App.Wpf` and on every project that references it
   (`Folio.App.Wpf.Tests`, `Folio.UiTests`), which moves `Folio.exe` from `bin\<config>\net10.0-windows\` to another folder that
   the UI tests, Folio.Snap manifests, CI and docs name, and ships the Windows SDK projection (`Microsoft.Windows.SDK.NET.dll`, a large assembly; its size was not measured here) with
   every install.
   So the shell calls the WinRT toast API directly (`WinRtToastPlatform`): `RoGetActivationFactory`/`RoActivateInstance` and the
   interfaces' vtables, as `WindowsTextScale` already does (ADR 0734), with interface ids and method order taken from the Windows
   SDK 10.0.26100.0 headers (`windows.ui.notifications.h`, `windows.data.xml.dom.h`), and the click handler as a source-generated
   COM object (`[GeneratedComClass]`, also `IAgileObject`, as in the preview handler). **No dependency was added**, so
   `THIRD_PARTY_NOTICES.md` is unchanged. Revisit if a toast feature needs more of the API than this (buttons, progress).
4. **The toast.** Title: the item's title; second line: "<session name> asks you, high priority (Folio Inbox)". Session text is
   plain text (XML-escaped, controls and characters XML cannot carry removed, cut at 200/80 characters). `<audio silent="true"/>`,
   no `scenario` (Do not disturb applies, the toast times out normally), no buttons. Tag: 32 hex digits of SHA-256 of session and
   item id; group `folio-inbox`. Launch argument `folio-inbox:<session>/<item>` (percent-encoded); anything else is ignored.
5. **Click.** The shortcut has no `ToastActivatorCLSID` and Folio registers no COM activator, so a click reaches Folio through the
   toast's `Activated` event **while Folio runs**. Folio therefore takes all its toasts back when it closes
   (`ToastNotificationHistory.Clear` for its id) and takes an item's toast back when the item stops waiting (answered or being
   answered, or its session ended; a priority change that moves the item does not). A click is posted to the UI thread
   (`InboxToastActivation`) and goes the way a bare launch of Folio on the instance pipe goes (`PrimaryShell.ComeForwardAsync`, now
   shared by both: the quiet start ends, the most recently active window comes forward, or a new one opens), then
   `AppViewModel.ShowInboxItem` opens the Inbox panel there and puts the keyboard in that item's answer box (the panel's first one
   if the item is gone). Nothing else in this path activates a window; the toast itself never does.
6. **Not while Folio is in front** (decided here): a high-priority item that arrives while one of Folio's windows is active shows
   no toast and counts as notified, so no late toast appears when the person switches away (the badge, overlay and status bar show
   it). Revisit if high-priority items get missed that way.
- Tests: ViewModels `InboxPanelTests` (3 new: taken back on answer and on session end but not on a move; none while foreground
  and none later; a click opens the panel at the item in the most recent window, the first answer box when the item is gone; the
  existing toast-rule test now checks the ids). App.Wpf `InboxToastTests` (27, window-free, never a real toast or app id): the
  document (silent, no scenario, no actions, escaping of hostile text, cutting, launch round trip, 9 refused launches, tags), which
  copies show toasts (6), the presenter against a fake platform (setting read each time, failures logged not thrown, withdraw,
  exit takes all back, clicks), the click's route through the UI thread, the WinRT calls up to the point a toast would show (a real
  `ToastNotification` built from the document, tagged, given the COM click handler, which is called through its vtable, then
  dropped; no notifier is made) and invalid XML refused at `LoadXml`, and the source rule of decision 1.
- **Only an installed copy can verify** (not run here: no install, no real toast on the development machine): the toast appears
  under the name "Folio" with Folio's icon; it is silent; the `IToastNotifier.Show`, `get_Setting` and history calls (their vtable
  slots are from the SDK header, not exercised by a test); a click brings Folio forward (whether Windows grants the foreground to
  an in-process `Activated` handler is not documented for unpackaged apps; if it does not, the taskbar button flashes instead and
  the panel still opens at the item); a toast is taken back after answering and all are gone after Folio exits; the portable zip
  shows none; turning Folio off in Settings, System, Notifications stops them without a restart.

7. **Off by default behind a switch (owner answer q54, Accepted (owner)).** New setting `connections.inboxToasts`, default **false**,
   on Settings > Connections under the Claude sessions switch: "Inbox notifications", "Show a Windows notification for urgent Inbox
   items (installed copies only)." (`InstalledOnly`, so the switch is disabled in development builds). It stays off until the owner
   has verified toasts on an installed copy. While it is off **no WinRT toast call runs**: `InboxNotifications.ToastsEnabled` (kept in
   step with the setting by `AppViewModel`, no restart) never calls the presenter, and the shell's `LazyToastPresenter` makes the
   `WindowsToastPresenter` and its `WinRtToastPlatform` only at the first toast, so no notifier, setting read or history call happens.
   Turning it off takes back the toasts shown while it was on (`Withdraw` per toast; nothing is called when none were shown), and
   exit takes toasts back only if the platform was made. Items that arrived while it was off get no toast when it is turned on.
   Tests: ViewModels +3 (switch off never calls the presenter and turning it on needs no restart, off takes back shown toasts;
   off with none shown calls nothing; the setting's round trip through settings.json and its catalog row); App.Wpf +2 (switch off:
   no presenter or platform is made, not even the setting read or the exit clear; the lazy presenter makes one at the first toast
   and forwards clicks); the FlaUI settings test lists the new control ids (not run here).
## Amendment (folio-ltg.14, 2026-12-18): answers to items Claude went ahead on

Accepted (revisit). An item whose status is `assumed` (ADR 0840 amendment folio-ltg.14) shows "Claude went ahead assuming: ..."
as plain read-only text above its answer box. Send (button or Ctrl+Enter) on such an item sends nothing and shows a confirm step in
the item, a named Region announced as it appears (assertive live region): "Send as a correction" sends the answer marked
`asCorrection: true`; "Not yet" closes the step and keeps the draft and choices. Nothing else sets the flag (decision 6's trust rule,
extended; structure tests). The badge and toasts count an assumed item like any other waiting item. Platforms: see the iOS line above.

## Amendment (folio-zsd, 2026-12-22, owner answer q74): web addresses and text to copy

Accepted (owner). Decision 2 said that nothing in an item is a link or opened. The Inbox is where a person reads what a session asks,
and the questions and tasks often name a page to look at or a command to run, so the panel now offers both. The texts themselves do
not change: they stay plain, selectable, read-only text.

1. **What is listed.** Below an item's texts (title, details, recommendation, reason and option labels, in that order), one row per
   web address and per snippet, in the order written, each once, at most 20 (`InboxTextParts.MaxParts`; when there are more the item
   says so and the text above can be selected). The session's last report and the answer history are unchanged: plain text.
2. **An address** starts with `http://` or `https://` and runs over printable ASCII; it ends at a quote, backtick, angle bracket,
   backslash, caret, brace or bar, and sentence punctuation and a closing bracket that was not opened inside it are not part of it
   (`https://en.wikipedia.org/wiki/Foo_(bar)` keeps its bracket; `(see https://example.com/a).` does not). It is **not** a link when:
   the host has user information before `@` (`https://a.example@evil.example`); it was cut short (an ellipsis follows, `…` or
   `...`); a character that is not plain ASCII follows it without being white space or a closing quote or bracket (which means the
   address was cut where a letter of another script, an invisible or a direction-changing character stands); it is longer than 2,048
   characters; `ExternalLink.From` (ADR 0857) refuses it; or what is written differs from the address that would open in any way
   other than the case of the scheme and host, a default port and a trailing slash (a host such as `127.1`, a path with `..`, an
   escaped host). The row shows and opens `ExternalLink.Address`, so what is shown is what is opened. A Markdown link
   `[words](address)` gives the address of its target (and the words, if they are an address, as their own row): nothing hides where a
   link goes.
3. **A snippet** is the text between a pair of backticks or in a fenced block, exactly as written (nothing trimmed or changed; the
   language of a fence and the one line break before the closing fence are left out), shown in the editor's monospace font in a box of
   at most 120 pixels that scrolls, with a Copy button that copies all of it. A snippet that is only an address gives only the address
   row. Blank and unclosed ones are not snippets. One that holds a character that cannot be seen (zero-width, direction mark, soft
   hyphen, tag or control character other than a tab or line break) is not offered, so that what is shown is what is copied.
4. **Opening happens only from the person.** A click, Enter or Space on the address, through the existing `IExternalLauncher`, with
   no prompt (the whole address is already in front of the person, unlike the links of an HTML document, ADR 0857), no "always open"
   list, no look-ahead and no title lookup. A failed launch says so in the row. Copy uses the clipboard service, says "Copied" in a
   live region, and says why when it fails (never repeating the text). The seams are given to the model after construction
   (`InboxViewModel.AttachShell`); the constructor still takes the dispatcher and history only, and nothing but an address row's
   Open command and a row's Copy command reaches them.
5. **Trust rules, extended.** Open and Copy work on ended sessions and assumed items; they never change an answer draft, the
   choices or the confirm step, and send nothing to any session (tests). The structure tests of decision 6 now list these two
   commands and the two seams, and still forbid every other command, a public method that takes text, a writable string other than the
   draft and any event but property and collection changes.
6. **Rows follow updates.** An `item.update` rebuilds only the rows whose text changed (the others keep their controls and the keyboard
   in them); an update that does not change an item's place no longer removes and re-inserts the item in its session's list, which
   used to rebuild the item's controls and drop the keyboard.
7. **Accessibility.** An address is a button named `Open <whole address>`; its Copy button `Copy <whole address>`; a snippet's
   `Copy text: <start of the text>`; each has a visible focus ring, the accent colour for links, the theme brushes (light, dark and
   high contrast), and no row takes the focus when it appears.

Tests: Core `InboxTextPartsTests` (addresses, punctuation, brackets, user information, ellipsis, bidirectional and invisible
characters, homographs, Markdown links, snippets and fences, limits, 20,000-character hostile inputs and a scaling check),
ViewModels `InboxPartsTests` and the amended structure tests, App.Wpf `InboxPanelPartsTests` (a real panel: names, whole addresses
wrapped, bounded snippets, invoke and Copy through UI Automation, rows and keyboard focus kept over an update, brushes in every Fluent
theme), one FlaUI test (written for CI, not run here), Folio.Snap shots `inbox-links` and `inbox-links-long`.
