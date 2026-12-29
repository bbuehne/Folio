# 0902. The inbox connection on the Mac: a mode of the app's own program

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28
- **Task:** folio-kgc.43 (the panel follows with ADR 0903; both reach main together)

## Context

- A Claude session starts `folio bridge` and talks to it over standard input and output. The bridge passes the messages to the running Folio (ADR 0840).
- The Mac app runs the shared instance server (ADR 0041, macOS amendment), but offers no `inbox` on it. And there is no program on the Mac that a
  session could start: `Folio.Cli` is for Windows.
- ADR 0041 left open whether a Mac Catalyst app and another program get the same cache folder from macOS. The socket is in it.

Measured on Apple silicon, release builds in a scratch copy: from the start of the program to Folio's `welcome`, median of 10 after the first.

| Program | Time | Memory while connected | Added to the app |
|---|---|---|---|
| The app's own program, ending before UIKit starts | 117 ms | 31 MB | nothing |
| A console program with its own .NET (one file) | 106 ms (first start 1041 ms) | 36 MB | 87 MB |
| A console program compiled to machine code | 22 ms (first start 200 ms) | 4 MB | 4 MB |

- All three named the same socket. Folio was started once from a terminal and once by macOS (`open`); the folder was the same.
- The app's own program in this mode showed no Dock icon and no window.
- `Console.OpenStandardInput` throws in a Mac Catalyst app. Reading and writing handles 0 and 1 directly works.
- What the app writes to standard error gets a time stamp from macOS. Nobody reads it by program.

## Decision

1. **`Folio.app/Contents/MacOS/Folio.App.Maui bridge [--data-dir PATH] [--no-start]`.** `Main` looks for `bridge` as the first argument before anything else, runs the
   shared `SessionBridgeRelay` and ends. UIKit is never started and this process never becomes the primary. `bridge` counts only as the first
   argument, written exactly so; a file of that name that Finder opens does not come as an argument. The options are read by the shared `CommandLineParser`.
   `--data-dir` needs a full path here, because macOS starts the app in another working folder than the bridge. Standard output carries protocol lines only; the log goes to Folio's log files.
2. **The endpoint is the one Windows has.** `InboxHostBridge` uses nothing of WPF, so it moves to `Folio.Core/SessionBridge` and both shells use it. The Mac app passes its
   endpoint to `SingleInstance.StartAsync` and attaches the shared `InboxViewModel` once the settings are read.
3. **The switch works as on Windows.** `connections.claudeSessions` stays off by default. While it is off, a session is not let in: its hello waits up to two minutes while Folio
   asks the person, and is refused with `connectorOff` ("Denied:" or "Not answered:") (ADR 0844, amendment of 2026-12-18). Turning the switch off ends every session.
   The question is a bar in the window, so it comes with the panel.
4. **Nothing reaches main without the panel.** Until ADR 0903 is done, the Mac's Settings do not show the switch, and this branch is not merged.
5. **Only the current user, checked by both sides.** The socket's folder has mode 0700. The app and the bridge each ask the kernel for the other's user (`getpeereid`) before anything
   is sent. This is the code of ADR 0041, unchanged. No network port is opened.
6. **Text from a session is not trusted.** The shared rules hold (ADR 0840 decision 6, ADR 0844): it is shown as plain text with the session it came from; Folio opens no link and
   no path by itself; it is never an approval. Only what the person types or chooses goes back, and only to the session that asked.
7. **Folio never comes to the front by itself.** The bridge starts Folio only without `--no-start` and only when none runs, with `/usr/bin/open -g -n`. macOS then starts it behind the
   window in use. In the trial the front app stayed the same; Folio's window opened behind it. A message, a question or the end of a session does not bring a window forward either.
   - **When only the Finder is in front** because no other program is, `-g` is not enough: macOS makes the new Folio the active program all the same (seen on 27.0.1 and 27.2.1; `-j`, which starts
     it hidden, does not help either). The event comes from macOS, not from Folio's code. macOS leaves out programs without a place in the Dock, so a Folio started with `--background-primary` is one
     (`NSApplicationActivationPolicyAccessory`) until its launch is over, and an ordinary program from then on. That took less than a tenth of a second. A start without `--background-primary` does not go through this code.
     - Somebody opens Folio while it starts for a session: macOS then counts it as active before the launch is over, and Folio does not step back. It comes to the front and stays there.
     - **Known limit:** brought to the front by another program in just the tenth of a second in between, Folio is in front, but the menu bar stays the Finder's. It is Folio's after a
       change to another program and back. Opened with `open` in that moment, Folio has its menu bar at once (both tried once on macOS 27.2.1 on 2026-12-29, with that moment stretched to
       4 seconds). A real double click in the Finder or a click in the Dock in that moment was not tried.
     - A session's hello is taken in on another thread and waits until the shell has attached the Inbox. Notifications and the number on the Dock icon come after that too.
   - `open` and not a child process: macOS would otherwise count Folio as part of the terminal, and ask for access to folders in the terminal's name.
   - `-n`, because a Folio with another data folder may be running, and `open` would only wake that one. If two sessions start one at
     the same moment, the lock decides (ADR 0041), and the second copy ends without a word to the first (`--background-primary`, as on Windows): a request without files
     would bring the first one to the front.
   - Folio starts with its own environment. `open` would hand on the one it was started with, so the bridge gives it an empty one, and macOS adds its own variables: `HOME`, `USER`,
     `LOGNAME`, `SHELL`, `TMPDIR`, `PATH` with only the system's folders, `SSH_AUTH_SOCK` and a few marks of its own (seen on macOS 27.2.1).
     A data folder other than the default is passed as `--data-dir`, which the Mac app learns to read.
   - The bridge does not learn the new process's id from `open`. It waits for the server up to the shared limit of 30 seconds.
