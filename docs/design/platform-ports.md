# Porting Folio to other platforms: what to know before planning features

- **Status:** Reference (owner decisions 2026-12-18 recorded in [ADR 0842](../decisions/0842-platform-targets.md)). Not a plan
  to port now: features planned from here on take the ports into account through the ADR template's Platforms section.
- **Related:** [ADR 0841](../decisions/0841-extensions-are-out-of-process-connectors.md) (connectors, transport-neutral protocol),
  [claude-session-bridge.md](claude-session-bridge.md), [cc-docket-needs.md](cc-docket-needs.md)

## 1. Why this matters now

With the two-way link to Claude sessions, Folio stops being only a document viewer: it becomes a place where a person **watches
what agents change and answers what agents ask**. That second job travels well to other devices (answering a question from a phone
is natural); the first one depends on being on the machine where the agents write files. So a port is not one app on five
platforms: it is two roles, split differently per device.

## 2. Where Folio stands today (measured 2026-12-18)

| Part | Size | Portability |
| --- | --- | --- |
| Web layer (`src/Folio.Web`: Monaco, renderers, preview, diff) | 25.5k lines | Portable. WebView2 is touched only by the bridge transport (`bridge/transport.ts`, `envelope.ts`) and two entry points (`explorerPreview`, `pdfview`). |
| `Folio.ViewModels` | 26.7k lines | Portable (`net10.0`, no Windows types; `ICommand` is cross-platform). |
| `Folio.Core` | 39.9k lines | Mostly portable. 14 files use Windows APIs (named pipes with integrity labels, registry, file sharing semantics, Recycle Bin, paths, shell integration). **138 path comparisons are case-insensitive**, which is right on Windows and usually macOS, wrong on Linux. |
| `Folio.App.Wpf` (shell, dialogs, WebView2 hosting) | 23k lines | Rewrite per shell technology. |
| `Folio.PreviewHandler` (Explorer preview pane) | 2.2k lines | Windows only; Quick Look extension is the macOS counterpart. |
| Tests | xUnit (portable), Vitest/Playwright (portable), FlaUI UI tests (Windows only) | UI tests need a per-shell equivalent. |

## 3. The platforms and what each can be

| | Windows | macOS | Linux | iPad / iPhone | Android |
| --- | --- | --- | --- | --- | --- |
| **Role** | Full: watch, edit, history, answer | Full | Full | **Companion**: answer, read, light edit | **Companion** |
| Agents run here? | Yes | Yes | Yes | No (Claude Code does not run on iOS) | No (practically) |
| Watch arbitrary folders | Yes (ReadDirectoryChanges) | Yes (FSEvents: coalesced, different semantics) | Yes (inotify: per-user watch limits, not recursive) | No: sandbox; only files the user picks or app storage | Limited: Storage Access Framework, no general watching |
| Local connectors (spawn `folio bridge`) | Yes (named pipe) | Yes (Unix socket) | Yes (Unix socket) | **No**: no child processes, no local agents | No |
| Web view for renderers | WebView2 | WKWebView | WebKitGTK | WKWebView | Android WebView (Chromium) |
| Monaco editor | Good | Good | Good | Poor (touch, IME, small screen) | Poor |
| LaTeX (Tectonic) | Yes | Yes | Yes | No (cannot run executables): compile elsewhere or show the last PDF | No |
| Explorer/Finder integration | Context menu, preview handler, associations | Finder services, Quick Look, Launch Services | `.desktop` files, MIME types (desktop-dependent) | Share sheet, Files app provider | Intents, share |
| Distribution | Velopack (today), unsigned | Notarization needed (Apple Developer Program, paid) | Velopack, AppImage, Flatpak | **App Store only** (paid account, review) | Play Store (paid account) or sideload |
| Background | Always running | Always running | Always running | Suspended when not in front; push notifications need a server | Restricted; push via a server |

## 4. The architecture this implies

1. **Two roles, one core.** Desktop Folio does both roles. Mobile Folio does the companion role: an Inbox (sessions, questions,
   tasks, answers), reading documents (rendered Markdown, diffs, history), maybe light edits. It shares ViewModels, the protocol and
   the web renderers; it does not need watching, Tectonic, or local connectors.
2. **Mobile needs something to talk to.** A phone cannot reach a Claude session directly. Two shapes, not exclusive:
   - **Desktop Folio as hub:** the desktop Folio (already connected to local sessions) serves a paired phone over the network,
     with pairing, authentication and encryption. No third-party server; works only while the desktop is on and reachable.
   - **A server** (the CC-Docket server idea, or a Folio relay): sessions and Folios connect to it; works when the desktop sleeps;
     someone has to run and secure it.
   Either way the protocol is the same JSON messages (ADR 0841 decision 7); only transport and trust differ.
