# Build Spec: Folio, a Windows document viewer/editor

> Working name "Folio". Rename freely; update the solution, namespaces and this file together.

You (Claude Code) are building this application largely unattended. The owner will check in occasionally from a phone through Remote Control, not watch each step. Read this whole file before doing anything. It is both the product spec and your operating instructions.

---

## 1. Product goal

A fast, Windows-native application for reading and editing Markdown, HTML and LaTeX files (plus plain text and common code/data files), with a raw text view and a high-fidelity rendered view. Its most important job is being a live window onto files that AI agents (Claude Code) are writing: it must notice background changes immediately, show what changed, and let the user reload safely.

**Scope:** LaTeX document support is in scope (owner decision 2026-12-16, ADR 0201, reversing the 2026-12-10 decision of ADR 0200 that had moved it after 1.0). Math in Markdown (KaTeX) was never affected.

## 2. Stack (decided)

- **.NET 10, C#, WPF** for the native shell (windows, tabs, menus, dialogs, file system, settings, IPC).
- **WebView2** for all editing and rendering surfaces.
- **Web layer:** TypeScript, bundled with Vite, served to WebView2 via `SetVirtualHostNameToFolderMapping` from local files. The app must work fully offline. No CDN loads at runtime.
- **Editor:** Monaco (also provides the diff editor used in section 5.4).
- **Markdown pipeline:** unified / remark / rehype (mdast + hast). Chosen over markdown-it because (a) it carries source positions for scroll sync and (b) the Phase 2 WYSIWYG editor (Milkdown/ProseMirror) works on the same mdast model.
- **LaTeX:** Tectonic, invoked as an external process, compiling to PDF (downloaded on first use, ADR 0013, 0201); the PDF is shown with pdf.js (ADR 0201, 0203).
- **Installer/updates:** Velopack unless you find a concrete blocker; record the decision either way as an ADR.
- **Tests:** xUnit for .NET, Vitest for the web layer, Playwright (against the web bundle in a browser) for render snapshots, FlaUI for WPF UI automation smoke tests.

Before using any library API, check its current documentation (Context7 if available, otherwise official docs). Do not code from memory for library APIs. Pin all dependency versions.

**License rule:** only MIT, Apache-2.0, BSD, ISC, MPL-2.0 or similarly permissive dependencies may be bundled. No GPL/AGPL in the shipped app. Keep `THIRD_PARTY_NOTICES.md` current.

## 3. Architecture constraints (non-negotiable)

These exist so two planned future phases stay cheap. Do not violate them for convenience.

