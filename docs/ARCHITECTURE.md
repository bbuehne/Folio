# Folio architecture

Status: design baseline written in M0 (Beads `folio-53h.4`, 2026-12-09). Keep it current: when an implementation task changes a decision here, update this file in the same commit and record the change in an ADR under `docs/decisions/`.

This file tells an agent with no conversation history how Folio is put together and why. `SPEC.md` is the product spec; this file is the "how". Where the two disagree, `SPEC.md` wins and this file is wrong.

**Owner decision q2 (2026-12-09):** the message bridge, WebView2 hosting and the Monaco raw editor moved from M2 into M1. M1 already edits through Monaco. There is no native WPF text editor at any point.

**How to read the verification marks**

- **[verified]**: checked against current official docs while writing this file (source named). Still pin versions and re-check if you upgrade.
- **[intent]**: a design decision or an assumption about a library that has not been tested yet. The implementing task must confirm it with a test and fix this file if it is wrong.

Versions current on 2026-12-09 (from the npm registry and Microsoft Learn): Microsoft.Web.WebView2 1.0.4370.26 (latest stable), monaco-editor 0.58.0, vite 8.4.2, unified 11.0.5, remark-parse 11.0.0, ts-json-schema-generator 2.10.0 (MIT). Pinning is done by the tasks that add them.

---

## 1. Layers and project map

```mermaid
flowchart LR
  subgraph Native["Native process (Folio.exe)"]
    App["Folio.App.Wpf<br/>net10.0-windows<br/>windows, WebView2 hosting, dialogs"]
    VM["Folio.ViewModels<br/>net10.0<br/>window/tab/command VMs, per-tab bridge session"]
    Core["Folio.Core<br/>net10.0<br/>documents, I/O, watching, settings, session, IPC, bridge codec"]
    App --> VM --> Core
    App --> Core
  end
  subgraph WV["WebView2 (app environment)"]
    Web["Folio.Web bundle<br/>TS + Vite: Monaco, Markdown pipeline, preview, diff"]
  end
  subgraph UC["WebView2 (user-content environment)"]
    Html["User HTML / LaTeX PDF<br/>no bridge"]
  end
  App <-- "bridge v1 (postMessage JSON)" --> Web
  App --> Html
```

| Project | Kind / TFM | Owns | May reference |
|---|---|---|---|
| `Folio.Core` | class library, `net10.0` | Document model and text buffer, encoding/EOL detection, exact-preservation I/O, file change monitor and per-document state machine, self-save suppression, settings schema and store, session and hot exit store, recent files, workspace and search, export orchestration, LaTeX compile service (post-1.0, ADR 0200), single-instance IPC and CLI parsing, bridge envelope codec and generated bridge records, `AppPaths` | BCL only, plus vetted permissive NuGet packages. Never WPF, WinUI, WebView2 |
| `Folio.ViewModels` | class library, `net10.0` | Window, tab, command, banner, status bar, settings view models; per-tab `BridgeSession` that routes bridge messages to Core and commands; the shell seam interfaces (section 2) | `Folio.Core` only |
| `Folio.App.Wpf` | WPF exe, `net10.0-windows` | XAML views, `App` startup, WebView2 hosting (`WebViewHost`, environments, request blocking), implementations of the seam interfaces, jump lists, DPI and theme plumbing, tab drag/tear-off visuals | `Folio.ViewModels`, `Folio.Core`, WPF, `Microsoft.Web.WebView2` |
| `Folio.Web` | TypeScript, Vite, pnpm | Editor page (Monaco raw editor, rendered preview, split view, diff view, outline), the isolated Markdown module, renderers, the TS bridge client and the protocol types (source of truth) | npm packages under the license rule |
| `Folio.PreviewHandler` (M7) | out-of-process COM server, `net10.0-windows` | Explorer preview pane for `.md` | `Folio.Core`, WebView2, the `preview` page of `Folio.Web`. Never `Folio.App.Wpf` |
| `tools/Folio.Snap` | console, `net10.0-windows` | Screenshot harness (SPEC 8.2) | FlaUI; talks to the app only through CLI, the automation pipe and UI Automation |
| `tools/Folio.BridgeGen` | console, `net10.0` | Generates C# bridge records from the JSON Schema (section 6.8) | BCL only |

Why `Folio.ViewModels` targets `net10.0` and not `net10.0-windows`: with a plain `net10.0` target, WPF assemblies (`PresentationFramework`, `WindowsBase`) cannot be referenced at all, so the compiler enforces the boundary before any test runs. **[intent]**

### 1.1 Folder layout

Root config files (`global.json`, `Directory.Build.props`, `Directory.Packages.props` if central package management is used, `.editorconfig`, `.gitattributes`, solution file) are created by `folio-53h.1`/`folio-53h.2`; treat those files as authoritative for names.

```
/                         root config, solution, SPEC.md, CLAUDE.md, AGENTS.md
src/
  Folio.Core/             Bridge/Generated/*.g.cs is generated, committed, never hand-edited
  Folio.ViewModels/
  Folio.App.Wpf/
  Folio.Web/              package.json, vite.config.ts, src/, tests/unit (Vitest), tests/e2e (Playwright)
  Folio.PreviewHandler/   (M7)
tests/
  Folio.Core.Tests/       xUnit
  Folio.ViewModels.Tests/ xUnit, fake seams
  Folio.Architecture.Tests/  reference rules (section 1.2)
  Folio.UiTests/          FlaUI smoke tests
  bridge-contract/        golden bridge envelopes shared by xUnit and Vitest (section 6.8)
tools/
  Folio.Snap/
  Folio.BridgeGen/
  (agent simulator and large-file generator from folio-53h.8)
fixtures/                 read-only corpus (SPEC 8.3). Tests copy fixtures to a temp dir before touching them
docs/
  ARCHITECTURE.md  EXECUTION_PLAN.md  PROGRESS.md
  decisions/              ADRs, NNNN-title.md
  screenshots/mN/
```

Web build output: `src/Folio.Web/dist/` is copied into the app output as `web/` next to `Folio.exe`, and that folder is what the app virtual host maps (section 5). The exact MSBuild wiring belongs to `folio-53h.2`/`folio-53h.3`; the contract is "a `web/` folder beside the exe containing `editor.html` and its hashed assets". **[intent]**

### 1.2 How the reference rules are enforced

1. **Compile time:** Core and ViewModels target `net10.0`, so WPF types do not resolve there.
2. **Architecture test** (`tests/Folio.Architecture.Tests`, plain reflection, no third-party library): loads each Folio assembly and checks `GetReferencedAssemblies()`:
   - `Folio.Core` references no `Folio.*` assembly and none of `PresentationFramework`, `PresentationCore`, `WindowsBase`, `System.Xaml`, `Microsoft.Web.WebView2.*`, `Microsoft.WindowsAppSDK*`.
   - `Folio.ViewModels` references `Folio.Core` and nothing from the same deny list.
   - `Folio.PreviewHandler` does not reference `Folio.App.Wpf` or `Folio.ViewModels`.