8. **How a session finds it.** `folio-link` looks for `/Applications/Folio.app` and then `~/Applications/Folio.app`; its option `folioPath` names any other place. There is no `folio`
   command on the PATH yet: that belongs to the installer. The bridge runs in the user's home folder, never in the project's.

## Consequences

- Each connected session keeps a process of about 31 MB. The program compiled to machine code would need 4 MB, but `Folio.Core` does not build that way under this repository's rules
  today (its JSON code and one Windows call), and the bundle would have a second program to sign. If many sessions at once become usual, only decision 1 changes: the protocol, the socket and the mod stay.
- About a tenth of a second passes before a session is connected. Nobody waits for it: the mod does not hold up the session.
- A Folio that was killed leaves its socket behind, as ADR 0041 says; the next start with that data folder removes it. After an ordinary end it is gone (seen in the trial).
- **Not in this task:** automation, screenshots, `folio mcp`, requests to open a file (ADR 0881), notifications of macOS, a number on the Dock icon.

## Tested

- **Automated:** `MacCommandLineTests` (the arguments, and that the bridge and the app it starts work out the same instance), `InboxHostBridgeTests`, the places in `folio-link`'s tests, and
  a rule that `Main` deals with `bridge` before anything of the app. The protocol, the switch and the checks of the user are covered by the shared tests of ADR 0041, 0840 and 0844.
- **`tools/mac/check-bridge.swift`** against the built app, by hand and as a step of the CI job "Mac app": `welcome`; `waiting` while the switch is off; a second session; Folio ending while a session is connected;
  no Folio with `--no-start`; a closed standard input ends the bridge; the exit codes; only protocol lines on standard output; no Dock icon; Folio does not come to the front (on the CI machine with only the Finder there, see decision 7).
- **`Only_a_start_in_the_background_stays_behind_the_window_in_use`** keeps the rule of decision 7 to the start for a session.
- **With only the Finder there** (a trial on macOS 27.2.1 that hides the other programs): without the rule Folio became active in every run; with it the Finder stayed in front, and Folio had
  its Dock icon and its window. Chosen afterwards, it came to the front with its menu bar. Opened during the start, with and without a file, it came to the front and stayed there; the tenth of
  a second of the known limit was stretched to two seconds for the trial.
- **With a Finder window in front and a file being renamed in it** (2026-12-29): Folio, started for a session, stayed behind, and the rest of the name typed meanwhile went into the same box.
- **Not tried:** the same while a file on the desktop itself is being renamed; a question that arrives in the tenth of a second in between (read in the code only).
- **By hand:** a start by the bridge with a session of 11 unsaved texts to restore, once by one session and once by two at the same moment: one Folio ran, and all 11 were there afterwards, each once.
- **Not tried:** refusing another macOS user (needs a second account); a real Claude session with `folio-link` (it comes with the panel, which has the question to answer); an app that is
  signed and downloaded.
- **`folio-link`'s tests inside Claude Code** pass on a Mac, with a new one for the Mac's places. One gave a Windows folder on every system and now gives a folder of the system it runs on.

## Platforms

- **Logic:** Core and ViewModels, shared. `InboxHostBridge` moves; nothing changes in what Windows does.
- **Platform services:** the start of Folio in the background (`open`) and the standard streams are the Mac shell's.
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** no local connection; it gets its items through the server (ADR 0842).
- **Linux (later):** `CurrentUserPipe` has no Linux half yet. A console build can have the mode of decision 1.

## Alternatives considered

- **A console program in the bundle:** see the table. Faster and smaller when compiled to machine code, for a cost in `Folio.Core` and in signing that 95 ms do not justify.
- **A console program with its own .NET:** as slow as the app's own program, and 87 MB more.
- **Refuse at once while the switch is off:** the first version of ADR 0844. The owner chose the question instead.