1. **Three layers:**
   - `Folio.Core` (class library, no WPF references): document model, file I/O, encoding/line-ending handling, file watching, change detection, session state, settings, recent files, workspace/search, export orchestration, LaTeX compile service, IPC protocol. All business logic lives here and is unit tested.
   - `Folio.Web` (TypeScript/Vite project): editor, renderers, preview, diff view, outline. Talks to the host only through a single typed message bridge (`postMessage` with a versioned JSON schema shared as TypeScript types and generated/mirrored C# records).
   - `Folio.App.Wpf` (WPF shell): windows, tabs, menus, dialogs, WebView2 hosting, taskbar/jump lists. MVVM; ViewModels live in a UI-agnostic project (`Folio.ViewModels`, referencing Core only) wherever practical.
2. **Shell portability:** a later phase will replace the WPF shell with WinUI 3. Anything that would need rewriting for that port must be confined to `Folio.App.Wpf`. Keep it thin.
3. **WYSIWYG readiness:** a later phase adds rendered-view editing for Markdown (Milkdown or similar on mdast). Keep the Markdown parse/serialize pipeline as an isolated module in `Folio.Web` with its own tests, so a WYSIWYG editor can plug in beside Monaco on the same document.
4. **Host bridge security:** the message bridge is exposed only to the app's own pages (virtual host origin check). User HTML documents never get the bridge (see 5.6).

## 4. Supported formats

| Format | Raw view | Rendered view |
|---|---|---|
| Markdown (`.md`, `.markdown`, `.mdx` read as md) | Monaco, md syntax | Full pipeline below |
| HTML (`.html`, `.htm`) | Monaco | Isolated WebView2 (5.6) |
| LaTeX (`.tex`) | Monaco, LaTeX syntax | Tectonic-compiled PDF, shown with pdf.js (ADR 0201, 0203) |
| Plain text, JSON, YAML, TOML, XML, CSV/TSV, code | Monaco with appropriate language | CSV/TSV: sortable table view. Others: raw only |
| Anything else that is text | Monaco plain text | none |

Binary files: refuse politely, offer "Open with default app".

### 4.1 Markdown rendering must support

- CommonMark + full GFM: tables (with alignment), task lists (clickable in rendered view, writes back to source), strikethrough, autolinks, footnotes.
- GitHub alerts/callouts (`> [!NOTE]`, `[!TIP]`, `[!IMPORTANT]`, `[!WARNING]`, `[!CAUTION]`) with distinct colors.
- YAML front matter: hidden from render, shown as a collapsible metadata panel.
- Math: `$inline$`, `$$block$$`, and ```` ```math ```` fences, rendered with KaTeX.
- Mermaid diagrams (all diagram types the bundled Mermaid version supports, including flowchart, sequence, class, state, ER, gantt, pie, quadrant, xychart, timeline, mindmap, gitGraph).
- Charts: ```` ```vega-lite ```` and ```` ```vega ```` fences via vega-embed. Data may be inline or a relative file path next to the document.
- GitHub-style ```` ```geojson ```` / ```` ```topojson ```` map fences (Leaflet, offline tiles not required; show shapes on a blank or simple basemap).
- Syntax-highlighted code blocks via Shiki, with copy button and line numbers toggle.
- Heading anchors and an auto-generated outline (section 5.7).
- Emoji shortcodes, definition lists, sub/superscript, highlight (`==text==`), abbreviations.
- Raw inline HTML allowed (including `style` attributes and `<span style="color:...">` so colored text works), sanitized with DOMPurify: no scripts, no event handlers, no iframes to remote origins.
- Relative images and links resolve against the document's folder. Remote images: blocked by default with a one-click "load remote content for this document" bar, plus a global setting.
- Light and dark rendered themes that follow the app theme, and a GitHub-like default stylesheet. Users can drop a custom CSS file in the settings folder to override.
- Each diagram/chart/math block that fails to render shows an inline error box with the error message, never a blank or a crashed preview.

## 5. Features (v1)

### 5.1 Tabs and windows
- Multiple documents as tabs; multiple top-level windows.
- Drag a tab out to create a new window; drag tabs between windows; reorder by drag. Also provide commands: "Move tab to new window", "Merge all windows".
- Tab shows dirty marker and an "externally changed" marker.
- Close prompts for unsaved changes (Save / Don't save / Cancel), batched when closing a window with several dirty tabs.
- Session restore: on launch, reopen the windows, tabs, view modes and scroll positions from last session.
- Hot exit: unsaved buffers survive app close and restart (stored in app data), like VS Code. Setting to disable.
- Recent files and recent folders (File menu and Windows jump list).

### 5.2 Views
- Three modes per tab: Raw, Rendered, Split (side by side). Toggle with Ctrl+Shift+V cycling, plus toolbar buttons.
- Split view: live preview updates as you type (debounced, target under 150 ms for typical documents), bidirectional scroll sync using source positions.
- Preview preserves scroll position across re-renders and reloads.
- Zoom per view (Ctrl+wheel, Ctrl+0 reset).

### 5.3 Editing
- Monaco with find/replace (regex), multi-cursor, word wrap toggle, minimap toggle, line numbers, bracket matching.
- Markdown helpers: Ctrl+B/I/K for bold/italic/link, paste an image from clipboard saves it to an `assets/` folder beside the document and inserts the link, paste a URL over selected text makes a link, table formatting command.
- **Preserve the file exactly** except for the user's edits: original encoding (UTF-8 with/without BOM, UTF-16), line endings (CRLF/LF), and trailing newline state. Never normalize silently. Show encoding and line ending in the status bar with commands to change them.
- Save, Save As, Save All, Revert. Optional autosave (off by default).

### 5.4 External change detection (highest-priority feature)
Agents frequently rewrite open files. This must be rock solid.
- Watch every open file and every open workspace folder.
- `FileSystemWatcher` alone is not enough. Implement: debounce (coalesce bursts), content-hash comparison (ignore events where content is unchanged), handling of atomic save patterns (write temp then rename/replace, delete then create), watcher buffer overflow recovery, and a periodic polling fallback (mtime + size + hash) so nothing is ever missed. Network/WSL paths fall back to polling.
- Suppress events caused by the app's own saves (compare against the hash we just wrote).
- When an open file changes on disk:
  - **No unsaved edits:** show a non-modal banner "Changed on disk" with Reload and Show changes. Setting "Auto-reload when clean" (default **on**): reload automatically, keep scroll position, and briefly highlight changed regions in both raw and rendered views, with a "What changed" button that opens the diff.
  - **Unsaved edits:** never auto-reload. Banner offers: Show diff (Monaco diff editor, disk vs buffer, with per-hunk accept), Reload (discard my edits, with confirmation), Keep mine (mark buffer as diverged; saving then asks to overwrite).
  - **Deleted or renamed away:** banner offers Keep open as unsaved, Close, or (if a same-named file reappears within a few seconds, as with atomic saves) treat as a modification instead.
- Background tabs get the marker too; the banner appears when the tab is focused.
- Rapid repeated changes (an agent streaming edits) must not cause flicker storms: rate-limit auto-reloads to at most a few per second and always land on the final content.
- Covered by thorough Core unit tests, including simulated atomic saves, bursts, overflow, and self-save suppression.

### 5.5 LaTeX

_Back in scope by owner decision 2026-12-16 (ADR 0201; it had been moved after 1.0 on 2026-12-10, ADR 0200). Tectonic is downloaded on first use after the user agrees (ADR 0013, 0202, 0203); the rendered view is pdf.js in the user-content WebView2 (ADR 0203)._

- Bundle Tectonic (or download a pinned release on first use into app data with checksum verification; record the choice as an ADR).
- Compile on save (and on a manual Build command), debounced, cancelling stale compiles. Rendered view shows the PDF (WebView2's PDF viewer is acceptable; pdf.js if needed for features below).
- Error panel parses the Tectonic log into a clickable list that jumps to file:line in the raw view.
- Multi-file projects: detect the root document (`% !TEX root = ...` magic comment, else the file with `\documentclass`), watch included files and `.bib` files.
- First-use package downloads happen in the background with progress, and failures show a clear message rather than a hang.
- Stretch within this milestone: SyncTeX forward/inverse search between source and PDF.

### 5.6 HTML
- Rendered view uses a **separate, isolated WebView2** with no host bridge, its own user data folder, and the document's folder as its only local file scope.
- Scripts enabled by default (agent-generated HTML reports often need JS for charts), with a per-document "Disable scripts" toggle and a global default setting.
- External links open in the system browser, never navigate the preview away. Downloads and popups are blocked.
- Reload on external change as in 5.4.

### 5.7 Workspace, outline and search
- Open Folder: left sidebar file tree (filter by supported types toggle, show/hide hidden), new file/folder, rename, delete to Recycle Bin, reveal in Explorer.
- Outline panel for the active document (Markdown headings, HTML headings, LaTeX sections: back in scope 2026-12-16, ADR 0201), click to navigate both views.
- Quick Open (Ctrl+P) fuzzy file finder within the workspace.
- Find in Files (Ctrl+Shift+F): text and regex, include/exclude globs, results grouped by file, click to open at line. Must stay responsive on folders with tens of thousands of files (respect `.gitignore`, skip `node_modules`, `.git`, `bin`, `obj` by default).
- Tree reflects external file creation/deletion live (agents create files).

### 5.8 Export and print
- Markdown/HTML: Export to PDF (WebView2 `PrintToPdfAsync`, page size and margin options, print stylesheet), Export to self-contained HTML (CSS inlined, Mermaid/Vega rendered to inline SVG, images embedded as data URIs, KaTeX CSS and fonts embedded), Print (system print dialog).
- LaTeX (back in scope 2026-12-16, ADR 0201): the compiled PDF is the export; Print prints the PDF.
- Copy rendered selection as rich text (HTML clipboard format) so it pastes nicely into email and Word.

### 5.9 Windows integration
- Single instance per user: launching again (or `folio <paths>` from a terminal) sends the paths to the running instance over a named pipe and opens them as tabs in the most recent window. Flags: `--new-window`, `--line N`, `--wait` (block until the tab is closed, so it can be used as `$EDITOR`/`git` editor).
- Per-user file associations for supported extensions, registered by the installer and toggleable in settings ("Set as default for .md", etc.). Do not hijack associations without the user's action.
- Explorer "Open with Folio" context menu entry for files and folders.
- Explorer preview pane handler for `.md` (rendered preview). This is a COM shell extension; build it as its own project and milestone, out-of-process, and it must never crash Explorer. If it proves unstable, ship v1 without it and record why.
- Follows Windows light/dark theme and accent color; per-monitor DPI aware; respects "reduce motion".
- **Built-in MCP server (owner decision 2026-12-10, CC-Docket q8; M7):** `folio mcp` runs a local stdio MCP server that forwards to the running Folio over the existing current-user named pipe (starting it if needed), so Claude can open and display supported files and get render reports back (open, render_report, list_tabs, close, reveal; screenshot and wait_for_close optional). Display only: it never edits or saves files (5.3), adds no network listener, and does not weaken user-HTML isolation. Beads folio-8mi; ADR when the work starts.

### 5.10 General
- Settings UI plus a JSON settings file (Core owns the schema; UI edits the same file; external edits to it apply live).
- Keyboard shortcuts for everything common, with a Command Palette (Ctrl+Shift+P).
- Status bar: line/column, encoding, line ending, language, word count, render status.
- Large files: open a 50 MB text file without freezing; above a threshold, disable live preview and show a notice.
- Logging (rolling files in app data) and a crash handler that preserves unsaved buffers.
- Accessibility: keyboard navigable shell, UI Automation names on controls, screen-reader-friendly rendered HTML.

## 6. Out of scope for v1 (planned Phase 2, do not build, do not preclude)
- WYSIWYG editing in the rendered Markdown view.
- WinUI 3 shell replacing WPF.
- AsciiDoc and reStructuredText rendering.
- Plugins/extensions API.

## 7. Milestones

Work in this order. Each milestone ends with every gate in section 8 passing, a commit, a tag (`m1`, `m2`, ...), and a push.

- **M0 Scaffold:** solution and projects per section 3, `CLAUDE.md`, `docs/` (ARCHITECTURE.md, decisions/ ADR folder, PROGRESS.md), Beads issues for every milestone broken into tasks, Graphify set up, GitHub Actions CI on `windows-latest` (build, .NET tests, web tests), and the fixture corpus (section 8.3).
- **M1 Shell:** windows, tabs, tear-off, open/save with exact preservation, recent files, single instance + CLI + named pipe, settings, theme, session restore, hot exit, plus the message bridge, WebView2 hosting and the Monaco raw editor (moved from M2 by owner decision q2, 2026-12-09; see docs/decisions).
- **M2 Editor and Markdown:** full Markdown pipeline (4.1), view modes, split view with scroll sync.
- **M3 External change detection:** all of 5.4 including diff view.
- **M4 HTML:** 5.6. (5.5 LaTeX moved out of the initial release by owner decision 2026-12-10, ADR 0200.)
- **M5 Workspace:** 5.7.
- **M6 Export and print:** 5.8.
- **M7 Windows integration and installer:** 5.9 (preview handler last), Velopack packaging, signed-or-unsigned release build documented.
- **M8 Hardening:** performance pass, large files, accessibility pass, crash handling, final documentation, README with screenshots.

## 8. Verification (how you know you are done without a human)

### 8.1 Gates for every milestone
1. `dotnet build` with warnings as errors, zero warnings.
2. All xUnit, Vitest, Playwright and FlaUI tests pass.
3. Every feature in the milestone has tests. Core logic: unit tests. Rendering: snapshot tests against fixtures. Shell behavior: at least one FlaUI smoke test per user-facing feature.
4. Visual self-check: run the screenshot harness (8.2), then open and look at the screenshots yourself. Compare against what the spec says should be visible. Fix what is wrong before closing the milestone. Save the screenshots under `docs/screenshots/mN/`.
5. Update `docs/PROGRESS.md`: what was built, what was deferred and why, known issues, decisions made.

### 8.2 Screenshot harness
Build `tools/Folio.Snap`: launches the app, opens given fixtures in given view modes and window sizes, waits for render-complete signals from the web layer (do not use fixed sleeps), captures PNGs of the window, and exits. Provide light and dark theme runs. This is how you see your own work; use it often, not just at gates.

### 8.3 Fixture corpus (`fixtures/`)
Create documents that exercise every item in section 4.1 (one "kitchen sink" Markdown file plus focused files per feature), broken inputs (malformed Mermaid, bad math, invalid Vega spec), encoding variants (UTF-8 BOM, UTF-16 LE, CRLF, LF, no trailing newline), a large file generator, a multi-file LaTeX project with a `.bib`, a LaTeX file with a deliberate error, and HTML files with and without scripts. Also an "agent simulator" script that rewrites a fixture repeatedly using atomic-save patterns, for testing 5.4.

## 9. Operating rules for unattended work

1. **Plan first.** In M0, write `docs/ARCHITECTURE.md` and create the Beads issue graph for all milestones before writing feature code. Keep it current as you learn.
2. **State lives in the repo, not the conversation.** Beads owns the work queue; `CLAUDE.md` holds the standing rules from this spec in condensed form; `docs/PROGRESS.md` and ADRs hold decisions. Assume your context can be compacted or restarted at any time and that you must be able to resume from the repo alone.
3. **Do not stop to ask questions.** When something is ambiguous, pick the option most consistent with this spec, record it as an ADR in `docs/decisions/` with status "Accepted (revisit)", and continue. The owner reviews ADRs later.
4. **Only stop and wait for the owner when:** a credential, payment, or account is required; an action would affect anything outside this repository folder and app data (system-wide installs, registry beyond per-user HKCU test keys, other repos); the only workable dependency has a disallowed license; or the same blocker has defeated three genuinely different approaches. When stopping, write the blocker into `docs/PROGRESS.md` and a Beads issue, then continue with any other unblocked work before going idle.
5. **Do not cut scope on your own.** If a feature turns out much harder than expected, keep going with a different approach. If you truly cannot complete it, finish everything else in the milestone, mark that item deferred with a written reason in PROGRESS.md, and move on. Never silently drop or stub a feature and call it done.
6. **Small commits** with clear messages after each completed task; push at each milestone tag. Never force-push, never rewrite published history.
7. **Tests must be real.** Never weaken, skip, or delete a test to make a gate pass. If a test is wrong, fix the test and note why in the commit message.
8. **Keep the build green.** Never end a work session with a failing build on `main`.
9. **Respect the file-preservation rule (5.3)** in your own tooling too: the app must never alter user files except on explicit save.

## 10. Repository
- GitHub repo: **bbuehne/Folio, private, MIT license** (decided by owner 2026-12-09)
- Default branch `main`. Tags per milestone.

## 11. Start
Begin with M0. Your first actions: read this file fully, set up the repository and tooling, write `CLAUDE.md` and `docs/ARCHITECTURE.md`, create the Beads issue graph, then start M1.