3. **Graphify** (EXECUTION_PLAN section 2): a `graphify path` query was evaluated in M0 and is not a reliable layering gate: in M0 the graph has no `System.Windows` node and `Folio.Core` matches ambiguously, so "no path" proves nothing. The architecture test is the authoritative check; the graphify path query is only a manual aid.
4. **Web isolation:** an ESLint `no-restricted-imports` override on `src/Folio.Web/src/markdown/**` forbids imports of `monaco-editor`, `../bridge`, `../render`, `../views`, and the Vitest suite for that folder runs in the `node` environment (no DOM). If the module ever needs the DOM, those tests fail.

---

## 2. WinUI 3 portability

Rule: anything that would be rewritten for a WinUI 3 shell lives only in `Folio.App.Wpf`. ViewModels and Core talk to the shell through interfaces defined in `Folio.ViewModels` (shell services) or `Folio.Core` (when Core itself needs them).

| Seam (interface) | Defined in | Purpose | WPF implementation |
|---|---|---|---|
| `IUiDispatcher` | ViewModels | `Post`, `InvokeAsync`, `CheckAccess` for marshalling Core events to the UI thread | `Services/WpfUiDispatcher` wraps `Dispatcher` (built, folio-72m.8) |
| `IDialogService` | ViewModels | message boxes, the batched "Save / Don't save / Cancel" prompt, open/save file pickers, folder picker, confirmations | `Services/DialogService`: `ShellDialog` for prompts and confirmations, `OpenFileDialog`/`SaveFileDialog`, `MessageBox` for errors (built; folder picker later) |
| `IClipboard` | ViewModels | text (M1), HTML clipboard format (copy rendered selection), image read for paste-image | `Services/WpfClipboard` over `System.Windows.Clipboard`, text only so far (built) |
| `IThemeService` | ViewModels | current `ThemeSnapshot` (light/dark/high contrast, accent color, reduced motion) and a change event | `Services/ThemeService`: settings override, else HKCU `AppsUseLightTheme` (read only); `SystemEvents.UserPreferenceChanged`; applies `Application.ThemeMode` (Fluent, ADR 0071). Exposes a `ThemeVariant` today, not the full snapshot (built) |
| `IWindowManager` | ViewModels | create/activate/close windows, move a tab to a window, merge windows, window bounds for session | `Services/WindowManager` maps each `WindowViewModel` to a `MainWindow` (built; `TabMoved` is a no-op until per-tab WebView2 hosting, folio-7aq.2 / folio-72m.10) |
| `IShellIntegration` | ViewModels | reveal in Explorer, open with default app, delete to Recycle Bin, open URL in system browser, jump list update, foreground activation | Win32/shell APIs in App |
| `IWebSurfaceFactory` / `IWebSurface` | ViewModels | create the per-tab web surface, navigate, post a message, receive messages (with source URI), print to PDF, capture | `WebViewHost` around the WPF `WebView2` control |
| `IBridgeChannel` | Core | raw string transport: `Send(string json)`, `event Received(string json, string sourceUri)` | implemented by `WebViewHost` |

Things that are allowed only in `Folio.App.Wpf`: XAML, `System.Windows.*`, `Microsoft.Web.WebView2.Wpf`/`.Core`, Win32 interop for windows/jump lists/DPI, tab drag adorners and hit testing, WPF converters and styles. ViewModels expose plain properties, `ICommand`s and events; no `Visibility`, `Brush` or `DependencyObject` types.

Porting estimate this buys: a WinUI 3 shell re-implements the views and the seam implementations; Core, ViewModels, Folio.Web, the bridge protocol and all non-UI tests carry over unchanged. WebView2 has a WinUI 3 control with the same `CoreWebView2` core API, so `WebViewHost` logic ports largely by copy. **[intent]**

---

## 3. WYSIWYG readiness

### 3.1 The isolated Markdown module (`Folio.Web/src/markdown/`)

Pure functions, no DOM, no Monaco, no bridge (enforced, section 1.2):

```ts
parse(source: string, options?): Root            // mdast with position {start,end:{line,column,offset}} on every node
toHast(tree: Root, options): HastRoot            // block elements carry data-source-start / data-source-end line attributes
serialize(tree: Root, options?): string          // remark-stringify with the same extensions
extensions: the list of remark/micromark plugins (GFM, math, front matter, alerts, emoji, deflist, sub/sup, mark, abbr)
```

The renderer (`src/render/`) turns hast into DOM, sanitizes with DOMPurify, and runs the async blocks (KaTeX, Mermaid, Vega, Shiki, Leaflet). Scroll sync uses the `data-source-*` attributes. Because the module is DOM-free it can also run in a Web Worker for big documents; whether M2 does that is decided in `folio-7aq.4` by measurement.

**Serialization is not lossless.** remark-stringify picks its own markers and spacing (options such as `bullet`, `emphasis`, `fence`, `listItemIndent`, `setext`) **[verified: remark-stringify Options, Context7 /remarkjs/remark]**. Running `serialize(parse(x))` over a whole file would reformat it and break the exact-preservation rule. The module's test suite therefore has two parts: round-trip fidelity per construct (with a written list of known normalizations), and "splice" tests (below).

### 3.2 How a WYSIWYG editor (Milkdown/ProseMirror) would plug in (Phase 2, not built)

```mermaid
flowchart LR
  Core["Core document (authoritative)"] <-- "doc.open / doc.changed" --> Model["Monaco text model<br/>(in-page linearization point)"]
  Model --> Raw["Monaco view (Raw)"]
  Model --> Parse["markdown.parse"] --> Preview["Rendered view"]
  Parse --> WYS["WYSIWYG view (Phase 2)"]
  WYS -- "changed blocks -> serialize(block) -> source splice by position" --> Model
```

- The Monaco text model stays the single in-page text model even when the Raw view is hidden. The WYSIWYG view is a projection of it, built from the mdast of the current text.
- A WYSIWYG edit is turned into a **source edit**: find the top-level block(s) whose mdast changed, serialize only those, and replace exactly their `position.start.offset..position.end.offset` range in the Monaco model. Untouched blocks keep their original bytes.
- That source edit flows through the same path as typing (`doc.changed`, section 4), so Core, dirty tracking, hot exit, save and change detection need no WYSIWYG-specific code.

---

## 4. Document model and ownership

### 4.1 Decision: Core owns the authoritative document; Monaco is the in-page linearization point

| Concern | Why it pushes the buffer into Core |
|---|---|
| Hot exit and crash safety (SPEC 5.1, 5.10) | Core can snapshot dirty buffers without asking a WebView. A WebView renderer crash (`ProcessFailed`) or a wedged page loses nothing that Core already mirrored |
| Save | Save encodes from Core's buffer; no need to pull 50 MB out of a page first (only a cheap flush/hash check) |
| External-change diffing (SPEC 5.4) | The state machine compares disk content with the buffer and computes reload hunks in Core, where it is unit tested |
| Byte-exact preservation (SPEC 5.3) | Encoding, BOM, per-line terminators and trailing-newline state are Core data; the web layer never sees or decides them |
| Tabs without a live WebView | A tab restored from session but never activated, or a hibernated tab, still has a full document in Core |
| Large files | Core holds the text in a rope/piece table; Monaco gets it once (chunked) and afterwards only deltas cross the bridge |

