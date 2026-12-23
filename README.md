# Folio

[![CI](https://github.com/bbuehne/Folio/actions/workflows/ci.yml/badge.svg)](https://github.com/bbuehne/Folio/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![Windows 11](https://img.shields.io/badge/Windows-11-0078D4)
![Status: beta](https://img.shields.io/badge/status-beta-orange)

![Folio](assets/brand/readme-banner.png)

**A Windows app for reading and editing Markdown and HTML, built to watch files that AI agents rewrite.**

When an agent changes a file you have open, Folio notices, reloads it, keeps your place, and shows you what changed. It never overwrites your unsaved edits. It never changes a file unless you save.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/guide/agent-reload-highlight-dark.png">
  <img alt="Folio in split view. An agent has rewritten three lines of the open Markdown file. Folio reloaded it and tinted the changed lines in the editor and in the rendered page." src="docs/screenshots/guide/agent-reload-highlight-light.png">
</picture>

*An agent rewrote three lines while the file was open. Folio reloaded it, kept the scroll position and tinted what changed.*

**This is a beta.** It is built and tested, but it is new and few people have used it. Please read [Known limits](#known-limits) before you rely on it. Bug reports are welcome.

## What it is for

You ask an agent (Claude Code, for example) to write or revise a document. You want to watch it happen, in a nicely rendered page, without your editor fighting the agent for the file.

Most editors handle that badly. They ask "file changed, reload?" and lose your cursor, or they overwrite the agent's work when you save. Folio is made for this one job:

- **A live view.** Every open file and folder is watched. Changes show up as the agent writes them.
- **Safe by design.** Your unsaved edits are never discarded and the file on disk is never touched until you press save. If both you and an agent change a file, Folio shows a diff and lets you choose.
- **Exact saves.** Saving keeps the file's encoding, byte order mark, line endings (even mixed ones) and trailing newline. A save does not produce noise in your Git diff.

## What it does

**Three views.** Each tab shows a file as Raw (a text editor), Rendered, or Split (both, with scrolling kept in step).

**Live changes from disk.**
- No unsaved edits: Folio reloads for you, keeps your place and highlights the changed lines. A **What changed** button opens a diff.
- Unsaved edits: Folio never reloads on its own. It offers a diff (take changes one at a time or all at once), a reload that discards your edits, or keeping yours.
- File deleted or renamed: Folio offers to keep it open as unsaved text, or to close it.

![The "Changed on disk" banner](docs/screenshots/guide/diverged-banner-light.png)

**Markdown.** CommonMark and GitHub-flavored Markdown (tables, clickable task lists, footnotes), GitHub alerts, front matter, math (KaTeX), Mermaid diagrams, Vega and Vega-Lite charts, GeoJSON and TopoJSON maps, syntax-highlighted code, emoji shortcodes and sanitized inline HTML. A diagram or formula that fails shows an error box in place. It does not break the page.

![A Mermaid diagram in the rendered view](docs/screenshots/guide/markdown-mermaid-light.png)

**HTML.** HTML files render in a separate, isolated WebView2 that has no connection to Folio. Scripts run by default. You can turn them off per document or for everything.

**LaTeX.** A `.tex` file shows as its compiled PDF, which follows the file, with its errors listed below. You can jump between the source and the PDF.

**CSV and TSV** open as a sortable table. **Logs** (`.log`, `.jsonl`) open as rows that follow the end of the file, with filters for text, level and JSON fields. **Jupyter notebooks** (`.ipynb`) open as cells with their outputs; nothing in them is run. **Images** (PNG, JPEG, GIF, WebP, SVG) open with their size and zoom, and update when the file is written again. **Text, code and data files** open in the editor.

**Editing.** The Monaco editor (the one in VS Code): find and replace with regular expressions, multiple cursors, word wrap, minimap. For Markdown: Ctrl+B, Ctrl+I, Ctrl+K, paste an image from the clipboard, and a table formatter.

**Folders.** Open a folder for a file tree that updates as files change. Quick Open (Ctrl+P) finds files by name. Find in Files (Ctrl+Shift+F) searches text or regular expressions. An outline panel lists headings.

![Find in Files](docs/screenshots/guide/find-in-files-light.png)

**Export and print.** Export to PDF, export to one self-contained HTML file, print, and copy a rendered selection as rich text.

**Windows integration.** One running Folio per user: opening a file again adds a tab. A `folio` command for your terminal (also works as `git config core.editor "folio --wait"`). Optional file associations (Markdown, HTML, LaTeX, and text and config files such as `.txt`, `.log`, `.json`, `.yaml`, `.toml`, `.ini`, `.xml`), an "Open with Folio" entry, and a preview in File Explorer's preview pane for `.md` files.

**For agents.** `folio mcp` is a small MCP server. See [Use Folio with Claude Code](#use-folio-with-claude-code).

**Your settings your way.** Light, dark or follow Windows. Interface size and a separate document zoom. Windows high contrast themes. A searchable Settings window.

Everything works offline. The web parts are bundled. Nothing loads from a CDN.

## Download

Get the installer from the **[Releases page](https://github.com/bbuehne/Folio/releases)**. Download `Folio-Setup.exe` from the latest release.

### Windows will warn you. Here is why.

The installer is **not code-signed**. A code-signing certificate costs money and needs identity checks, and this project does not have one yet. So Windows SmartScreen shows a blue box that says **"Windows protected your PC"** and calls Folio an "unrecognized app".

To go ahead:
1. Choose **More info**.
2. Choose **Run anyway**.

That is expected for an unsigned program. It does not mean the file is damaged. You do not have to take this on trust:
- The source is in this repository, and the release is built by the [release workflow](.github/workflows/release.yml) in public.
- Some managed or locked-down PCs block unsigned installers completely (Smart App Control, AppLocker and similar). If yours does, Folio will not install there until it is signed.
- Folio stays unsigned for now. Installing through winget does not avoid the warning either: winget marks its downloads the same way a browser does. See the [Code signing policy](docs/CODE_SIGNING_POLICY.md).

What the installer does:
- It describes what it will do and asks you to choose Install or Cancel.
- It needs **no administrator rights**. It installs for your account only, in `%LOCALAPPDATA%\FolioApp`, and adds a Start menu shortcut.
- On first start, a notice under the menu says what Setup installed and that it changed no file associations and no PATH, and Folio opens a short Getting Started page. The notice's **Windows integration** button opens the Settings page where you can add `folio` to your PATH and make Folio the default app for Markdown and HTML (all off until you turn them on).

**Uninstall:** Windows Settings, Apps, Installed apps, Folio, Uninstall. Your documents are never touched. Folio leaves its settings and logs in `%APPDATA%\Folio` and `%LOCALAPPDATA%\Folio`. Delete those by hand to remove everything.

More detail for people who publish releases: [docs/RELEASING.md](docs/RELEASING.md).

## Requirements

- **Windows 11, 64-bit.** This is the only version Folio has been built and tested on. Windows 10 has not been tested and may or may not work.
- The WebView2 runtime. Windows 11 includes it. The installer adds it if it is missing.
- You do not need to install .NET. It comes with Folio.

## Known limits

Folio is a beta. These are the things you should know.

- **Windows 11 only.** Windows 10 is untested. So are mixed-DPI multi-monitor setups, network shares and WSL paths.
- **No screen reader check yet.** Folio has accessibility controls and automated checks, but nobody has run it with Narrator or NVDA, tested a real Windows high contrast theme, or tabbed through every screen by keyboard alone. Tracked as `folio-t6l`. If you hit a barrier, please [open an issue](https://github.com/bbuehne/Folio/issues/new/choose).
- **Unsigned installer.** SmartScreen warns, as described above.
- **LaTeX needs a download.** Folio compiles `.tex` files with Tectonic, which it downloads once after asking you (21 MB). The first compile also downloads the packages a document uses. Documents that need shell escape (for example `minted`) do not compile.
- **No WYSIWYG editing** in the rendered view. You edit in Raw or Split. The one exception is clicking a Markdown task-list checkbox.
- **Maps** are static shapes over an outline of the land. There is no pan or zoom, and there are no borders or place names.
- **Large files.** Files over 5 MiB open without live preview. Rendered Markdown above about 1 MiB updates more slowly in split view. Files up to 50 MB open in the editor without freezing, measured on one fast machine. Numbers: [docs/PERFORMANCE.md](docs/PERFORMANCE.md).
- **Printing** to a physical printer has not been driven by any test. A scripted HTML page prints as the rendered view shows it; with scripts off, or from the Raw view, it prints without what its scripts draw.
- **Uninstall** on a real profile had little testing. Install and update were tested by the owner.
- A "write a temp file, then rename it" save by another program can occasionally fail on Windows while Folio reads the file. Folio keeps its reads short to reduce this.
- Some timing-based tests are flaky on a busy machine. They are tracked in [docs/PROGRESS.md](docs/PROGRESS.md).

The full list of what was deferred, and why, is in [docs/PROGRESS.md](docs/PROGRESS.md).

## Command line

```
folio notes.md                  open a file (a tab in the running Folio, or start Folio)
folio README.md docs\guide.md   open several files
folio C:\work\project           open a folder as the workspace
folio --line 120 src\big.md     open a file with the caret on line 120
folio --new-window a.md         open in a new window
folio --wait notes.md           wait until the tab is closed, then exit
folio --help                    show all options
```

Turn on "Add folio to my PATH" in Settings > Windows integration, then open a new terminal. `--wait` makes Folio usable as an editor for other tools:

```
git config --global core.editor "folio --wait"
```

## Use Folio with Claude Code

```
claude mcp add folio -- folio mcp
```

Then Claude Code (or another MCP client) can open a file in Folio, ask which parts of a rendered page failed (diagrams, math, charts, blocked images), list your open tabs, jump to a line, close a tab and, if you allow it for that session, take a screenshot of a tab's page. It cannot edit or save files, and it never takes your keyboard focus. The agent edits the file on disk and Folio shows the change live.

Details and the full tool list: [docs/MCP.md](docs/MCP.md).

## Privacy

- No analytics, no accounts, no usage data. This is the project's own statement, not an outside audit.
- **Update check.** By default Folio asks GitHub once at start-up whether a newer release exists. GitHub can see your IP address and that a request was made. Nothing is downloaded until you choose. Turn it off in Settings > Updates and about. Copies that are not installed (a portable or development build) do not check.
- **Remote content.** Markdown pages do not load remote images until you allow it. HTML pages have their own switch. When allowed, Folio fetches the content itself, from public addresses only.
- **Issue lists from Eponine.** Off by default. If you connect your own Eponine server, Folio downloads issue numbers, titles and states from it with a key that can only read these lists. It tells the server which project it wants, never your documents, their names, or which issues you look at. The copies stay on your computer until you switch this off.
- **The MCP server** talks to the agent over standard input and output. It opens no network port. A screenshot of a tab goes to the agent (and from there usually to its model service) only after you allow screenshots for that session in Folio.
- Crash reports and logs stay on your computer. Links you click open in your web browser.
- **Local history.** Folio keeps copies of the files you have open (when they open, when another program changes them and when you save) in `%LOCALAPPDATA%\Folio\History`, on this computer only. By default it keeps 30 days, at most 200 versions per file and 1 GiB in all. Turn it off, change the limits or clear it in Settings > Files > Local history. Uninstalling Folio does not remove it; Clear history does, or delete the folder.
- **Review comments.** Comments you write, each with a copy of the passage it is about, are kept in `%LOCALAPPDATA%\Folio\Comments`, on this computer only, until you delete them. An agent that uses `folio mcp` can read them and add replies; what it reads usually goes to its model service. Settings > Files > Comments deletes all of them. Uninstalling Folio does not.
- Folio shows documents with the Microsoft Edge WebView2 Runtime, which is part of Windows. Microsoft's privacy statement covers it.

## Your files are safe

- Folio changes a file only when you save. Opening, viewing and reloading never write to it.
- **Hot exit.** Unsaved edits are kept when Folio closes and come back next time. You can turn this off.
- **Crash recovery.** If Folio crashes, it first tries to write your unsaved text to its own recovery store, and tells you at the next start. A crash report holds an exception, version numbers and recent log lines. It holds no document text.
- Autosave exists and is off by default.

## Keyboard shortcuts

| Keys | Action |
|---|---|
| Ctrl+Shift+P | Command Palette: every command with its shortcut |
| Ctrl+P | Go to File (Quick Open) |
| Ctrl+Shift+F | Find in Files |
| Ctrl+O, Ctrl+N, Ctrl+S | Open, new, save |
| Ctrl+1, Ctrl+2, Ctrl+3 | Raw, Rendered, Split |
| Ctrl+Plus, Ctrl+Minus, Ctrl+0 | Zoom in, out, reset |
| Ctrl+Comma | Settings |

The [user guide](docs/USER_GUIDE.md) has the rest. You can change shortcuts in Settings > Keyboard.

## Documentation

- [User guide](docs/USER_GUIDE.md)
- [Folio for AI agents (MCP)](docs/MCP.md)
- [Product specification](SPEC.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Performance](docs/PERFORMANCE.md)
- [Releasing](docs/RELEASING.md)
- [Code signing policy](docs/CODE_SIGNING_POLICY.md)
- [Decision records](docs/decisions/)
- [Progress and known issues](docs/PROGRESS.md)
- [Changelog](CHANGELOG.md)

## Questions, bugs and ideas

- A question or an idea to talk about: use **Discussions**.
- A bug or a missing feature: [open an issue](https://github.com/bbuehne/Folio/issues/new/choose). The templates ask for your Folio version and Windows build.
- A security problem: please do **not** open a public issue. See [SECURITY.md](SECURITY.md).

Pull requests are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md) first: tests are required and CI must pass.

## Build from source

You need Windows 11, the .NET SDK version in `global.json`, Node.js and pnpm.

```
dotnet build Folio.slnx -c Debug
dotnet test --solution Folio.slnx -c Debug --no-build
pnpm --dir src/Folio.Web install --frozen-lockfile
pnpm --dir src/Folio.Web run ci
pnpm --dir src/Folio.Web run test:e2e
node --test "tools/**/*.test.mjs" "connectors/**/*.test.mjs"
```

Warnings are errors. UI tests need an interactive desktop session. Tests and automation use a temporary data folder (`--data-dir` or `FOLIO_DATA_DIR`), never your real settings. To build an installer package, see [docs/RELEASING.md](docs/RELEASING.md).

## How this was built

Folio was built by AI coding agents (Claude Code), working under a written specification and a fixed set of rules. A person set the direction, made the product decisions and reviewed the results. The agents wrote the code, the tests and the docs.

How it worked:
- **One specification.** [SPEC.md](SPEC.md) says what Folio is and the rules the work followed. It wins over everything else.
- **An orchestrator and sub-agents.** One main agent picked the next task, wrote a brief, handed it to sub-agents, read their diffs, reran the build and tests itself, and only then closed the task. It did not take a sub-agent's word that something worked.
- **Beads for tracking.** Every task, dependency and follow-up lives in [Beads](https://github.com/gastownhall/beads) (the `.beads/` folder), not in loose to-do lists.
- **Tests and gates.** Each milestone (M0 to M8) ended with a gate: zero-warning build, all test suites passing, screenshots taken and looked at, progress written down. A milestone did not close until the gate passed. Tests may not be weakened or skipped to pass a gate.
- **Layers that are checked.** The code is split into layers (core logic, view models, a thin WPF shell, the web layer). An architecture test fails the build if a layer reaches where it should not.
- **Decisions are written down.** Choices made without the owner are recorded as numbered decision records, marked "Accepted (revisit)" so a person can overrule them.
- **Honesty rules.** No "done" without a passing run. Anything mocked, unverified or deferred is listed, not hidden.

Where to look:
- [CLAUDE.md](CLAUDE.md) and [AGENTS.md](AGENTS.md): the standing rules every agent reads first.
- [docs/EXECUTION_PLAN.md](docs/EXECUTION_PLAN.md): how the task queue is worked.
- [docs/PROGRESS.md](docs/PROGRESS.md): what was built, deferred and found broken, per milestone.
- [docs/decisions/](docs/decisions/): the decision records.
- `.beads/` and `graphify-out/`: the issue history and the code knowledge graph, left in the repo on purpose.

This is a description, not a guarantee of quality. Read the code, run the tests, and tell us what you find.

## License

Folio is released under the [MIT License](LICENSE). It bundles third-party software under permissive licenses. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
