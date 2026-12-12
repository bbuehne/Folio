# Folio

![Folio](assets/brand/readme-banner.png)

Folio is a Windows app for reading and editing Markdown and HTML files. It also opens plain text, CSV and TSV files, and common code and data files.

Its main job is to be a live, safe window onto files that AI agents rewrite. When an agent changes a file you have open, Folio notices, tells you, and shows you what changed. It never overwrites your unsaved edits, and it never changes a file unless you save.

Folio is built with .NET 10, WPF and WebView2. It works offline.

![Folio in split view: Markdown source on the left, the rendered page on the right](docs/screenshots/m2/preview-split-light.png)

**Status.** This README describes version 1.0. Everything listed under "What Folio does" is built and has automated tests. Things that are not in 1.0, or that no one has checked on real hardware, are listed under "Known limitations".

## What Folio does

**Three views.** Each tab shows a file as Raw (a text editor), Rendered, or Split (both side by side, with scrolling kept in step). Markdown and HTML files open in the rendered view by default; you can change that in Settings.

**Live changes from disk.** Folio watches every open file and open folder.
- If you have no unsaved edits, Folio can reload the file for you, keep your place, and highlight the lines that changed. A "What changed" button opens a diff.
- If you have unsaved edits, Folio never reloads on its own. It offers to show a diff (you can accept changes one by one), to reload and discard your edits, or to keep your version.
- If the file is deleted or renamed away, Folio offers to keep it open as unsaved or to close it.

![The "Changed on disk" banner](docs/screenshots/m3/external-changed-banner-light.png)

![The diff view, disk against your buffer](docs/screenshots/m3/external-diff-view-light.png)

**Markdown rendering.** CommonMark and GitHub-flavored Markdown (tables, task lists you can click, footnotes), GitHub alerts, front matter in a collapsible panel, math (KaTeX), Mermaid diagrams, Vega and Vega-Lite charts, GeoJSON and TopoJSON maps, syntax-highlighted code (Shiki), emoji shortcodes, and sanitized inline HTML. A diagram or formula that fails shows an error box in place. It does not break the page. Remote images are blocked until you allow them.

**HTML.** HTML files render in a separate, isolated WebView2 that has no connection to Folio. Scripts run by default, and you can turn them off per document or globally.

**Editing.** Monaco (the editor from VS Code): find and replace with regular expressions, multiple cursors, word wrap, minimap, line numbers. Markdown helpers include Ctrl+B, Ctrl+I and Ctrl+K, pasting an image from the clipboard, and a table formatter.

**Workspace.** Open a folder to get a file tree that updates when files appear or disappear. Quick Open (Ctrl+P) finds files by name. Find in Files (Ctrl+Shift+F) searches text or regular expressions across the folder. An outline panel lists headings.

![The workspace tree](docs/screenshots/m5/workspace-tree-expanded-light.png)

![Find in Files](docs/screenshots/m5/find-in-files-light.png)

**Export and print.** Export to PDF, export to a self-contained HTML file, print, and copy the rendered selection as rich text.

**Windows integration.** One running Folio per user: opening a file again adds a tab. A `folio` command for your terminal. Optional file associations, an "Open with Folio" right-click entry for files, and a preview in File Explorer's preview pane for `.md` files.

**For AI agents.** `folio mcp` is a small MCP server that lets Claude Code (or another MCP client) show files in Folio and read back what failed to render. See [docs/MCP.md](docs/MCP.md).