But Core does not edit text on its own while a page is attached. **Every text mutation is applied in the Monaco model first** (user typing, paste, task-list toggles, host-initiated reloads, per-hunk accepts) and reaches Core as a `doc.changed` event. Host-initiated changes are sent as `doc.applyEdits` requests against a `baseVersion`; the page applies them only if its model is still at that version, otherwise it answers `conflict` and Core recomputes against the newer buffer (it will already have received the page's edits, because page-to-host messages are ordered). One writer at a time, one ordering point, no operational transform. **[intent]**

When a tab has no attached page, Core applies changes directly (for example auto-reload of a never-activated background tab). When the page attaches it receives the current content via `doc.open`.

### 4.2 The text buffer and exact preservation

- **Document metadata (Core):** path, encoding (`utf-8`, `utf-16le`, `utf-16be`, plus `utf-32le`/`utf-32be` with BOM and the `windows-1252` fallback, ADR 0034), `hasBom`, dominant EOL (used for newly inserted line breaks), `diskHash` (SHA-256 of the bytes last read or written), `diskSize`, `diskMtime`, `version`, `savedVersion`.
- **Buffer (Core):** decoded text kept as lines that each carry their **own** terminator (`CRLF`, `LF`, `CR`, or none for the last line). Trailing-newline state is simply whether the last line has a terminator. Mixed-EOL files are kept exactly as they are; only lines the user creates get the dominant EOL.
- **Open-time round-trip check:** after decoding, Core re-encodes the buffer with the detected metadata and compares to the original bytes. If they differ (invalid sequences, unsupported encoding), the document opens **read-only** with a notice, rather than risk a silent change on save. **[implemented: `Folio.Core.Documents`, folio-72m.1, ADR 0034]**
- **Edit protocol uses line/column ranges, not offsets.** Monaco positions are 1-based line and column in UTF-16 code units, the same unit as .NET `char`. **[intent: verify with astral-plane and CRLF fixtures in folio-7aq.1 contract tests]** Using line/column means Core never depends on how Monaco represents line breaks. Monaco's text buffer is believed to normalize mixed line endings when a model is created (behavior inherited from VS Code's text buffer) **[intent: not verified, test in folio-7aq.3]**; with this protocol that does not matter, because Core keeps the original terminators and treats any line break in inserted text (`\r\n`, `\n`, `\r`) as "new line, use dominant EOL".
- **Consistency check:** `doc.flush` returns the page's `version` and the SHA-256 of `model.getValue()` with LF line endings. Core computes the same over its buffer with all terminators shown as LF. A mismatch aborts the save and triggers a resync (section 4.3). This check runs before every save and in tests after every scripted edit.
- **Dirty state** is owned by Core: `version != savedVersion`, refined by Monaco's alternative version id (sent with each `doc.changed`) so undoing back to the saved state clears the dirty marker.

### 4.3 Save path, end to end

```mermaid
sequenceDiagram
  participant U as User
  participant W as Folio.Web (tab page)
  participant A as App.Wpf (WebViewHost)
  participant V as ViewModels (TabViewModel)
  participant C as Core (DocumentService)
  participant FS as Disk
  U->>W: Ctrl+S inside Monaco
  W->>A: event command.invoke {commandId:"file.save"}
  A->>V: Received(json, source) -> BridgeSession
  Note over V: (Ctrl+S with focus in WPF chrome goes straight to SaveCommand)
  V->>C: SaveAsync(docId)
  C->>W: request doc.flush {docId}
  W-->>C: response {version, lfSha256}
  C->>C: compare version + hash with own buffer (mismatch -> abort, resync, error banner)
  C->>C: encode buffer with original encoding/BOM/terminators
  C->>C: register expected hash with SelfSaveSuppressor
  C->>FS: write temp file in same folder, flush, replace target
  C->>C: diskHash/mtime/size updated, savedVersion = version, delete hot-exit snapshot
  C->>W: event doc.saved {docId, version, altVersionId}
  C-->>V: Saved -> tab clears dirty marker
```

- **Replace strategy:** temp file in the same folder, flushed, then `File.Replace` with a backup name; in-place write (with a flushed backup copy) for hard-linked files and when the replace fails; read-only files refused (ADR 0031, tested in `folio-72m.1`). Either way the self-save suppressor is armed before the first byte hits disk.
- **Resync:** on mismatch Core sends `doc.getText`; the page returns its full text (chunked). Core shows an error banner ("Editor and saved copy disagreed; the editor's content was kept") and logs both hashes. The editor's text wins because it is what the user sees; Core rebuilds lines with the dominant EOL only where it cannot map lines back, and the banner says so. This path should never run; tests make it visible if it does.
- **Diverged buffer** (SPEC 5.4 "Keep mine"): saving asks to overwrite before step "write temp file".
- **Save As / encoding or EOL change commands** change Core metadata, then save as above. An explicit "Change line endings" command rewrites terminators in Core and pushes the result through `doc.applyEdits` so the page stays in sync.

### 4.4 Change-detection path, end to end (SPEC 5.4)

```mermaid
flowchart TD
  FSW["FileSystemWatcher per watched directory<br/>(threadpool callbacks only enqueue)"] --> Q["Channel of raw events"]
  Poll["Poller: mtime + size, hash on change<br/>(all files; only mechanism for network/WSL paths)"] --> Q
  Ovf["Watcher error / buffer overflow -> full rescan of affected roots"] --> Q
  Q --> Deb["Per-path coalescer (debounce, rename/delete+create pairing)"]
  Deb --> Probe["Probe: read bytes (share ReadWrite|Delete, retry on sharing violation), hash"]
  Probe --> Supp{"hash == diskHash<br/>or matches SelfSaveSuppressor?"}
  Supp -- yes --> Drop["ignore (update mtime only)"]
  Supp -- no --> SM["Per-document change state machine"]
  SM -- clean + auto-reload on --> RL["Reload: decode, line diff vs buffer, rate-limit (latest wins)"]
  SM -- dirty --> Ban["ViewModel banner: Show diff / Reload / Keep mine"]
  SM -- deleted --> Grace["grace window: reappears -> treat as modification;<br/>else banner: Keep as unsaved / Close"]
  RL --> AE["doc.applyEdits {reason:'reload', highlight:true}"]
  AE --> Page["Page applies hunks, keeps scroll, highlights ranges"]
  Page -- "doc.changed" --> Core2["Core buffer == disk, savedVersion = version, diskHash = new"]
```

- The state machine is pure Core code with an injected clock, so bursts, atomic-save patterns, overflow and self-save suppression are unit tested without real timers (`folio-e33.*`).
- Background tabs: the state machine runs for every open document; ViewModels show the tab marker immediately and the banner when the tab is focused.
- Rate limiting: at most a few reloads per second per document, always landing on the final content; intermediate contents are skipped, not queued.
- "Show changes"/"Show diff": Core sends the disk text to the page (`diff.open`, M3); the Monaco diff editor shows disk (original) against the live model (modified). Per-hunk accept is a model edit and flows back as `doc.changed`.
- Workspace folders (M5) use the same monitor; tree updates are separate events from document changes.

### 4.5 Large files