3. **Push notifications** to phones require a server (Apple and Google push services); a hub-only design can only notify while the
   app is open.
4. **Documents on mobile** come from the hub/server (the files the session touched, the project's documents), not from the phone's
   own storage. History and diffs come from the desktop's local history.

## 5. Shell technology options (to verify in a spike before choosing)

| Option | Covers | Fit for Folio | Unknowns |
| --- | --- | --- | --- |
| **Avalonia** | Windows, macOS, Linux; iOS/Android less mature | XAML close to WPF; binds the same ViewModels; best for the desktop shell port | Embedded web view maturity (Monaco, isolation of user HTML, printing) |
| **.NET MAUI** | Windows, macOS, iOS, Android; **no Linux** | Good for the mobile companion; same ViewModels | Desktop quality on macOS; no Linux |
| **Uno Platform** | Windows, macOS, Linux, iOS, Android, Web | One shell everywhere, WinUI-like XAML | Web view on each target; maturity for a document app |
| **Native per platform** (SwiftUI, Kotlin) | Anything | Best feel on mobile | No shared ViewModels (C#); duplicated work |
| **Web shell** (the companion as a web app / PWA served by the hub) | Any device with a browser | Cheapest companion; reuses the web layer fully | No App Store presence, weaker notifications on iOS |

Leaning (not decided): **Avalonia for desktop**, and for mobile either **MAUI** or a **PWA served by the desktop hub** as the
cheapest first companion. Decide after a spike.

## 6. Rules for features planned from now on

Each new ADR gets a short **Platforms** section answering these:

1. **Where does the logic live?** In Core or ViewModels, never in the WPF shell (already a rule, SPEC 3); the shell only draws and
   wires platform services.
2. **Which platform services does it need?** File watching, IPC, shell integration, notifications, secrets, printing, process
   spawning: each behind an interface in Core/ViewModels with a Windows implementation, so a port adds an implementation.
3. **Does it work in the companion role?** If it needs watching, Tectonic or local processes, say what the companion shows
   instead (for example "last compiled PDF from the hub").
4. **Is its protocol or data format transport- and OS-neutral?** JSON, versioned; paths stored with a normalized form and a stated
   case rule; no Windows-only types (no registry, no pipe names) in stored data or messages.
5. **Paths:** no assumption of `\`, drive letters, or case-insensitivity in logic that a port keeps (identity of a file must use
   one helper that knows the platform's rule: `Folio.Core.Paths.PathIdentity`). The existing case-insensitive comparisons were
   audited on 2026-12-19 (folio-ltg.4, ADR 0842 addendum "Path identity audit").
6. **Web layer:** no WebView2-specific API outside the bridge transport adapter; renderers must work in WKWebView and Android
   WebView (no Chromium-only APIs without a fallback); touch and narrow widths considered for anything the companion would show.
7. **UI that a companion would also show** (Inbox, document reading, diffs, history list) is designed so it can be drawn from the
   same ViewModels on a small screen.
8. **Accessibility** stays in the ViewModels (names, states, descriptions), so each shell exposes it to its platform's screen reader.

## 7. Owner decisions (2026-12-18, ADR 0842)

1. **Platforms and order:** macOS desktop, and iOS for phone and tablet (iPhone, iPad). Linux later.
2. **Companion form:** a store app (App Store), so notifications work properly.
3. **Reaching sessions from a phone:** both, desktop Folio as hub and a server.
4. **Accounts:** the owner has an Apple Developer account (macOS notarization, iOS App Store).

The questions as they were put:


- Which platforms, in which order (my suggestion: macOS desktop, then a companion, then Linux; or Linux first if no Apple account).
- The companion's form: App Store apps, or a web app served by the desktop hub first.
- Hub, server, or both for reaching sessions from a phone (ties to the CC-Docket server discussion).
- Apple Developer Program (needed for macOS notarization and any iOS app) and a Google Play account: paid accounts; Folio is
  unsigned on Windows today by decision, but macOS and iOS give no practical unsigned path for most users.

## 8. Not verified yet

- Avalonia's, MAUI's and Uno's web views with Folio's editor page, user-HTML isolation and printing.
- FSEvents and inotify behaviour against Folio's change monitor rules (debounce, delete grace, atomic replace).
- Whether Claude Code exposes anything a phone could use directly (today the assumption is no; sessions run on desktops or in
  the cloud).