**Accessibility.** A setting for the size of the interface, a separate zoom for documents, the option to follow the Windows text size, and Windows high contrast themes. See the [user guide](docs/USER_GUIDE.md#accessibility) for what has and has not been checked.

**Light and dark.** Folio follows the Windows theme, or you can pick one.

## Install

Requirements:
- Windows 11 (the version this release was built and tested on). Windows 10 has not been tested.
- 64-bit Windows.
- The WebView2 runtime. Windows 11 has it. On other systems the installer adds it for you if it is missing.
- You do not need to install .NET. It comes with Folio.

Steps:
1. Download `Folio-Setup.exe` from the [Releases page](https://github.com/bbuehne/Folio/releases).
2. Run it. The installer is **not code-signed**, so Windows SmartScreen shows "Windows protected your PC". Choose **More info**, then **Run anyway**. Some managed PCs block unsigned installers.
3. A small window describes what the installer will do and asks you to choose Install or Cancel. It needs no administrator rights. It installs Folio for your account only, in `%LOCALAPPDATA%\FolioApp`, and adds a Start menu shortcut named Folio.
4. The first time Folio starts it opens a **Welcome** window. It shows where Folio is installed and where updates come from. It offers three choices, all off until you tick them: add `folio` to your PATH, make Folio the default app for Markdown files, and make it the default for HTML files. It also shows the box for the update check (see Privacy). Nothing changes until you press Done. You can reopen it later from File > Welcome to Folio. The same choices are in Settings.

**Uninstall.** Open Windows Settings, then Apps, then Installed apps, find Folio, and choose Uninstall. This removes the program, its cache, its file associations, its right-click entry and its PATH entry. It leaves your settings and logs (`%APPDATA%\Folio` and the rest of `%LOCALAPPDATA%\Folio`). Delete those two folders by hand to remove everything. Your documents are never touched.

Details for people who publish releases: [docs/RELEASING.md](docs/RELEASING.md).

## Command line

Folio puts a `folio` command on your PATH if you ask for it (Welcome window, or Settings > Windows integration > Add folio to my PATH). Open a new terminal afterwards.

```
folio notes.md                  open a file (a tab in the running Folio, or start Folio)
folio README.md docs\guide.md   open several files
folio C:\work\project           open a folder as the workspace
folio --line 120 src\big.md     open a file with the caret on line 120
folio --new-window a.md         open in a new window
folio --wait notes.md           wait until the tab is closed, then exit
folio --help                    show all options
```

`--wait` makes Folio usable as an editor for other tools. For Git:

```
git config --global core.editor "folio --wait"
```

Folio keeps running after `--wait` returns. Press Ctrl+C in the terminal to stop waiting; the file stays open in Folio. Exit codes: 0 success, 2 bad command line, 3 Folio could not be reached or started, 4 the running Folio refused the request, 5 Folio exited before the file was closed, 6 you stopped waiting.

`--data-dir PATH` keeps all of Folio's settings and state under one folder.

## Use Folio with Claude Code

```
claude mcp add folio -- folio mcp
```

The agent can open a file in Folio, ask which parts of a rendered page failed (diagrams, math, charts, blocked images), list open tabs, jump to a line and close a tab. It cannot edit or save files, and it never takes the keyboard focus. Full details: [docs/MCP.md](docs/MCP.md).

## Privacy

- Folio has no analytics and no accounts, and sends no usage data. The specification and decision records contain no telemetry. This is the project's own statement, not an outside audit.
- **Update check.** By default Folio asks GitHub once when it starts whether a newer release exists (a request to the GitHub Releases of `bbuehne/Folio`, without a token). GitHub can see your IP address and that a request was made. Folio shows a message only if there is an update, and it downloads nothing until you choose to. You can turn the check off in Settings > Updates and about, or in the Welcome window. File > Check for Updates runs the same check on request. Copies that are not installed (for example a portable or development build) do not check.
- **Remote content.** Markdown pages do not load remote images until you allow it for one document, or turn it on in Settings > Privacy and security. HTML pages have their own switch for remote content. When remote content is allowed, Folio fetches it itself and only from public addresses. It refuses local and private network addresses.
- **HTML documents** run in an isolated view with no connection to Folio itself. Links to the web open in your browser.
- **The MCP server** talks to the agent on standard input and output only. It opens no network port.
- Everything else works offline. The web layer is bundled. Nothing loads from a CDN.

## Your files are safe

- Folio changes a file only when you save. Opening, viewing and reloading never write to it.
- Saving keeps the file's encoding (UTF-8 with or without a BOM, UTF-16), its line endings (CRLF or LF, including mixed endings line by line), and whether it ends with a newline. Folio shows the encoding and line ending in the status bar. You can change them with commands, and only on purpose.
- **Hot exit.** Unsaved edits are kept when Folio closes and come back the next time, as unsaved tabs. You can turn this off.
- **Crash recovery.** If Folio crashes, it tries to write your unsaved buffers to its own recovery store first. At the next start a notice says so and offers the crash report. Restored text comes back as unsaved edits. Nothing is saved to your files. A crash report holds an exception, version numbers and recent log lines, and no document text.
- Autosave is available and is off by default.

## Keyboard shortcuts

| Keys | Action |
|---|---|
| Ctrl+Shift+P | Command Palette: every command with its shortcut |
| Ctrl+P | Go to File (Quick Open) |
| Ctrl+Shift+F | Find in Files |
| Ctrl+O, Ctrl+N, Ctrl+S | Open, new, save |
| Ctrl+Shift+S, Ctrl+Alt+S | Save As, Save All |
| Ctrl+W, Ctrl+Shift+W | Close tab, close window |
| Ctrl+Shift+N | New window |
| Ctrl+Tab, Ctrl+Shift+Tab | Next, previous tab |
| Ctrl+1, Ctrl+2, Ctrl+3 | Raw, Rendered, Split |
| Ctrl+Shift+V | Cycle the view |
| Ctrl+Plus, Ctrl+Minus, Ctrl+0 | Zoom in, out, reset |
| Ctrl+Alt+P | Print |
| Ctrl+Comma | Settings |

Other commands, such as Export to PDF and the encoding commands, are in the menus and the Command Palette. You cannot yet change the shortcuts.

## Known limitations

- **LaTeX is not in 1.0.** Math inside Markdown works (KaTeX). Compiling `.tex` documents is planned for a later release.
- **Not tested on Windows 10**, on mixed-DPI multi-monitor setups, on network shares or WSL paths, or with a real screen reader. Windows high contrast has been checked in automated tests of the page only, not by running Folio under a Windows contrast theme.
- **Unsigned installer.** SmartScreen warns, as described above.
- **Uninstall.** Install and update were tested by the owner on a real profile. Uninstall on a real profile had not been tested when this was written. "Open with Folio" for folders is not built.
- **No WYSIWYG editing** in the rendered view. You edit in Raw or Split. The rendered view only changes a Markdown task-list checkbox when you click it.
- **Maps** are static shapes. There is no pan or zoom and no map background.
- A changed chart data file does not redraw its chart until the page re-renders.
- **Large files.** Files over 5 MiB open without live preview. Rendered Markdown above about 1 MiB updates more slowly in split view, and a first render of several megabytes takes a few seconds. Files up to 50 MB open in the raw editor without freezing, as measured on one fast machine. Slower machines were not measured. Numbers: [docs/PERFORMANCE.md](docs/PERFORMANCE.md).
- **Printing** to a physical printer has not been driven by any test. Scripted HTML pages print without the output of their scripts.
- Another program's "write temp file, then rename" save can occasionally fail on Windows while Folio reads the file. Folio keeps reads short to reduce this. See [docs/PROGRESS.md](docs/PROGRESS.md), M3.
- The Explorer preview pane does not change theme while it is on screen when Windows changes between light and dark. The next file you select uses the new mode.
- Some tests that depend on timing are flaky on a busy machine. They are tracked in `docs/PROGRESS.md`.

The full list of what was deferred, and why, is in [docs/PROGRESS.md](docs/PROGRESS.md).

## Documentation

- [User guide](docs/USER_GUIDE.md)
- [Folio for AI agents (MCP)](docs/MCP.md)
- [Product specification](SPEC.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Performance](docs/PERFORMANCE.md)
- [Releasing](docs/RELEASING.md)
- [Decision records](docs/decisions/)
- [Progress and known issues](docs/PROGRESS.md)

## Building from source

You need the .NET SDK version in `global.json`, Node.js and pnpm. Folio runs on Windows only.

```
dotnet build Folio.slnx -c Debug
dotnet test --solution Folio.slnx -c Debug --no-build
pnpm --dir src/Folio.Web install --frozen-lockfile
pnpm --dir src/Folio.Web run ci
pnpm --dir src/Folio.Web run test:e2e
node --test "tools/**/*.test.mjs"
```

`TreatWarningsAsErrors` is on. UI tests need an interactive desktop session. Tests and automation use a temporary data folder (`--data-dir` or `FOLIO_DATA_DIR`), never your real settings. Contributors, including AI agents, should read [CLAUDE.md](CLAUDE.md) first.

To build an installer package, see [docs/RELEASING.md](docs/RELEASING.md).

## License

Folio is released under the [MIT License](LICENSE). Folio bundles third-party software under permissive licenses; see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