- Threshold settings (Core settings schema, `folio-72m.2`): above a size threshold live preview is off and a notice shows (SPEC 5.10). Default values are set by measurement in `folio-7aq.3`/M8.
- `doc.open` content above the chunk limit is sent in chunks (section 6.5). Monaco's own large-file mode is expected to engage for very large models **[intent: check the pinned Monaco's options in folio-7aq.3]**.
- Core reading, hashing and diffing of large files happen off the UI thread with cancellation.

---

## 5. WebView2 process model

### 5.1 Two environments, two user data folders

| | App environment | User-content environment |
|---|---|---|
| Used by | every tab's editor page (Monaco, preview, diff), Explorer preview handler uses its own copy (M7) | rendered view of HTML documents (SPEC 5.6), LaTeX PDF view (post-1.0, ADR 0200) |
| User data folder | `%LOCALAPPDATA%\Folio\Cache\WebView2\App` | `%LOCALAPPDATA%\Folio\Cache\WebView2\UserContent` |
| Bridge | yes (`IsWebMessageEnabled = true`), origin-checked | none (`IsWebMessageEnabled = false`, no host objects, no injected scripts) |
| Virtual hosts | `app.folio.invalid` -> `<exe dir>\web` (access `Deny`); `doc-<hash>.folio.invalid` -> the document's folder (access `DenyCors`) | `<hash>.folio-user.invalid` -> the document's folder (access `Deny`) |
| Network | blocked except per-document opt-in remote images | per-document opt-in (same bar as Markdown, see ADR list) |
| Navigation | locked to `https://app.folio.invalid/` | locked to the document host; links open in the system browser |

Facts this rests on, all **[verified: Microsoft Learn, WebView2 docs, pages updated 2026]**:

- One browser process per user data folder; WebView2 controls created from environments with the same UDF and options share it; a renderer process can serve several `CoreWebView2` instances that share a UDF. A second environment on the same UDF with different options fails to create WebViews. (Process model.)
- `EnsureCoreWebView2Async(environment)` on the WPF control uses a pre-created environment and must be called on the UI thread. (`WebView2.EnsureCoreWebView2Async`.)
- For WPF, Microsoft recommends a custom UDF location created via `CoreWebView2Environment.CreateAsync(browserExecutableFolder, userDataFolder, options)`. The UDF must not be deleted while the browser process runs. (Manage user data folders.)
- Multiple profiles under one UDF exist as an alternative to separate UDFs; Folio uses a separate UDF for user content because SPEC 5.6 requires its own user data folder and a separate browser process is the stronger boundary.

### 5.2 Virtual host names

- **Chosen names:** app pages at `https://app.folio.invalid/editor.html`; per-document folders at `https://doc-<16 hex of SHA-256(normalized folder path)>.folio.invalid/`; user content at `https://<same hash>.folio-user.invalid/` (a different registrable domain from the app, so user pages are never same-site with app pages).
- **Why `.invalid`:** the `SetVirtualHostNameToFolderMapping` docs recommend names that real sites never use and cite RFC 6761 reserved names (`.example`, `.test`, `.invalid`); they warn that `.local` causes navigation delays and recommend distinct host names for content from sources with different trust. **[verified: CoreWebView2.SetVirtualHostNameToFolderMapping remarks]**
- **Access kinds:** `Deny` blocks cross-origin use entirely; `DenyCors` allows DOM loads (`img`, `script`, `iframe` src) but blocks fetch/XHR; `Allow` allows both. **[verified: CoreWebView2HostResourceAccessKind]** The document-folder host uses `DenyCors` so the preview can show relative images but page script cannot read arbitrary files from it. Vega relative data files are read through the bridge (`fs.readRelative`, Core enforces "same folder or below, size-capped"), not through CORS.
- **Mapping changes** may not apply to the current page until it reloads; mappings also apply to dedicated/shared workers but not service workers; media files over a virtual host can be slow. **[verified: same page]** Consequence: the per-tab page adds its document-folder mapping before navigating; Save As to a different folder adds the new mapping and reloads the page (state is restored from Core and `view.state`).
- `WebResourceRequested` is **not** raised for virtual-host URLs. **[verified: "Custom management of network requests"]** So the request filter below sees only non-local traffic.
- Source maps are not loaded over virtual hosts; Debug builds of Folio.Web use inline source maps. **[verified: "Using local content"]**

### 5.3 Locking down app pages (implemented in `folio-7aq.2`)

1. Before the first navigation: `AddWebResourceRequestedFilter("*", All, All source kinds)` (the 3-parameter overload; the 2-parameter overload is deprecated) **[verified]**. The handler answers every request with a 403 response, except `Image` requests for a document whose user clicked "load remote content".
2. `NavigationStarting`: cancel anything not under `https://app.folio.invalid/`. Links in rendered Markdown are intercepted in the page and sent as `link.open`; the host validates the scheme (`http`, `https`, `mailto`) and opens it through `IShellIntegration`.
3. `NewWindowRequested`: handled and cancelled. `DownloadStarting` (if exposed by the pinned SDK): cancelled.
4. Settings: no host objects, no default script dialogs, no status bar, built-in zoom off (Folio implements zoom per view), dev tools, default context menu and browser accelerator keys only in Debug; also pinch zoom, swipe navigation, autofill, password save and SmartScreen off. **[verified: property names against Microsoft.Web.WebView2 1.0.4370.26; implemented in `AppPageLockdown.ApplySettings`, ADR 0090]**
5. Content Security Policy meta tag in `editor.html`: `default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob: https:; font-src 'self' data:; worker-src 'self' blob:; connect-src 'self'; frame-src 'none'; object-src 'none'; base-uri 'none'`. `img-src https:` is safe because the host filter (step 1) is the real gate. **[intent: Monaco and Mermaid may need adjustments; folio-7aq.3 records any relaxation with a reason]**
6. The navigation URL carries the build id (`editor.html?build=<id>`) so a stale cached entry page is never used after an update.

### 5.4 Pooled vs per-tab WebView2: recommendation per-tab, lazily created

| | Per-tab WebView2 (recommended) | One pooled WebView2 per window |
|---|---|---|
| Monaco undo history, selections, scroll | survive tab switches for free | must save/restore view state on every switch; undo kept only if all models stay in the one page |
| Document-folder mapping and remote-content policy | one document per page: map once, policy per WebView | mapping changes need page reloads; policy must be tracked per request |
| Crash blast radius | one tab's page (renderer may still be shared) | all tabs of the window |
| Memory | higher: one page per open tab. Browser process is shared (same UDF), renderers may be shared | lowest |
| Tab tear-off | either reparent the control (unverified) or recreate from Core state | recreate from Core state |

Reasoning: correctness and simplicity matter more than memory for a document viewer; most of the per-tab cost is the renderer for each page, and hidden tabs can shed memory with `TrySuspendAsync` (requires `IsVisible == false`, resumes automatically when visible, best effort) **[verified: CoreWebView2.TrySuspendAsync]**. Mitigations: create a tab's WebView on first activation, not at session restore; keep one pre-warmed spare WebView with `editor.html` loaded to hide creation latency; suspend hidden tabs after a delay. `folio-7aq.2` measures 20 open tabs; if memory is unacceptable, add hibernation (dispose the WebView of long-hidden tabs, rebuild from Core; costs undo history) in M8. ADR records this.

