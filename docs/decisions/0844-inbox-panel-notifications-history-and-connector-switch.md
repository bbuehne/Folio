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
   so bodies are not rendered as Markdown, and nothing is a link or opened. Rendering bodies through the sanitizer would need a
   WebView in the panel; not done (revisit if bodies need formatting).
3. **Status and last report (q5): a labelled gap.** Protocol v1 carries neither, so each session shows "Status and last report:
   not sent by sessions yet (session bridge protocol 1)". No value is invented. Follow-up: folio-ltg.11.
4. **Notifications (q4).** `Folio.ViewModels.Notifications.InboxNotifications` counts the items that wait (live sessions,
   unanswered or failed). The count shows as a badge in the panel header, in the View menu's header ("Inbox (3)"), as a status-bar
   button (visible only while something waits; a click opens the panel), and as a **taskbar overlay** (`TaskbarItemInfo.Overlay`,
   a drawn 16 px badge, 9+ above nine) on each window, with the count as its description. None of these activates, restores,
   flashes or focuses a window, and nothing plays a sound. **Toast:** the rule (high priority, item still waiting, session live,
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
  today, drawn in the shell); notifications behind `IInboxToastPresenter` (no implementation yet, folio-ltg.10).
- **macOS:** same model and history file; the badge is the Dock tile badge (`NSDockTile.badgeLabel`), toasts are
  `UNUserNotificationCenter` notifications with no sound and no activation; the gate guards the Unix socket the same way.
- **iOS companion:** shows the same Inbox model (sessions, items, answering) from the desktop hub or the server (ADR 0842 decision
  3) and reads and writes the same history format; the app badge and push notifications for high priority (server needed).
  It has no local connectors, so no Connections switch for local sessions; the hub's switch decides.
- **Data and protocol:** the history file is UTF-8 JSON with UTC ISO 8601 times, versioned (`format`, `version`), no Windows
  types; `cwd` stays the session's text, never resolved. `connectorOff` is a new error code of protocol 1 (errors are open-ended
  codes; a v1 client treats an unknown code as a refusal).
- **Web layer:** not used by this panel (native, plain text). A WKWebView rendering of bodies would come with the sanitizer if
  decision 2 is revisited.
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