Tab tear-off (`folio-72m.10`): first try moving the existing WebView2 control to the target window; whether the WPF control survives being removed from one visual tree and added to another is **unverified**. Fallback: recreate the page in the target window from Core (buffer, cursor, selections, scroll, view mode); undo history is lost in that fallback and the task must say so in PROGRESS.md.

### 5.5 User-content environment details (M4, `folio-7kw.6`)

Scripts on by default with a per-document toggle and a global default (`CoreWebView2Settings.IsScriptEnabled`), external links to the system browser via `NavigationStarting`, popups and downloads cancelled, no bridge, no injected scripts, only the document folder mapped. Its tests must prove that `window.chrome.webview.postMessage` from a user page produces no host-side effect.

---

## 6. Bridge v1 protocol

### 6.1 Transport

- Page to host: `window.chrome.webview.postMessage(object)`; the object is JSON-converted and delivered in order for a given page. **[verified: WebMessageReceived remarks]** Host reads `args.WebMessageAsJson`.
- Host to page: `CoreWebView2.PostWebMessageAsJson(json)`; the page listens with `window.chrome.webview.addEventListener('message', e => ...)` and reads `e.data`. **[verified: "Interop of native and web code"]** Must be called on the UI thread **[verified: threading model]**; `WebViewHost` marshals.
- `CoreWebView2.WebMessageReceived` fires only for the **top-level document**, not iframes. **[verified]** App pages contain no iframes (CSP `frame-src 'none'`).
- No `AddHostObjectToScript` anywhere.

### 6.2 Envelope

```ts
// src/Folio.Web/src/protocol/envelope.ts (source of truth)
export type Kind = "request" | "response" | "event";

export interface Envelope<TType extends string = string, TPayload = unknown> {
  v: 1;                    // protocol major version
  id: string;              // unique per sender: "h-<n>" from host, "w-<n>" from page
  kind: Kind;
  type: TType;             // "domain.action", e.g. "doc.open"
  correlationId?: string;  // response only: the id of the request it answers
  payload?: TPayload;      // request params, response result, or event data
  error?: BridgeError;     // response only; when present, payload is absent
}

export interface BridgeError {
  code: "bad_request" | "unknown_type" | "version_mismatch" | "not_found" | "conflict"
      | "too_large" | "timeout" | "cancelled" | "forbidden" | "internal";
  message: string;         // for logs, not for end users
  retryable?: boolean;
  details?: Record<string, unknown>;
}
```

Rules:

- A response repeats the request's `type`; `correlationId` links them. Every request gets exactly one response (result or error). Default timeout 10 s, per-type overrides in the catalogue (for example `doc.flush` 5 s).
- Events are fire-and-forget; ordering within one direction of one page is preserved by WebView2.
- Unknown fields are ignored by both sides. Unknown request `type` gets `unknown_type`; unknown events are logged and dropped.
- Parse failures and schema violations are logged and answered with `bad_request` if an `id` and `kind: "request"` can be read; otherwise dropped.

### 6.3 Versioning and compatibility

- `v` is the major version. Additive changes (new optional fields, new message types, new error codes handled as `internal` by old receivers) do not bump it. Removing or renaming a field, changing a meaning, or making an optional field required bumps it.
- The host and the bundle ship together, so mismatches should only come from a broken install or a stale cache. Still: the page's first message is `bridge.hello` with `{protocolVersion, buildId}`; the host answers with its own and the initial app state. On a major mismatch the page shows a fixed error view and sends nothing else; a `buildId` mismatch is logged as a warning.
- Contract fixtures (section 6.8) are versioned with the schema; a breaking change must update them in the same commit.

### 6.4 Origin checks (both ends)

- **Host:** `WebViewHost` parses `args.Source` and accepts a message only if scheme is `https`, host equals `app.folio.invalid` (case-insensitive, no port, no trailing dot), and the sending `CoreWebView2` is one registered to a tab. Anything else is dropped with a security log entry and no reply. Core's `BridgeEndpoint` repeats the same check on the `sourceUri` string it receives (defense in depth, unit tested). The docs themselves say to always validate the source **[verified: WebView2 sample comment "Always validate that the origin of the message is what you expect"]**.
- **Page:** the bridge client starts only if `location.origin === "https://app.folio.invalid"` and `window.top === window`; it listens only on `window.chrome.webview` (never `window.onmessage`, so other frames or windows cannot inject). In the Playwright/Vitest harness a `TestTransport` replaces `WebView2Transport` explicitly; there is no fallback that silently enables a fake host in production.
- **User content never sees the bridge:** different environment, `IsWebMessageEnabled = false`, different site (section 5).

### 6.5 Size limits and chunking

- No documented per-message size limit was found for `PostWebMessageAsJson`/`postMessage`. Folio sets its own: **max 1 MiB of serialized JSON per message** (constant shared via the protocol package). **[intent: tune by measurement in folio-7aq.1]**
- Larger text (open, resync, big paste) uses a transfer: the carrying message holds `{kind: "chunked", transferId, totalLength, chunkCount, sha256}` instead of inline text, followed by `transfer.chunk` events `{transferId, index, data}` (512 Ki UTF-16 chars each). The receiver reassembles, checks length and SHA-256, then processes the carrying message. Missing chunks after a timeout fail the operation with `timeout`.
- Host-to-page alternative for very large documents: `CoreWebView2.PostSharedBufferToScript` delivers a shared-memory `ArrayBuffer` to the page (`sharedbufferreceived` event, `getBuffer()`, `chrome.webview.releaseBuffer`), recommended only for trusted pages. **[verified: PostSharedBufferToScript]** Not in v1; `folio-7aq.1` measures a 50 MB open with chunking and adopts shared buffers only if chunking misses the "no freeze" goal. There is no page-to-host equivalent, so the page-to-host direction always chunks.

### 6.6 Message catalogue

Direction: H = host, W = web page. Kind: Req (request/response) or Ev (event). Milestone is when the message must exist.

| Type | Dir | Kind | Payload (summary) -> result | When |
|---|---|---|---|---|
| `bridge.hello` | W->H | Req | `{protocolVersion, buildId, page:"editor"}` -> `{protocolVersion, buildId, theme, settings, forwardedShortcuts, locale}` | M1 |
| `doc.open` | H->W | Req | `{docId, displayName, languageId, newLineEol:"\n"|"\r\n", content: inline text or chunked ref, version, readOnly, viewState?}` -> `{}` | M1 |
| `transfer.chunk` | both | Ev | `{transferId, index, data}` | M1 |
| `doc.changed` | W->H | Ev | `{docId, baseVersion, version, altVersionId, changes:[{range:{startLine,startColumn,endLine,endColumn}, text}], origin:"user"|"undo"|"redo"|"host"}` (changes applied in array order) | M1 |
| `doc.flush` | H->W | Req | `{docId}` -> `{version, lfSha256, length}` (sends any pending debounced `doc.changed` first) | M1 |
| `doc.applyEdits` | H->W | Req | `{docId, baseVersion, edits:[range+text], reason:"reload"|"revert"|"eolChange"|"acceptHunk", highlight, keepScroll}` -> `{version}` or `conflict` | M1 (revert), M3 (reload) |
| `doc.getText` | H->W | Req | `{docId}` -> `{version, content}` (chunked if large) | M1 |
| `doc.saved` | H->W | Ev | `{docId, version, altVersionId}` | M1 |
| `doc.setOptions` | H->W | Ev | `{docId, languageId?, wordWrap?, minimap?, lineNumbers?, fontSize?, tabSize?, readOnly?}` | M1 |
| `view.state` | W->H | Ev | `{docId, cursor, selections, firstVisibleLine, scrollTop, zoom, viewMode}` (throttled; feeds status bar and session) | M1 |
| `view.reveal` | H->W | Ev | `{docId, line, column?}` (CLI `--line`, outline, error list) | M1 |
| `view.ready` | W->H | Ev | `{docId, surface:"editor"|"preview", seq}` | M1 |
| `theme.changed` | H->W | Ev | `{mode:"light"|"dark"|"highContrast", accent, reducedMotion}` | M1 |
| `settings.changed` | H->W | Ev | subset of settings the page uses | M1 |
| `command.invoke` | W->H | Ev | `{commandId, args?}` (app shortcuts pressed while the page has focus) | M1 |
| `log.write` | W->H | Ev | `{level, message, context?}` -> Folio log file | M1 |
| `error.report` | W->H | Ev | `{message, stack?, source}` for unhandled page errors | M1 |
| `view.setMode` | H->W | Ev | `{docId, mode:"raw"|"rendered"|"split"}` | M2 |
| `render.completed` | W->H | Ev | `{docId, seq, durationMs, blockErrors}` | M2 |
| `link.open` | W->H | Req | `{docId, href}` -> `{opened}` (host validates scheme) | M2 |
| `content.requestRemote` / `content.remoteAllowed` | W->H Req / H->W Ev | | user clicked "load remote content" / host confirms policy | M2 |
| `fs.readRelative` | W->H | Req | `{docId, path, as:"text"|"base64"}` -> `{data}`; denied outside the document folder | M2 |
| `clipboard.pasteImage` | W->H | Req | `{docId, mime, data(base64, chunked)}` -> `{relativePath}` (saves under `assets/`) | M2 |
| `theme.customCss` | H->W | Ev | `{css}` from the user styles folder | M2 |
| `diff.open` / `diff.close` | H->W | Req | `{docId, diskText}` -> `{}` | M3 |

Shortcut ownership: Core's settings schema owns keybindings; `bridge.hello` tells the page which key chords to forward as `command.invoke` instead of handling them in Monaco. This keeps keybindings in one place and works the same in a WinUI shell.

### 6.7 Page-side structure

`src/Folio.Web/src/bridge/`: `transport.ts` (`WebView2Transport`, `TestTransport`), `client.ts` (envelope creation, id counter, pending-request map with timeouts, chunk reassembly, typed `request<T>()`/`on<T>()` helpers generated from the protocol map), `guards.ts` (origin and top-window checks).

### 6.8 Source of truth and C# generation

Decision **(ADR)**: TypeScript protocol types are the source. A pinned schema extractor produces a committed JSON Schema; a small in-repo C# generator turns that schema into committed C# records. Round-trip contract tests guard both ends.

```
src/Folio.Web/src/protocol/*.ts                  hand-written: Envelope, BridgeError, one interface per payload/result,
                                                 and a ProtocolMap { "doc.open": {kind, payload, result} ... }
  -> pnpm gen:bridge  (ts-json-schema-generator 2.10.0, MIT, devDependency, pinned)
src/Folio.Web/protocol/bridge.schema.json        committed
  -> dotnet run --project tools/Folio.BridgeGen
src/Folio.Core/Bridge/Generated/*.g.cs           committed: sealed records, string-literal unions as enums with
                                                 JSON string converters, MessageTypes registry, System.Text.Json
                                                 source-generated serializer context
```

Authoring rules for `protocol/*.ts`, so the schema stays in the subset BridgeGen supports: plain interfaces, string-literal unions for enums, arrays, optional properties, `Record<string, unknown>` only for `details`, no generics in payloads, no intersections, integers declared with a named alias `type Int = number` (BridgeGen maps the `Int` definition to `long`, plain `number` to `double`). BridgeGen fails with a clear error on any construct outside the subset rather than guessing.

Why this and not the alternatives:

- **quicktype** (Apache-2.0) can read TypeScript and emit C#, but its general-purpose output for unions and enums is harder to review and to keep stable across versions. **NJsonSchema** (MIT) is the fallback if BridgeGen grows past roughly 500 lines.
- **Hand-mirrored records** drift silently; generation over a deliberately small subset is cheap.

Guards:

1. CI regenerates schema and C# and fails on `git diff --exit-code`.
2. `tests/bridge-contract/*.json`: golden envelopes per message type (including CRLF text, astral-plane characters, chunk refs, errors). Vitest validates each against `bridge.schema.json` (Ajv, MIT, dev only) and type-checks constructors; xUnit deserializes each into the generated records, re-serializes, and compares JSON semantically.
3. `graphify affected` on any protocol type before dispatching work that changes it (EXECUTION_PLAN section 2).

---

## 7. Threading and async

| Context | Runs | Rules |
|---|---|---|
| WPF UI thread | windows, ViewModels, all WebView2 calls and events | WebView2 must be created and called on its UI thread; all its callbacks arrive there. **[verified: threading model]** Never block it (`.Result`, `.Wait()`, synchronous file I/O): WebView2 completions need the message pump. **[verified]** Never show a modal dialog from inside a WebView2 event handler; post it to the dispatcher. **[verified: reentrancy section]** Use `using (args.GetDeferral())` for async work inside WebView2 events. **[verified]** |
| Core services | threadpool, async | Thread-safe, no UI types. Each document has a single serialized work queue (`Channel` or `SemaphoreSlim`) for edits, saves, reloads and probes, so buffer mutations never race |
| File monitor | `FileSystemWatcher` callbacks (threadpool) | Callbacks only enqueue into a `Channel`; coalescing, probing and hashing run on a dedicated consumer task |
| Search, hashing, LaTeX compile, export | threadpool / external process | Take a `CancellationToken`; "latest wins" operations (compile, auto-reload, search-as-you-type) cancel the previous run through a per-document `CancellationTokenSource` |
| Web page | browser main thread + Monaco workers | Monaco workers are created through Vite's `?worker` imports and `MonacoEnvironment.getWorker` (not `getWorkerUrl`). **[verified: Monaco docs/integrate-esm.md]** Virtual-host mapping covers dedicated worker scripts. **[verified]** Markdown parsing may move to a worker in M2 |

Core events reach ViewModels on background threads; ViewModels marshal with `IUiDispatcher`. Bridge flow: `WebMessageReceived` (UI thread) -> parse and validate (cheap, inline) -> route to the per-document queue -> response posted back through `WebViewHost`, which marshals to the UI thread before `PostWebMessageAsJson`.

Cancellation and shutdown: app exit cancels a root token, waits briefly for document queues to drain, writes hot-exit snapshots, closes WebView2 controllers, then exits. Hot-exit writes never wait on a WebView (Core already has the text). `SessionStore.Update` only records an immutable snapshot and arms a timer; encoding, hashing and file writes run on the thread pool, one write at a time (section 8.1).

---

## 8. Persistence locations

Core's `AppPaths` service is the only code that knows these paths. All roots can be redirected for tests with `--data-dir <path>` or `FOLIO_DATA_DIR` (both roots then live under that folder as `roaming/` and `local/`); FlaUI tests and Folio.Snap always use this so they never touch the user's real data.

| Data | Location | Why |
|---|---|---|
| `settings.json` (Core schema, live reload on external edit) | `%APPDATA%\Folio\settings.json` | User preferences; roaming is Velopack's recommended place for settings that must survive updates and uninstall **[verified: Velopack "Preserving Files & Settings"]** |
| Custom CSS for rendered view | `%APPDATA%\Folio\styles\*.css` | "Settings folder" from SPEC 4.1; sent to pages via the bridge, never mapped as a host |
| Session (windows, tabs, view modes, scroll) | `%LOCALAPPDATA%\Folio\State\session.json` | Machine-specific paths and window geometry |
| Recent files and folders | `%LOCALAPPDATA%\Folio\State\recent.json` | Machine-specific paths |
| Hot-exit buffers | `%LOCALAPPDATA%\Folio\HotExit\<sha256>.fhx`, one self-describing, content-addressed file per dirty tab (ADR 0080) | Unsaved work: must survive restarts, updates and crashes; can be large, so not roaming. Written with `AtomicFile`, never rewritten in place, debounced about 1 s after the last update and on shutdown **[implemented: `Folio.Core.Session`, folio-72m.4]** |
| Logs and crash reports | `%LOCALAPPDATA%\Folio\Logs\`, `%LOCALAPPDATA%\Folio\Crash\` | Rolling files (SPEC 5.10) |
| WebView2 user data folders | `%LOCALAPPDATA%\Folio\Cache\WebView2\App`, `...\UserContent` | Regenerable cache |
| Tectonic binary (if downloaded) and its package cache (post-1.0, ADR 0200; not created in 1.0) | `%LOCALAPPDATA%\Folio\Cache\Tectonic\` | Regenerable; ADR "Tectonic bundle vs pinned download" decides the binary part |
| Installed app (Velopack) | `%LOCALAPPDATA%\<packId>\` with `current\` | Velopack replaces `current\` on update and deletes the whole `%LOCALAPPDATA%\{packId}` folder on uninstall **[verified: Velopack docs, "Uninstalling", "How updates work"]** |

Consequence of the Velopack fact: if the packId were `Folio`, the install root would be `%LOCALAPPDATA%\Folio` and an uninstall would delete hot-exit buffers along with the app. So the **packId must not be `Folio`**; this file proposes `FolioApp` (install at `%LOCALAPPDATA%\FolioApp`). Velopack's uninstall hook (`--veloapp-uninstall` / `OnBeforeUninstallFastCallback`) deletes `%LOCALAPPDATA%\Folio\Cache` only. **[intent: confirm in folio-4x5.1]** Dev builds use the same data paths as installed builds.

### 8.1 Session restore and hot exit (`Folio.Core.Session`, ADR 0080 to 0082)

**[implemented: folio-72m.4; shell wiring is a later task]**

- **Model.** `session.json` (schema 1) holds windows in creation order with placement (DIPs plus the monitor's work area, fitted to the current monitors with `WindowPlacement.FitTo`, ADR 0081), the active window, ordered tabs and the active tab. A tab has an id, a path or untitled number, the view mode string, view state (caret, first visible line, bounded opaque blobs such as Monaco's view state), the last known `DiskState`, and a reference to its hot-exit buffer when it was dirty.
- **Buffers.** One `<sha256>.fhx` file per dirty tab: header JSON (encoding, BOM, new-line ending, read-only reason, disk state, sizes) + decoded text + the split CR/LF offsets, so restore rebuilds the identical `TextDocument` and a save after restore writes the same bytes it would have before (SPEC 5.3).
- **Crash safety.** Buffers are written first, then `session.json` is replaced atomically, then unreferenced buffers are deleted. A crash at any step leaves the previous session and its buffers intact; buffers newer than the session are offered back as `RecoveredBuffers`.
- **Restore.** `RestoreAsync` never throws for file problems; per tab it returns `Clean`, `DirtyRestored` (with `DiskChange`: unchanged, changed, missing, unknown), `Missing` or `BufferUnavailable`. No buffer that exists at restore is deleted before `CompleteRestore()`.
- **Setting.** With `hotExit` off, files and view state are still restored, no buffers are written, and existing buffers live until the next clean exit (ADR 0082). Tabs whose text is not protected (setting off, size limits, write failure) are listed in `UnprotectedTabIds` so the shell prompts for them on exit.
- **Threading.** `Update` and `HotExitEnabled` never block; writes are serialized on the thread pool; `WriteCompleted` is raised off the UI thread.

---

## 9. Single instance, named pipe IPC, CLI (SPEC 5.9)

Components (built in folio-72m.5): `Folio.Core.CommandLine.CommandLineParser` (parse and validate, pure; ADR 0040), `Folio.Core.Ipc.InstanceIdentity`, `SingleInstance` (mutex election + pipe), `InstanceServer` / `InstanceClient` (framed JSON protocol, `IpcProtocol`), App startup glue (WPF, folio-72m.8), the shell's `OpenRequestHandler` (ViewModels/WPF).

- **CLI:** `folio [options] [--] [paths...]` with `--new-window`, `--line N` (applies to the next path, or to the only path when placed last), `--wait`, `--help`, `--version`. Hidden: `--data-dir <path>`, `--automation` (section 10; added by folio-72m.12). Exit codes 0 success, 2 usage, 3 no instance reachable, 4 rejected, 5 `--wait` aborted (ADR 0040). The client resolves relative paths against its own working directory and also sends that directory; the primary re-resolves any relative path against it, never against its own.
- **Identity:** `id = hash(user SID + data-dir root + elevation + session id)` (ADR 0027, 0042). Mutex `Folio.<id>` created with `NamedWaitHandleOptions { CurrentUserOnly, CurrentSessionOnly }`, pipe `Folio.<id>`. Including the data dir keeps test instances away from the user's running Folio; including elevation keeps an elevated and a standard Folio of the same user apart (the pipe server also refuses a client of another elevation, see below); the session keeps two logons of the same user apart (pipe names are machine-wide).
- **Startup race (ADR 0041):** try to take the mutex without waiting (a dedicated thread owns it). Winner: start the pipe server with `FirstPipeInstance | Asynchronous` and become the primary. Pipe security (`Core.Ipc.CurrentUserPipe`, ADR 0041 amendment, folio-72m.33): owner and the only allowed user are the token's user SID; clients check owner and DACL against that SID, and that the process serving the pipe instance (`GetNamedPipeServerProcessId`, then its token) runs as that SID at their own elevation (folio-6rf; anything unreadable fails closed, exit 3), before sending anything; the server identifies each client from its token (identification-level impersonation) after its first message and drops it unless user SID and elevation match its own. `PipeOptions.CurrentUserOnly` is not used because it keys both sides on the token's default owner, which differs between processes of the same user and elevation (e.g. elevated vs started from Git's MSYS2 `sh.exe`). Loser: connect for up to 1 s, else retry the election, until 10 s (exit 3). The kernel decides the race; a crashed primary's mutex is abandoned and taken over. **[verified by tests: 12 in-process and 6 real processes give exactly one primary; FirstPipeInstance throws when the pipe exists]**
- **Protocol (ADR 0041):** 4-byte little-endian length + UTF-8 JSON (max 1 MiB), envelope `{v, type, payload}`. `hello {minVersion, maxVersion, clientProcessId}` -> `welcome {version, serverProcessId, capabilities}`; `open {workingDirectory, targets[{path, line?}], newWindow, wait}` -> `opened {requestId}`; with `wait` later `completed {requestId}`; `error {code, message}` at any point. New request types (the Snap commands) are new `type` values announced in `capabilities`; unknown types get `error unknownType`. Core-only, separate from the bridge schema.
- **Foreground:** the shell calls `AllowSetForegroundWindow` for `InstanceClient.ServerProcessId` before forwarding, so the primary can bring its window forward. **[built, folio-72m.8; not verified against the foreground lock by a test]**
- **Shell glue (folio-72m.8, ADR 0070):** `Program.Main` (own `StartupObject`) parses the CLI before any WPF object or app data exists and writes help and errors to the parent console, then `AppPaths` -> logging -> `SingleInstance`; a secondary forwards and exits with the forwarded code. `PrimaryShell` builds settings, recents, the seams and `AppViewModel`, queues open requests onto the UI thread (accepted = queued), and `WaitTracker` completes `--wait` requests when none of their tabs is open. A first launch with `--wait` is released only when the process exits (folio-72m.18).
- **Routing:** the primary's handler opens paths as tabs in the most recently active window (or a new window with `--new-window`), reveals `--line`, and for `--wait` calls `OpenRequest.Completion.Complete()` when the tabs it opened for that request are closed; the waiting client then exits 0. `OpenRequest.ClientDisconnected` tells the shell a waiting client went away.

---

## 10. Testing strategy

| Layer | Framework | What is tested |
|---|---|---|
| Core | xUnit | Encoding/BOM/EOL detection and round-trip on every fixture variant, buffer edits by line/column, save path (temp + replace, self-save suppression), change monitor and state machine with an injected clock and fake file system (atomic saves, bursts, overflow, deletes, renames), settings schema and live reload, session and hot exit (including torn writes), CLI parsing, IPC framing and race, bridge codec, origin validator, AppPaths redirection |
| ViewModels | xUnit with fake seams | Commands, close prompts (batched), banners per state, tab moves between windows, BridgeSession routing (scripted message sequences, conflict and resync paths) |
| Architecture | xUnit | Reference rules (section 1.2) |
| Bridge contract | xUnit + Vitest | Golden envelopes (section 6.8) |
| Web units | Vitest | Markdown module in `node` env (parse, positions, toHast, serialize fidelity and splice), bridge client (timeouts, chunking, origin guard), render-complete tracker, scroll-sync mapping |
| Web rendering | Playwright (Chromium) against the built bundle served by a local static server, `TestTransport` as the host | Snapshot per fixture, light and dark, waits on the render-complete DOM marker, never on sleeps |
| Shell | FlaUI | At least one smoke test per user-facing feature; launched with `--data-dir <temp>` and fixture copies |
| Visual | Folio.Snap | Screenshots per milestone, inspected by eye, stored in `docs/screenshots/mN/` |

### 10.1 Render-complete signal

One signal, two consumers:

- **In the page:** every render or editor load gets a `seq`. A tracker counts outstanding async work for that `seq` (Monaco model set and first layout; Markdown render; each Mermaid/Vega/KaTeX/Shiki/Leaflet block settling to success or inline error; `img` load/error; `document.fonts.ready`). When the count reaches zero for the newest `seq`, the page sets `document.documentElement.dataset.folioRenderSeq = seq` and `dataset.folioRenderState = "complete"` and sends `view.ready` (M1, editor) or `render.completed` (M2, preview). A superseded `seq` never reports complete.
- **Playwright** waits for the `data-folio-render-state="complete"` attribute with the expected `seq`.
- **Folio.Snap** starts Folio with `--automation --data-dir <temp>`. In that mode the primary's pipe accepts automation commands: `openFixture {path, viewMode, theme, windowSize}` and `waitRendered {docId, timeoutMs}`; the latter answers when the host has received `view.ready`/`render.completed` for the current `seq` of every visible surface. Snap then captures the window. The app also mirrors render state into a UI Automation property on the status bar's render-status element, so FlaUI tests can wait on it without the pipe. **[intent]**

---

## 11. Open decisions -> ADRs

Each item below is a judgment call made in this file. `folio-53h.5` records them as ADRs with status "Accepted (revisit)" unless noted.

1. **Buffer ownership:** Core holds the authoritative document; the Monaco model is the single in-page linearization point; host edits go through `doc.applyEdits` with `baseVersion` and `conflict`.
2. **Edit protocol in line/column (UTF-16) ranges** with per-line terminators in Core; dominant EOL for new lines; LF-normalized hash check before every save.
3. **Undecodable or non-round-trippable files open read-only** (open-time re-encode check).
4. **Virtual host names:** `app.folio.invalid`, `doc-<hash>.folio.invalid` (DenyCors), `<hash>.folio-user.invalid` (Deny).
5. **Per-tab WebView2, lazily created, one pre-warmed spare, suspend hidden tabs;** hibernation only if measurement demands it.
6. **Tab tear-off:** try reparenting the WebView2 control; fallback recreate from Core state, losing undo history.
7. **Separate user data folder (not a profile) for user content,** as SPEC 5.6 requires.
8. **Remote content in user HTML:** blocked by default with the same one-click bar as Markdown (SPEC is silent; agent HTML often uses CDNs, so revisit after use).
9. **Vega relative data through `fs.readRelative`** instead of `Allow` CORS on the document host.
10. **Bridge codegen:** TS types -> ts-json-schema-generator -> in-repo `Folio.BridgeGen` -> committed C# records; CI diff check; golden contract fixtures.
11. **Message size cap 1 MiB with chunked transfers;** shared buffers only if measurement requires.
12. **Keyboard shortcuts:** Core owns keybindings; the page forwards app chords via `command.invoke`.
13. **Persistence split:** settings and styles roaming; session, recent, hot exit, logs, caches local; `--data-dir`/`FOLIO_DATA_DIR` override.
14. **Velopack packId not `Folio`** (proposed `FolioApp`) so uninstall cannot delete `%LOCALAPPDATA%\Folio`; uninstall hook clears only `Cache`.
15. **Single-instance identity includes data dir and elevation.**
16. **Folio.Snap automation channel** on the instance pipe behind `--automation`, plus a UIA render-status property.
17. **Architecture enforcement** by `net10.0` targets plus a reflection test (no third-party architecture library). The graphify path check was dropped as a gate in M0 (it cannot prove absence; see 1.2).
18. **Markdown module isolation** enforced by ESLint `no-restricted-imports` and node-environment tests; WYSIWYG edits splice serialized blocks by source position.
19. **Save replace strategy** (temp + `File.Replace` vs in-place) left to `folio-72m.1`.
20. **Markdown parse on main thread vs worker** left to `folio-7aq.4` by measurement.
21. **Bridge, WebView2 hosting and Monaco moved into M1** (owner decision q2, 2026-12-09): status **Accepted**, not "revisit".
