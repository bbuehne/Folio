# Folio architecture

Status: design baseline written in M0 (Beads `folio-53h.4`, 2026-12-09); reconciled with what M1 built at Gate M1 (Beads `folio-72m.16`, 2026-12-10). Keep it current: when an implementation task changes a decision here, update this file in the same commit and record the change in an ADR under `docs/decisions/`.

This file tells an agent with no conversation history how Folio is put together and why. `SPEC.md` is the product spec; this file is the "how". Where the two disagree, `SPEC.md` wins and this file is wrong.

**Owner decision q2 (2026-12-09):** the message bridge, WebView2 hosting and the Monaco raw editor moved from M2 into M1. M1 already edits through Monaco. There is no native WPF text editor at any point.

**How to read the verification marks**

- **[verified]**: checked against current official docs while writing this file (source named). Still pin versions and re-check if you upgrade.
- **[implemented]**: built in M1 and covered by the named test or ADR. A marker that was **[intent]** and has been confirmed is removed or turned into this one.
- **[intent]**: a design decision or an assumption about a library that has not been tested yet. The implementing task must confirm it with a test and fix this file if it is wrong. After Gate M1 every remaining **[intent]** is in an area a later milestone (or the Phase 2 port) builds.
- **Not built (Mn)**: described here as design; the named milestone builds it.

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
| `Folio.Core` | class library, `net10.0` | Document model and text buffer, encoding/EOL detection, exact-preservation I/O, file change monitor and per-document state machine, self-save suppression, settings schema and store, session and hot exit store, recent files, workspace and search, export orchestration, LaTeX compile service (`Folio.Core.Latex`, section 4.7, ADR 0013, 0202), local history store (`Folio.Core.History`, section 8, ADR 0833), single-instance IPC and CLI parsing, bridge envelope codec and generated bridge records, `AppPaths` | BCL only, plus vetted permissive NuGet packages. Never WPF, WinUI, WebView2 |
| `Folio.ViewModels` | class library, `net10.0` | Window, tab, command, banner, status bar, settings view models; per-tab `BridgeSession` that routes bridge messages to Core and commands; the shell seam interfaces (section 2) | `Folio.Core` only |
| `Folio.App.Wpf` | WPF exe, `net10.0-windows` | XAML views, `App` startup, WebView2 hosting (`EditorWebView`, `AppWebEnvironment`, `WebViewBridgeTransport`, request blocking), implementations of the seam interfaces, jump lists, DPI and theme plumbing, tab drag/tear-off visuals | `Folio.ViewModels`, `Folio.Core`, WPF, `Microsoft.Web.WebView2` |
| `Folio.Web` | TypeScript, Vite, pnpm | Editor page (Monaco raw editor, rendered preview, split view, diff view, outline), the isolated Markdown module, renderers, the TS bridge client and the protocol types (source of truth) | npm packages under the license rule |
| `Folio.App.Maui` (M9, ADR 0850) | Mac app, .NET MAUI, `net10.0-maccatalyst`, not in `Folio.slnx` | The Mac shell: windows, menus, file panels, `WKWebView` hosting. Built as in `BUILDING_MAC.md` | `Folio.ViewModels` |
| `Folio.PreviewHandler` (M7, ADR 0736) | WinExe, COM local server, `net10.0-windows` | Explorer preview pane for `.md`/`.markdown` (section 8.4) | `Folio.Core`, the WebView2 Core API, the `explorer-preview` page of `Folio.Web`. Never `Folio.App.Wpf`, `Folio.ViewModels`, WPF, WinForms or Velopack |
| `tools/Folio.Snap` | console, `net10.0` | Screenshot harness (SPEC 8.2; ADR 0110 to 0113) | `Folio.Core` only (pipe client, instance identity). It talks to the app through the CLI and the `--automation` pipe commands; it does not use FlaUI or UI Automation (the captures are made inside the app by `PrintWindow`, ADR 0111) |
| `tools/Folio.BridgeGen` | console, `net10.0` | Generates C# bridge records from the JSON Schema (section 6.8) | BCL only |

Why `Folio.ViewModels` targets `net10.0` and not `net10.0-windows`: with a plain `net10.0` target, WPF assemblies (`PresentationFramework`, `WindowsBase`) cannot be referenced at all, so the compiler enforces the boundary before any test runs. **[implemented: both projects target `net10.0`; `tests/Folio.Architecture.Tests` `ReferenceRulesTests`, ADR 0029]**

### 1.1 Folder layout

Root config files (`global.json`, `Directory.Build.props`, `Directory.Packages.props` if central package management is used, `.editorconfig`, `.gitattributes`, solution file) are created by `folio-53h.1`/`folio-53h.2`; treat those files as authoritative for names.

```
/                         root config, solution, SPEC.md, CLAUDE.md, AGENTS.md
src/
  Folio.Core/             Bridge/Generated/*.g.cs is generated, committed, never hand-edited
  Folio.ViewModels/
  Folio.App.Wpf/
  Folio.Web/              package.json, vite.config.ts, src/ (bridge/, editor/, host/ built in M1; views/ has the view-mode layout since folio-7aq.13 (ADR 0170); markdown/ built in M2 by folio-7aq.4; render/ holds only a README until later M2 tasks), tests/unit (Vitest), tests/e2e (Playwright)
  Folio.PreviewHandler/   Explorer preview pane COM local server (M7, folio-4x5.4)
tests/
  Folio.Core.Tests/       xUnit
  Folio.ViewModels.Tests/ xUnit, fake seams
  Folio.Architecture.Tests/  reference rules (section 1.2)
  Folio.App.Wpf.Tests/    xUnit, in-process: real WebView2 and WPF controls on an STA thread (section 10)
  Folio.UiTests/          FlaUI smoke tests against the real Folio.exe, with the foreground guard (section 10)
  Folio.PreviewHandler.Tests/ the preview handler exe driven through COM from an off-screen test pane (section 8.4)
  Folio.Core.IpcTestHost/ helper exe for the real-process single-instance tests
  bridge-contract/        golden bridge envelopes shared by xUnit and Vitest (section 6.8)
tools/
  Folio.Snap/             m1.snap.json is the M1 gate manifest
  Folio.BridgeGen/
  agent-sim/              agent save-pattern simulator (folio-53h.8), Node tests
  largefile/              large-file generator (folio-53h.8), Node tests
fixtures/                 read-only corpus (SPEC 8.3). Tests copy fixtures to a temp dir before touching them
docs/
  ARCHITECTURE.md  EXECUTION_PLAN.md  PROGRESS.md
  decisions/              ADRs, NNNN-title.md
  screenshots/mN/
```

Web build output: `src/Folio.Web/dist/` is copied into the app output as `web/` next to `Folio.exe`, and that folder is what the app virtual host maps (section 5). The wiring is `src/Folio.App.Wpf/build/FolioWeb.targets` (stamped, incremental `pnpm install` and `pnpm build`; `dist` files that disappear are deleted from `web/`; the build fails rather than produce an app without `web/`) and `FolioBuildId.targets` (one build id stamped into the exe and the bundle, ADR 0133). **[implemented: folio-53h.13, folio-72m.22; the Web output tests in `tests/Folio.UiTests/WebOutputTests.cs`]**

### 1.2 How the reference rules are enforced

1. **Compile time:** Core and ViewModels target `net10.0`, so WPF types do not resolve there.
2. **Architecture test** (`tests/Folio.Architecture.Tests`, plain reflection, no third-party library): loads each Folio assembly and checks `GetReferencedAssemblies()`:
   - `Folio.Core` references no `Folio.*` assembly and none of `PresentationFramework`, `PresentationCore`, `WindowsBase`, `System.Xaml`, `Microsoft.Web.WebView2.*`, `Microsoft.WindowsAppSDK*`, `Velopack*` (the updater lives in the shell only, ADR 0700).
   - `Folio.ViewModels` references `Folio.Core` and nothing from the same deny list.
   - `Folio.PreviewHandler` references no `Folio*` assembly other than `Folio.Core`, and none of `PresentationFramework`, `PresentationCore`, `WindowsBase`, `System.Xaml`, `System.Windows.Forms*`, `Microsoft.Web.WebView2.Wpf`/`.WinForms`, `Microsoft.WindowsAppSDK*`, `Velopack*`. **[implemented, folio-4x5.4]** The compiler omits references to assemblies whose types are never used, so the test asserts the allowed set only, not "references `Folio.Core`" (`ReferenceRulesTests`).
3. **Graphify** (EXECUTION_PLAN section 2): a `graphify path` query was evaluated in M0 and is not a reliable layering gate: in M0 the graph has no `System.Windows` node and `Folio.Core` matches ambiguously, so "no path" proves nothing. The architecture test is the authoritative check; the graphify path query is only a manual aid.
4. **Web isolation:** an ESLint `no-restricted-imports` override on `src/Folio.Web/src/markdown/**` forbids imports of `monaco-editor`, `../bridge`, `../render`, `../views`, and the Vitest suite for that folder runs in the `node` environment (no DOM). If the module ever needs the DOM, those tests fail.

---

## 2. WinUI 3 portability

Rule: anything that would be rewritten for a WinUI 3 shell lives only in `Folio.App.Wpf`. ViewModels and Core talk to the shell through interfaces defined in `Folio.ViewModels` (shell services) or `Folio.Core` (when Core itself needs them).

| Seam (interface) | Defined in | Purpose | WPF implementation |
|---|---|---|---|
| `IUiDispatcher` | ViewModels | `Post`, `InvokeAsync`, `CheckAccess` for marshalling Core events to the UI thread | `Services/WpfUiDispatcher` wraps `Dispatcher` (built, folio-72m.8) |
| `IDialogService` | ViewModels | message boxes, the batched "Save / Don't save / Cancel" prompt, open/save file pickers, folder picker, confirmations | `Services/DialogService`: `ShellDialog` for prompts and confirmations, `OpenFileDialog`/`SaveFileDialog`, `MessageBox` for errors (built; folder picker later) |
| `IClipboard` | ViewModels | text (M1), HTML clipboard format (copy rendered selection), image read for paste-image (built, ADR 0244) | `Services/WpfClipboard` over `System.Windows.Clipboard`: text and PNG image read (built); HTML format not yet |
| `IThemeService` | ViewModels | current `ThemeSnapshot` (light/dark/high contrast, accent color, reduced motion) and a change event | `Services/ThemeService`: settings override, else HKCU `AppsUseLightTheme` (read only); `SystemEvents.UserPreferenceChanged`; applies `Application.ThemeMode` (Fluent, ADR 0071). Exposes a `ThemeVariant` today, not the full snapshot (built) |
| `IWindowManager` | ViewModels | create/activate/close windows, move a tab to a window, merge windows, window bounds for session | `Services/WindowManager` maps each `WindowViewModel` to a `MainWindow`; `TabMoved` tells the source window's `WindowEditorHost` to release the tab's editor (drained first, ADR 0141) so the target window recreates it (built, folio-72m.10, ADR 0130, 0140) |
| `IShellIntegration` | ViewModels | reveal in Explorer, open with default app, delete to Recycle Bin, open URL in system browser, jump list update, foreground activation | **Not built as one interface (M5/M7).** In M1 the shell-only pieces are separate: `ShellActivation` (foreground, ADR 0114), and the jump list through `IJumpListSink` in App.Wpf (`JumpListService`, `WpfJumpListSink`, ADR 0184) |
| `IWebSurfaceFactory` / `IWebSurface` | ViewModels | create the per-tab web surface, navigate, post a message, receive messages (with source URI), print to PDF, capture | **Not built as interfaces.** ViewModels never see a web control: `BridgeSession` (`Folio.ViewModels/Editor`) talks to the page through `IBridgeTransport` (next row), and `EditorHostService` / `WindowEditorHost` / `EditorWebView` (App.Wpf `WebHost/`) own the WebView2 controls. Print and capture (M6) will need a seam |
| `IBridgeTransport` (planned name `IBridgeChannel`) | Core | raw string transport the `BridgeEndpoint` sends through; the host feeds received messages to `BridgeEndpoint.ReceiveAsync(sourceUri, json)` | `WebViewBridgeTransport` (App.Wpf), which posts on the WebView2 thread without the dispatcher lock (ADR 0134, 0135) |
| `ISessionPersistence`, `ISettingsPresenter`, `ICommandPalettePresenter` | ViewModels | session store behind the view models (ADR 0100 to 0103), the Settings window (ADR 0161; pages, search, Changed filter and reset from the `SettingsCatalog` table, ADR 0808), the command palette window (ADR 0165) | `SessionStorePersistence` (ViewModels, over Core), `Settings/` and `CommandPalette/` windows in App.Wpf |

Things that are allowed only in `Folio.App.Wpf`: XAML, `System.Windows.*`, `Microsoft.Web.WebView2.Wpf`/`.Core`, Win32 interop for windows/jump lists/DPI, tab drag adorners and hit testing, WPF converters and styles. ViewModels expose plain properties, `ICommand`s and events; no `Visibility`, `Brush` or `DependencyObject` types.

Porting estimate this buys: a WinUI 3 shell re-implements the views and the seam implementations; Core, ViewModels, Folio.Web, the bridge protocol and all non-UI tests carry over unchanged. WebView2 has a WinUI 3 control with the same `CoreWebView2` core API, so the `EditorWebView` and `AppWebEnvironment` logic should port largely by copy. **[intent: no WinUI 3 port exists yet (Phase 2)]**

---

## 3. WYSIWYG readiness

### 3.1 The isolated Markdown module (`Folio.Web/src/markdown/`)

Pure functions, no DOM, no Monaco, no bridge (enforced, section 1.2). **[implemented: folio-7aq.4; `src/markdown/index.ts`, tests in `tests/unit/markdown/`]**

```ts
parse(source: string): { tree: Root, frontMatter: FrontMatter | null, headings: HeadingInfo[] }
    // mdast with position {start,end:{line,column,offset}} on every node (offsets: UTF-16 units of the exact input)
    // frontMatter: {raw, data (YAML 1.2 core schema), error, position}; headings: {depth, text, slug, position, node}
toHast(tree: Root, options?: RenderOptions): HastRoot
    // block elements carry data-source-start/-end (lines) and data-source-offset-start/-end (offsets)
    // options: rawHtml 'drop' (default) | 'keep' (unsanitized), idPrefix ('user-content-'), sourcePositions, hastTransforms
hastToHtml(tree: HastRoot, {rawHtml}?): string; renderToHtml(source, options?): string
serialize(tree: Root, options?): string          // remark-stringify with the same extensions; per changed block only
markdownExtensions: gfm (singleTilde off), frontmatter, math (syntax only), definition-list, sub-sup, mark, abbr
```

Plugin choices: ADR 0210. Sub/sup, `==mark==` and abbreviation syntax (and why `~x~` is subscript, not strikethrough): ADR 0211. GitHub alerts, emoji shortcodes (gemoji) and abbreviation expansion happen only in `toHast`, so the mdast keeps the source text and `serialize` writes it back. Heading ids are `idPrefix + slug` (github-slugger, unique per document).

The renderer (`src/render/`) turns hast into DOM, sanitizes with DOMPurify, and runs the async blocks (KaTeX, Mermaid, Vega, Shiki, maps). **The sanitizer seam (ADR 0212):** the module drops raw HTML unless the caller passes `rawHtml: 'keep'`, whose output is unsanitized by contract; `hastTransforms` run last on the finished hast for URL rewriting and filtering (folio-7aq.5). The module does no URL filtering itself. Scroll sync and task write-back use the `data-source-*` attributes. The live preview runs `parse` + `toHast` in a dedicated Web Worker (ADR 0213, measured: 152 KB fixture parses in 216-361 ms, a 4 KB one in about 12 ms). **[implemented, folio-7aq.14]** `src/render/` holds the live preview: `renderWorker.ts` (the worker: parse, toHast with raw HTML kept, then the sanitizer stage `sanitize.ts` (ADR 0230), then keyed top-level blocks as a structured-clone light tree, `blocks.ts`), `patch.ts` (DOM built with `createElement`/`setAttribute` only, never `innerHTML`; keyed block patching that keeps untouched blocks), `preview.ts` (`LivePreview`: renders only while the pane is shown, one render in flight with edits coalesced, stale results dropped, notices for non-Markdown files and above the size threshold, scroll preservation, links never navigate), `scrollMap.ts` and `scrollSync.ts` (Split-mode scroll sync). ADR 0214 (pipeline, patching, measured latency: kitchen-sink.md p50 about 30 ms keystroke to frame, long-document.md p50 about 133 ms), 0216 (interim link and image policy, superseded), 0217 (scroll). **[implemented, folio-7aq.5]** Sanitization: `hast-util-raw` + `hast-util-sanitize` with Folio's schema in the worker, then the page builds each new block in an inert document and runs DOMPurify on it in place before adopting it; `patch.ts` keeps its checks (ADR 0230). `style` is filtered and the preview's painting contained (ADR 0231); links go to the host as `link.open` (ADR 0232); relative images come from the document folder served by the host (ADR 0233); remote images wait for the per-document bar or the setting (ADR 0234). **Async blocks [implemented for math and code, folio-7aq.6, folio-7aq.10]:** the seam of ADR 0260: the worker renders KaTeX math (`math.ts`, ADR 0262; Pandoc dollar rules in the Markdown module, ADR 0261) and Shiki code (`highlight.ts`, ADR 0264, 0265) itself in `asyncBlocks.ts`, cached by content, and marks each result's root `data-folio-block="<kind>"`; the subtree is a scope checked against that kind's allowlist (`blockPolicy.ts`) in the worker, in `patch.ts` and by a separate scoped DOMPurify pass (`purify.ts`); the general allowlist is unchanged. On the page, `AsyncBlockHost` (`asyncBlockHost.ts`) runs each kind's page renderer once per new block (math: wait for the KaTeX fonts, ADR 0263; code: copy button and line-number toggle, ADR 0266), marks `data-folio-block-state`, turns failures and 10 s timeouts into inline error boxes, and `LivePreview` holds `render.completed` back until the blocks settled, adding their errors to `blockErrors`. **Mermaid [implemented, folio-7aq.7]:** the worker leaves a `mermaid` scope root holding the fence source; the page renderer `MermaidBlocks` (`mermaid.ts`) loads Mermaid 12.4.1 on the first diagram, renders one diagram at a time off-screen with a fixed strict configuration (ADR 0290), filters what the document may configure (`mermaidConfig.ts`, ADR 0292), rebuilds the SVG with the mermaid scope allowlist (`mermaidPolicy.ts`, `mermaidSvg.ts`: prefixed ids, same-diagram references, a rule-by-rule `<style>`, no `foreignObject`, ADR 0291, 0294) and the scoped DOMPurify pass, caches by palette and source, and is `themed`: `AsyncBlockHost.rerenderThemed` / `LivePreview.refreshThemedBlocks` draw it again on a theme change from `--folio-md-*` colours (ADR 0293). ELK and Mermaid's KaTeX are stubbed at build time and the bundle's license closure is checked (ADR 0295). **Vega and Vega-Lite [implemented, folio-7aq.8]:** the worker emits only a `vega` scope root with the spec text; the page renders it in a lazy chart worker (Vega with the expression interpreter, a loader with no network access of its own, SVG output), sanitizes the SVG under the `vega` allowlist (`vegaPolicy.ts`) with per-chart ids, follows the theme by re-rendering, caches by spec text and shows failures as inline error boxes (ADR 0300 to 0305). **Chart data files [implemented, folio-7aq.20]:** a `data.url` becomes a `load` message from the chart worker to the page; `chartData.ts` (DOM-free, shared with the future map blocks of folio-7aq.9) resolves a relative URL against the document folder with the image rules (no `../`, root-absolute, encoded separators or other schemes; data extensions only), refuses remote URLs unless remote content is allowed and, in one render, any remote load after a local read; the page then asks the host with `content.readData`, and `BridgeSession` decides again (`DocumentDataFiles`: the ADR 0233 rules, 20 MiB, shared read; `RemoteDataFetcher`: public addresses only, no proxy, 20 MiB, 8 s). The CSP is unchanged; charts that read data are not cached and data files are not watched (ADR 0310). **GeoJSON/TopoJSON maps [implemented, folio-7aq.9]:** the worker emits only a `map` scope root with the fence text (`mapBlock.ts`); the page renderer `MapBlocks` (`map.ts`) loads the `mapDraw` chunk (with topojson-client 3.1.0) on the first map, parses and checks the inline GeoJSON or TopoJSON (RFC 7946 shapes, WGS 84 ranges, arc indices, size limits; `__proto__` keys are plain data), projects it with Web Mercator fitted to its bounds on a graticule basemap, and builds the SVG itself in an inert document; the `map` scope allowlist (`mapPolicy.ts`: `svg`/`g`/`rect`/`path`/`circle`/`title`, numeric grammars, no URL, style or id) and the scoped DOMPurify pass run before adoption. Feature properties are `<title>` text only. Colours are `map.css` classes over `--folio-md-*`, so the renderer is not `themed`. Maps are static (no tiles, no pan/zoom, nothing focusable, wheel scrolls the page), inline only (no data files), cached by text, and failures are inline error boxes. Leaflet, named by SPEC 4.1, is not used: its live DOM cannot be built and sanitized the way scopes are (ADR 0330 to 0333). **[implemented, folio-7aq.11]** Themes and custom CSS: `preview.css` is a GitHub-like stylesheet whose colours are `--folio-md-*` variables with one value set per theme (light, dark, high contrast; forced-colors rules too), so an app theme switch restyles the preview in place without a re-render (ADR 0270); GitHub alerts have coloured rules, tints and inline-SVG mask icons; the variable names are the contract for every first-party preview stylesheet (ADR 0274). The user's `styles\preview.css` is read and watched by `Folio.Core.Preview.UserStyleStore`, delivered in `bridge.hello` and as `theme.customCss`, and applied last by `UserCssLayer` (ADR 0271); the CSP is unchanged and remote `url()` stays refused (ADR 0272). **CSV/TSV table view [implemented, folio-7aq.17]:** for CSV and TSV documents the same `LivePreview` (scheduling, seq/version, `render.completed`, size threshold) renders a sortable table instead of Markdown. `src/csv/` holds the DOM-free parser (`parse.ts`, RFC 4180 with leniency, TSV without quoting, `;` sniffing for `.csv`, source line per record; ADR 0250), the stable numeric-aware sort (`sort.ts`; ADR 0251), `TableBuilder` and the table worker (`table.ts`, `tableWorker.ts`: parse, sort, cap at 2,000 rows with Show more; ADR 0252), `TableView` (cells via `textContent`, rows patched by index, sticky header) and Split-mode scroll sync by source line, off while sorted (ADR 0253). Sorting is a view operation and never edits the document. Not built: virtualized scrolling of all rows, persisting the sort across reloads. **Clickable task lists [implemented, folio-7aq.12]:** the worker writes `data-task-marker` (the UTF-16 offset of the `[ ]`) on each task checkbox after the sanitizer (`markdown/tasks.ts`, ADR 0280); a click or Space calls `TaskToggler` (`editor/taskToggle.ts`), which checks read-only, the preview's version, the marker text, its list prefix and its shown state, then replaces the one character in the Monaco model as one undo step, so the host learns it as an ordinary `doc.changed` and saving stays explicit (ADR 0281). Boxes are enabled only for marked checkboxes of a writable document while the pane is shown, never flip themselves, and keep focus across the re-render (ADR 0282, 0283). **CSV/TSV table view [implemented, folio-7aq.17]:** for CSV and TSV documents the same `LivePreview` (scheduling, seq/version, `render.completed`, size threshold) renders a sortable table instead of Markdown. `src/csv/` holds the DOM-free parser (`parse.ts`, RFC 4180 with leniency, TSV without quoting, `;` sniffing for `.csv`, source line per record; ADR 0250), the stable numeric-aware sort (`sort.ts`; ADR 0251), `TableBuilder` and the table worker (`table.ts`, `tableWorker.ts`: parse, sort, cap at 2,000 rows with Show more; ADR 0252), `TableView` (cells via `textContent`, rows patched by index, sticky header) and Split-mode scroll sync by source line, off while sorted (ADR 0253). Sorting is a view operation and never edits the document. Not built: virtualized scrolling of all rows, persisting the sort across reloads.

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
| Hot exit and crash safety (SPEC 5.1, 5.10) | Core can snapshot dirty buffers without asking a WebView. A WebView renderer crash (`ProcessFailed`) or a wedged page loses nothing that Core already mirrored; a crash of the host process flushes Core's copy before it ends (ADR 0800) |
| Save | Save encodes from Core's buffer; no need to pull 50 MB out of a page first (only a cheap flush/hash check) |
| External-change diffing (SPEC 5.4) | The state machine compares disk content with the buffer and computes reload hunks in Core, where it is unit tested |
| Byte-exact preservation (SPEC 5.3) | Encoding, BOM, per-line terminators and trailing-newline state are Core data; the web layer never sees or decides them |
| Tabs without a live WebView | A tab restored from session but never activated, or a hibernated tab, still has a full document in Core |
| Large files | Core holds the text in a rope/piece table; Monaco gets it once (chunked) and afterwards only deltas cross the bridge |

But Core does not edit text on its own while a page is attached. **Every text mutation is applied in the Monaco model first** (user typing, paste, task-list toggles, host-initiated reloads, per-hunk accepts) and reaches Core as a `doc.changed` event. Host-initiated changes are sent as `doc.applyEdits` requests against a `baseVersion`; the page applies them as one undoable batch only if its model is still at that version and the edits are valid, otherwise it answers `conflict` (with `details.currentVersion`) or `bad_request` and touches nothing. The page then reports the applied batch once as `doc.changed` with `origin: "host"` (the echo); Core takes only the version from the echo and keeps the edits it sent, terminators included (ADR 0122). One writer at a time, one ordering point, no operational transform. **[implemented: `BridgeSession`, ADR 0014, 0122, 0131; `BridgeSessionTests`, `TabEditorTests`]**

What `BridgeSession` does when the two sides disagree (ADR 0131, amended by ADR 0510 to 0512, folio-4mr). Core takes every user edit the page reports, in the page's order; **no host edit ever discards a keystroke**:

- **Replacements go page first** (`ReplaceThroughPageAsync`): Revert, Reopen with Encoding, the explicit Reload and automatic reloads are diffed against the text Core holds, sent on the page's version, and committed to Core only from the echo (or from the reply when the echo comes late), and only if Core still holds that text. If a keystroke got there first (a `conflict`, or a user `doc.changed` before the echo) the replacement is not committed. An explicit action is then cancelled with a message (the confirmed-snapshot rule, ADR 0511); an automatic reload becomes a Diverged notice (ADR 0347).
- **Core-first changes converge** (`Converge`): text Core changed on its own while a page is open is sent as one edit. A keystroke that races it is moved past it (`HostEditRebase`) and applied to Core, then whatever still differs is sent again. If the keystroke touched the replaced text, the user's edit wins and a dialog says so (ADR 0510).
- Change Line Endings sends no edit (the LF view is unchanged), only `doc.setOptions.eol`; encoding changes and saves send nothing (ADR 0512).
- **The page is reopened from Core** (`doc.open` with Core's text and the saved view state) only for faults: `bad_request`, a failed send, an echo or `doc.changed` that does not fit Core's version, a failed hash check. **[implemented: `BridgeSession.HostEdits.cs`, `HostEditRebase`; `BridgeSessionHostEditRaceTests`, `HostEditRebaseTests`, Playwright `hostEditRace.spec.ts`; not run in the real WebView2 app]**
- **A reopen keeps keystrokes** (ADR 0513, folio-ea2): it first reads the page (`doc.getText`) and folds what the page has and Core lacks into Core as a user edit, moved past Core's own change (the editor's text wins on overlap, with a dialog); edits made on the old model while the `doc.open` is on its way are applied to Core against that text and reach the new model through `Converge`. After a page error or for a read-only document the page's text is not folded (Core's text is shown again), but keystrokes made meanwhile are kept. If the page cannot report its text, a dialog says typing may be missing; nothing is dropped silently. This relies on the UI thread seeing a response in order with the page's events around it, which `BridgeEndpoint.RequestAsync` guarantees by returning the pending task itself (no thread-pool hop). **[implemented: `BridgeSession.Resync.cs`; `BridgeSessionReopenRaceTests`; only against the scripted test page, not in the real WebView2 app or Playwright]**
- The page never changes its own EOL or replaces its whole model: `isFlush` and `isEolChange` events are not forwarded, the page sends `error.report`, and the next `doc.flush` hash check finds any real difference (ADR 0120).

When a tab has no attached page, Core applies changes directly (for example auto-reload of a never-activated background tab). When the page attaches it receives the current content via `doc.open`.

### 4.2 The text buffer and exact preservation

- **Document metadata (Core):** path, encoding (`utf-8`, `utf-16le`, `utf-16be`, plus `utf-32le`/`utf-32be` with BOM and the `windows-1252` fallback, ADR 0034), `hasBom`, dominant EOL (used for newly inserted line breaks), `diskHash` (SHA-256 of the bytes last read or written), `diskSize`, `diskMtime`, `version`, `savedVersion`.
- **Buffer (Core):** decoded text kept as lines that each carry their **own** terminator (`CRLF`, `LF`, `CR`, or none for the last line). Trailing-newline state is simply whether the last line has a terminator. Mixed-EOL files are kept exactly as they are; only lines the user creates get the dominant EOL.
- **Open-time round-trip check:** after decoding, Core re-encodes the buffer with the detected metadata and compares to the original bytes. If they differ (invalid sequences, unsupported encoding), the document opens **read-only** with a notice, rather than risk a silent change on save. **[implemented: `Folio.Core.Documents`, folio-72m.1, ADR 0034]**
- **Edit protocol uses line/column ranges, not offsets.** Monaco positions are 1-based line and column in UTF-16 code units, the same unit as .NET `char`. **[implemented: golden cases with astral characters, CRLF, lone CR and multi-cursor edits in `tests/bridge-contract/text/` (`doc-changed-apply.json`, `editor-roundtrip.json`), run by xUnit, Vitest and Playwright; ADR 0015, 0049, 0120]** Using line/column means Core never depends on how Monaco represents line breaks. A Monaco model has exactly one EOL and `getValue()` writes it for every break, so a mixed-EOL file shown in Monaco has no per-line terminators **[verified in the built page against monaco-editor 0.58.0, ADR 0120]**; with this protocol that does not matter, because Core keeps the original terminators and treats any line break in inserted text (`\r\n`, `\n`, `\r`) as "new line, use dominant EOL". The host maps a CR-dominant document to `newLineEol: "lf"` (the protocol has no CR); Core still inserts CR.
- **One `doc.changed` is one batch.** The page sends Monaco's `IModelContentChangedEvent.changes` unchanged: every range refers to the text before the event, ranges do not overlap, and they run from the end of the document to the start, so applying them as one `TextDocument.ApplyEdits` batch equals applying them one by one in array order (ADR 0049). `version` is the page's own counter (`doc.open.version` plus one per forwarded event). `altVersionId` is Monaco's alternative version id mapped to the page version it denotes (ADR 0120).
- **Consistency check:** `doc.flush` returns the page's `version`, the SHA-256 of `model.getValue(EndOfLinePreference.LF)` and its length. Core computes the same over its buffer with all terminators shown as LF (`TextDocument.ComputeLfNormalizedSha256()`). Lone surrogates become U+FFFD on both sides before hashing (ADR 0034, 0046). A mismatch aborts the save and triggers a resync (section 4.3). The check runs before every save (`SaveVerifier`, ADR 0132). **[implemented: `BridgeSessionTests`; `TabEditorTests` save byte-exact with mixed line endings in a real WebView2]**
- **Dirty state** is owned by Core: the document is dirty when it differs from its baseline (the text at open or last save, ADR 0063). The page's `altVersionId` (sent with each `doc.changed`) lets typing and then undoing back to the saved version clear the dirty marker (ADR 0120). A restored dirty buffer has a baseline only if the file on disk is byte-identical to what the buffer was based on, otherwise it stays dirty until saved or reverted (ADR 0100).

### 4.3 Save path, end to end

```mermaid
sequenceDiagram
  participant U as User
  participant W as Folio.Web (tab page)
  participant A as App.Wpf (EditorWebView, WebViewBridgeTransport)
  participant V as ViewModels (DocumentTabViewModel + BridgeSession)
  participant C as Core (TextDocument, DocumentFile)
  participant FS as Disk
  U->>W: Ctrl+S inside Monaco
  W->>A: event command.invoke {commandId:"file.save"}
  A->>V: WebMessageReceived -> BridgeEndpoint -> BridgeSession -> command registry
  Note over V: (Ctrl+S with focus in WPF chrome goes straight to SaveCommand)
  V->>W: request doc.flush {docId} (SaveVerifier, ADR 0132)
  W-->>V: response {version, lfSha256, length}
  V->>V: wait until every doc.changed up to that version reached Core (5 s, up to 3 tries)
  V->>C: compare lfSha256 with TextDocument.ComputeLfNormalizedSha256() (mismatch -> no save, resync, error)
  V->>C: encode buffer with original encoding/BOM/terminators
  C->>FS: write temp file in same folder, flush, replace target (AtomicWriter, ADR 0031)
  C->>C: new DiskState (hash, size, mtime); baseline = saved text
  V->>W: event doc.saved {docId, version, altVersionId}
  V-->>V: tab clears dirty marker, hot-exit buffer is dropped at the next session write
```

- **Replace strategy:** temp file in the same folder, flushed, then `File.Replace` with a backup name; in-place write (with a flushed backup copy) for hard-linked files and when the replace fails; read-only files refused (ADR 0031, `AtomicWriter`, tested in `folio-72m.1`). **[implemented]** On macOS the metadata is copied and the two files are swapped in one step, and a move that must not replace uses the system's exclusive rename (ADR 0870, `MacFileSystem`, `ExclusiveMove`). The reverse also holds: while Folio reads a file (open, probe, preview data), another program's rename over it fails on Windows; reads are kept short and rare (ADR 0375, section 4.4). Self-save suppression **[implemented in Core: folio-e33.2, ADR 0341]**: `DocumentFile.SaveAsync/SaveAsAsync/WriteAsync` overloads take an `ISelfSaveRegistry` (the `FileChangeMonitor`) and register `EncodedDocument.Sha256` before the first byte is written, mark it written after success, and release it as failed otherwise. **Wired (folio-e33.3, ADR 0348):** Save and Save As pass the app's monitor (`DocumentTabViewModel.SelfSaveRegistry`, set while the tab is tracked by `ExternalChangeService`); a tab not tracked (tests, no monitor) saves without a registry.
- **Resync (ADR 0132):** on a hash mismatch nothing is saved. `BridgeSession` reads the page with `doc.getText` (chunked if large) and applies the page's text to Core as **one minimal edit** (common prefix and suffix kept, so lines outside the edit keep their own terminators). The editor's text wins because it is what the user sees. An error tells the user to check the document and save again. A read-only document is never changed from the page: it is reopened from Core. If the flush itself fails (timeout, page error) the save is refused with an error. A save with no page, or before the page has opened the document, needs no flush. The path should never run; tests make it visible if it does (`BridgeSessionTests`: a page that always reports a wrong hash never saves).
- **Diverged buffer** (SPEC 5.4 "Keep mine"): saving asks to overwrite before the write step, and autosave skips the tab. `IsExternallyChanged` is set for a tab restored over a changed file (ADR 0100) and, since folio-e33.3, kept equal to the state machine's `RequiresOverwriteConfirmation` (diverged, a change or deletion notice waiting, or a deletion in its grace period; ADR 0343).
- **Check before every save** (ADR 0853): in every watch mode the file is read and hashed first; other or unreadable content asks (manual) or skips (autosave). The accepted hashes go into the write as a `SaveGuard`, so a version written in between is kept, never deleted. Text that undo took back past an outside reload (`OutsideChangeUndo`) asks too.
- **Hold updates** (ADR 0872): a flag on a Live tab. The state machine, the HTML view and Follow Changes are given `EffectiveWatchMode`, which is Monitored meanwhile, so every rule above holds unchanged; `ChangesSeen` is the lower bound that the bar shows. Code that asks how a tab reacts to an outside write reads `EffectiveWatchMode`; `WatchMode` is what the user chose and what the session stores.
- **Git status** (ADR 0873): `Folio.Core/Git/` reads a repository's files itself (no process, no library, nothing written, only local drives; damaged data gives no answer). `GitStatusService` in ViewModels follows the shown tab and the folder of each window: requests are joined for 250 ms, one read at a time in all of Folio on the thread pool, then a rest of at least 1 s and five times the last read. The change monitor watches the direct children of the Git folder, and `*.lock` is not news. **[implemented]**
- **Save As** is built (a Save As onto a path that is already open in another tab is refused, ADR 0063 amendment). The encoding and EOL change commands are **not built (M2, `folio-7aq.16`)**. The design stands: they change Core metadata, then save as above, and an EOL change rewrites terminators in Core and pushes the result through `doc.applyEdits` so the page stays in sync (the LF view is unchanged, so the page needs no edit, ADR 0120).

### 4.4 Change-detection path, end to end (SPEC 5.4)

**Front half implemented in Core (M3, folio-e33.1 and e33.2, ADR 0340 to 0342):** `Folio.Core.Watching.FileChangeMonitor` covers the watcher, poller, overflow rescan, coalescer, probe and self-save suppression boxes below, plus folder watching for M5. Its output is `FileChangeMonitor.Events`, a `ChannelReader<ChangeEvent>` written by one thread per drive or share (`WatchLane`, ADR 0858), in order for the files of one place, so a share that does not answer holds up only its own files (`FilesWatchingChanged` then says they are not watched): `FileChange` (`Changed`, `Deleted` with an optional `RenamedTo`, `Reappeared`, `Unreadable`; each with the previous hash, and the new bytes and hash for `Changed`/`Reappeared`) and `FolderEntryChange` (`Created`, `Changed`, `Deleted`, `Renamed`). Delete + create gaps under 300 ms already arrive as one `Changed`.

**Back half implemented (M3, folio-e33.3 and e33.4, ADR 0343 to 0349):** `Folio.Core.Changes.DocumentChangeStateMachine` (pure, injected clock, effects out: `ReloadRequested`, `DiskAdopted`, `NoticeChanged`), `LineDiff` (the reload's edits), `DiskContent`/`DiskComparison`; in ViewModels, `ExternalChangeService` (one per app, fed by the one `FileChangeMonitor` that `PrimaryShell` creates, through the `IFileChangeSource` seam) and a per-tab `ExternalChangeViewModel` (`DocumentTabViewModel.ExternalChange`: notice, marker, action commands) and the page-first reload in `BridgeSession.ApplyReloadAsync`. **Banner and tab marker (folio-e33.5, ADR 0360):** `Controls/ExternalChangeBanner` (XAML) in the tab content template and the `ChangedOnDiskMarker` in the tab header, both bound to `ExternalChangeViewModel`; verified in the running app by `Folio.UiTests/ExternalChangeBannerTests` (clean reload, auto-reload off, diverged with the Reload confirmation, deleted, background tab). **Not verified in the running app for M3 e33.3/e33.4 alone:** those were tested with fakes and a real temp folder; the end-to-end agent simulator tests are folio-e33.8. Files are read with `FileShare.ReadWrite | FileShare.Delete` and no handle is held between operations (`SharedFile`, folio-72m.1). **A read still makes another program's atomic save fail on Windows:** while any process has a file open, a rename over it (temp + `File.Move(overwrite)`, Node `fs.rename`, Python `os.replace`) fails with "access denied", whatever the sharing mode. Folio cannot prevent that; it keeps reads short and rare (folio-53e, ADR 0375): one open per probe for the read only, hashing after the close, a probe pushed back while a neighbouring temp file is written, no read of an unchanged file except a 10-minute sweep. Measured: a 10 MB file saved by an agent at a random pace went from 13% to 23% of saves blocked to 0; a continuous burst is still probed every 400 ms and 0 to 2.5% of its saves can be blocked, so agents should retry a refused rename; the host-edit path `doc.applyEdits` with its echo (section 4.1) is what a reload will use.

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
  SM -- "disk == buffer" --> Adopt["adopt disk state: clean, no notice"]
  SM -- clean + auto-reload on --> RL["Reload: decode, line diff vs buffer, rate-limit 250 ms (latest wins)"]
  SM -- dirty / kept mine --> Ban["notice Diverged: Show diff / Reload (asks) / Keep mine"]
  SM -- "same lines, other EOL/encoding" --> EolN["notice LineEndingsOnly"]
  SM -- deleted / renamed away --> Grace["3 s grace: reappears -> modification;<br/>else notice Deleted: Keep as unsaved / Close"]
  RL --> AE["doc.applyEdits {reason:'reload', highlight, keepScroll}<br/>Core NOT changed yet"]
  AE --> Page["Page applies hunks, keeps text in view, highlights ranges"]
  Page -- "echo doc.changed" --> Core2["Core takes the exact disk document; baseline = it (clean, new hash)"]
  Page -- "conflict: user typed first" --> Div["reload abandoned, user edit kept -> notice Diverged"]
```

- The monitor's logic is a synchronous engine (`ChangeMonitorEngine`) with an injected `TimeProvider`, file system and watcher factory, so bursts, atomic-save patterns, reorderings, overflow, polling and self-save suppression are unit tested on `FakeTimeProvider` without real timers; a smaller set runs against real watchers in a temp folder **[implemented: folio-e33.1, e33.2]**. The state machine is pure Core code with the same clock **[implemented: folio-e33.3, tests folio-e33.4]**.
- The "Probe" box: one open of the file: length and time through the handle, the whole read in one call into a buffer allocated beforehand, length and time again, close; SHA-256 after the close (a read during which size or time moved is retried; no stat by path before or after, ADR 0375). An event on another name in the same folder pushes a pending probe back by the quiet period, within the 400 ms cap; sharing violations retry with backoff then report `Unreadable` once. The "Supp" box: content equal to the known hash only updates size and time; content equal to a registered self-save hash is dropped and becomes the known hash; while a save of the path is in flight anything else is held until it completes, then re-probed (ADR 0341).
- Polling (ADR 0342): stat every 2 s for every watched file (1 s and no watcher on UNC, WSL and mapped network paths), a stat opens the file for a few microseconds and only a size or time difference leads to a read; a hash sweep of files up to 16 MB that no probe has read for 10 minutes (ADR 0342 amendment), folder rescans every 30 s (5 s poll-only).
- Background tabs: the state machine runs for every open document; `ExternalChangeViewModel.IsMarked` drives the `ChangedOnDiskMarker` on every tab with a notice and `Notice` the banner, which only exists in the shown tab's content (`ExternalChangeBanner`, folio-e33.5, ADR 0360): the buttons are exactly the notice's actions, the bar is a UIA live region and never takes focus, and a click on its buttons marks its window as the dialog owner. Not verified: a real screen reader, real high contrast, Tab order by real keyboard.
- Rate limiting: at most one automatic reload per 250 ms per document, always landing on the final content; intermediate contents are skipped, not queued; a busy page is retried up to 5 times, then a notice (ADR 0345).
- A reload never discards input (ADR 0347, 0510, folio-4mr): like every replacement it goes to the page first and Core takes it from the echo, so a keystroke that races it is kept and the reload becomes a Diverged notice. Reloads over 1,000,000 characters are sent without `highlight`.
- "Show changes"/"Show diff": Core sends the disk text to the page (`diff.open`, M3); the Monaco diff editor shows disk (original) against the live model (modified). Per-hunk accept is a model edit and flows back as `doc.changed`. **[The diff view is implemented, folio-e33.6, ADR 0350, 0351: page (`diffView.ts`, `diffHunks.ts`), bridge messages `diff.open`, `diff.close`, `diff.state`, and `BridgeSession.OpenDiffAsync` / `CloseDiff`. `ExternalChangeViewModel.ShowChangesCommand` calls `OpenDiffAsync` with the disk text (folio-e33.3); the banner that shows the command is `ExternalChangeBanner` (folio-e33.5, ADR 0360) and "What changed" is folio-e33.7. Not verified in the real WebView2 app, only in Chromium through Playwright. The line diff ignores line terminators, so a change of only the line endings shows "No differences" and needs the host's own EOL notice.]**
- **Changed-region highlight and "What changed" [implemented in the page and the bridge session, folio-e33.7, ADR 0352 to 0359; reached from the app since folio-e33.3: automatic reloads are sent page-first with `highlight` (ADR 0347), explicit Reloads page first too, against the confirmed text (ADR 0511)]:** the reload edit is the existing `doc.applyEdits` with `reason:'reload'`, `highlight:true`, `keepScroll:true` (no new message; ADR 0352). The page marks the changed lines in Monaco (whole-line decorations, merged runs, a 1.8 s fade, ADR 0353, 0355) and, in the rendered pane, the top-level blocks whose source lines share a line with them once the render of that version is patched in (ADR 0355). The same-text-in-view rule replaces the old "restore pixel scroll and old selections" (ADR 0357). Because the page has the text just before the reload, "What changed" is page-local: a small bar (`whatChanged.ts`, ADR 0356) opens the diff view of the previous text against the buffer (`DiffView.openReload`, `diff.state` with `kind:"reload"`, ADR 0354). The bar lasts 30 s or until dismissed, a user edit, or another document. Accepting in that diff is allowed and means "revert the agent's change", an ordinary undoable user edit (ADR 0354). **Not verified in the real WebView2 app, only in Chromium through Playwright against the fake host; screen-reader behaviour of the bar not tried; CSV/TSV table rows are highlighted by source line since folio-2ep (ADR 0370).**
- Workspace folders (M5) use the same monitor; tree updates are separate events from document changes.

### 4.5 Large files

- Threshold settings (Core settings schema, `folio-72m.2`): above a size threshold live preview is off and a notice shows (SPEC 5.10). The default stays 5 MiB after the M8 measurements (ADR 0802: a lower value would also take the CSV table away from data files that render in about a second). The schema key `largeFile.previewThresholdBytes` exists (`folio-72m.2`). **[implemented, folio-7aq.14, ADR 0215]** It reaches the page as `EditorSettings.previewThresholdBytes` (hello and `settings.changed`); above it (UTF-8 size of the text) the preview pane shows a notice instead of rendering and nothing is parsed. **Not built:** a status bar indication and a "render anyway" action.
- `doc.open` content above the chunk limit is sent in chunks (section 6.5). A 50 MB document opens through real WebView2 without a freeze (longest UI wait 9 to 32 ms, end to end about 2 to 3.4 s) **[implemented and measured: `LargeDocumentTests`, ADR 0092, 0124, 0134]**. Monaco's own large-file mode engages by itself: Folio creates models with Monaco's defaults (`largeFileOptimizations: true`), so a model over 20 MB or 300,000 lines is not tokenized and one over 50 MiB is not synced to workers (monaco-editor 0.58.0 `TextModel`). Measured at 50 MB in Edge (folio-3ep, docs/PERFORMANCE.md): key events within 32 to 48 ms to the next paint (the same as at 5 MB), scrolling at a steady 17 ms per frame, no tuning needed. **[measured, `tests/perf/monaco.spec.ts`]**
- Files opened from disk above the limit start Raw for Markdown, CSV/TSV, logs and, since M8, HTML (ADR 0733, 0804).
- **Log view (folio-d64.8, ADR 0874).** `.log`, `.jsonl` and `.ndjson` are `FormatKind.Log`. `LivePreview` hands their text to `LogView`
  (`src/Folio.Web/src/log/`), which keeps an index of line starts and levels, compares the new text with the old one and reads on from the
  first line that differs (an append costs the added lines), filters in slices that a new filter cancels, and keeps only the rows in view as
  elements. It follows the end by the `followEnd` flag of `doc.open` and `doc.applyEdits` (ADR 0846); it has no reader or watcher of its own,
  so Hold Updates holds it too.
- **Notebook view (folio-d64.9, ADR 0875).** `.ipynb` is `FormatKind.Notebook`. The render worker reads it (`src/Folio.Web/src/notebook/`) and
  gives each cell as one block, so the sanitizer, URL policy, diagrams, block patching and the page's second check are those of Markdown. No
  output is ever run. A file that cannot be read keeps the last good view.
- **Images (folio-d64.9, ADR 0875).** A raster image is a `TextDocument` with no text, `ReadOnlyReason.NotText` and `Image` (what
  `RasterImage` read from the header); `IsText` switches the text commands off, and nothing can encode it. The host sends `image.show`, and
  `ImageView` (`src/Folio.Web/src/image/`) loads the file from the document-folder origin after checking its size in pixels (at most 100
  million, 64 MB). An SVG document is text; the same view shows the buffer as a `data:` address in an `<img>`.
- Rendering cost (ADR 0802): the worker parses about 1.2 to 1.5 s per MiB; the page builds blocks in an inert document that is replaced every 64 blocks (a single one made first renders quadratic). Large patches run in 8 ms slices that yield with an ordinary-priority task; a first render inserts its blocks top first in batches of 60 ms of building (ADR 0807 second addendum), a patch of shown content changes the DOM in its last slice, and the page stays pending until then (ADR 0807). Host payloads with long strings are serialized without pooled buffers (ADR 0803); chunked page payloads are reassembled into one UTF-8 array and deserialized from it, with long strings unescaped without pooled buffers (ADR 0806).
- Core reading, hashing and diffing of large files happen off the UI thread with cancellation.

### 4.6 Workspace enumeration, Find in Files and Quick Open (SPEC 5.7, M5)

**Built in Core (folio-y2u.4, ADR 0500 to 0503); the panel, Ctrl+Shift+F and open-at-line in folio-y2u.6 (ADR 0504 to 0508,
below).**

- `Folio.Core.Workspace` is the shared file-list component for Find in Files, Quick Open (folio-y2u.3) and the tree
  (folio-y2u.1): `WorkspaceFileEnumerator` (lazy, depth first, never lists a skipped folder, does not follow folder links),
  `IgnoreRules` / `GitIgnoreFile` (our own gitignore matcher: nested files, negation, anchoring, folder-only rules, `**`,
  brackets, escapes, `.git/info/exclude`, parent `.gitignore` files up to the repository root; case-insensitive; no
  `core.excludesFile`, no POSIX classes; ADR 0500), `PathGlobSet` (include/exclude boxes), `WorkspaceDefaults`
  (`node_modules`, `.git`, `bin`, `obj`; a constant, not a settings key yet, ADR 0501) and `IWorkspaceFileSystem` (tests count
  and hold reads through it). Listings are directory queries and do not open files (ADR 0375).
- `Folio.Core.Search`: `FindInFilesEngine.Start(query)` returns a `FindInFilesRun` at once; a producer lists files into a
  bounded channel and up to min(cores, 8) thread-pool workers read each file in one `SharedFile` call (closed before decoding,
  ADR 0375), decode it with the editor's own detection (`DocumentCodec.TryDecodeText`, ADR 0502), and match it with one
  compiled `Regex` (text or regex, case, whole word; regex line by line unless it mentions a line break). Results stream per
  file (`Results`, completion order); `Completion` gives a summary that never throws (status, truncation at 10,000 matches,
  skipped binary / over 10 MiB / unreadable files, files where the 1 s regex timeout hit, ignored folders). `FindInFilesSession`
  cancels the previous run when a new one starts (ADR 0503). Positions are 1-based lines and UTF-16 columns with CRLF/CR/LF
  breaks, a Monaco range (ADR 0502).
- Measured (ADR 0501): 20,000 files searched in about 0.3 s, first result after about 33 ms, with 20,000 more files in
  `node_modules` and a `.gitignore`d folder never listed or read (warm cache, Debug, 8 workers; cold disk not measured).
- Not built: a settings key for the skipped-folder list (folio-y2u.12, ADR 0508), `core.excludesFile`.

**Find in Files panel (folio-y2u.6, ADR 0504 to 0508).**

- ViewModels: `WindowViewModel.FindInFiles` (`Search.FindInFilesViewModel`), one per window, searching
  `WindowViewModel.WorkspaceRoot` through one `FindInFilesSession` (a new search cancels the previous one; a root change drops
  the results). Typing or an option change searches after 300 ms; Enter at once. A pump task on the thread pool reads the
  run's results and hands them to the UI thread through `IUiDispatcher.Post`, at most one delivery queued and 200 files per
  delivery; files are inserted sorted by relative path; a generation number drops late results of older runs (ADR 0505).
  Status, detail (skipped files, regex timeouts) and error (invalid regex) texts come from the run's summary. Rows:
  `FindInFilesFileViewModel`, `FindInFilesMatchViewModel` (Monaco range, preview split around the match).
- Command `search.findInFiles` (Ctrl+Shift+F, `Commands/SearchCommands`) opens the panel seeded with the active tab's last
  reported one-line editor selection (`EditorViewStates.SingleLineSelectionText`, ADR 0504).
- Opening a match: the window's open path (`OpenDocumentAsync`, which activates an open tab in any window), then
  `DocumentTabViewModel.RequestReveal(line, column, endLine, endColumn)`, sent by `BridgeSession` as `view.reveal` with its
  optional column and (M5) its optional end, so the whole match is selected (folio-y2u.11, ADR 0506, 0532); a rendered-only
  tab switches to Split.
- WPF: `Controls/FindInFilesPanel` in the window's left column, in place of the folder tree while open
  (`ShowsWorkspaceTree`, `ShowsLeftPane`); results in a virtualized `WorkspaceTreeView` (double click, Enter or UIA Invoke
  opens a match); Escape cancels, then closes (ADR 0507). Entry points: File > Find in Files..., the palette, the sidebar's
  search button.

**Workspace folder tree (folio-y2u.1, ADR 0520 to 0525).**

- Core: `WorkspaceTreeLister` lists one folder on demand (folders first, hidden and ignored flags from the same
  `IgnoreRules`, per-folder rule cache, `InvalidateIgnoreRules`). `WorkspaceFileOperations` validates names and
  creates and renames without ever overwriting. `ShellRecycleBin` (`IRecycleBin`) recycles through `IFileOperation`
  and refuses a permanent delete. `IFolderChangeSource.WatchFolder` (implemented by `FileChangeMonitor`) feeds live
  updates.
- ViewModels: `WindowViewModel.Workspace` (`WorkspaceViewModel`) and **`WindowViewModel.WorkspaceRoot`, the window's
  current workspace root** for Quick Open and Find in Files (null when no folder is open; `PropertyChanged` reports
  changes). `WorkspaceItemViewModel` rows load lazily. `ExternalChangeService.FolderChanged` reaches the window whose
  root matches through `AppViewModel`. `DocumentTabViewModel.FollowMove` keeps a renamed file's tabs and their unsaved
  text (`DocumentChangeCause.Moved`). Commands are `workspace.*` in `WorkspaceTreeCommands`. Shell seam:
  `IWorkspaceShell` (folder picker, name prompt, Explorer).
- WPF: `WorkspaceShellService` (`OpenFolderDialog`, `ShellDialog.ShowTextPrompt`, `SHOpenFolderAndSelectItems`).
  `Controls.WorkspaceTreeView`, whose rows support UIA Invoke. The sidebar column in `MainWindow` with a splitter,
  menus and a context menu; F2 and Delete act only while the tree has the keyboard.

**Quick Open (folio-y2u.3, ADR 0540 to 0543).** Ctrl+P (`app.quickOpen`, "Go to File...") opens a box over the window.

- Core: `FuzzyMatcher` scores a query against a `/`-separated relative path (subsequence, best alignment by dynamic
  programming, bonuses for contiguous, segment-start, word-start and camelCase matches and for the file name, smart case)
  and returns highlight ranges; `Rank` returns the best N and the total. `WorkspaceFileIndex` lists the root with
  `WorkspaceFileEnumerator` (so ignore rules and skipped folders are the tree's and Find in Files') on a thread-pool
  thread, publishes immutable snapshots (partial ones every 5,000 files during the first build), and rebuilds after a
  debounced `Invalidate`.
- ViewModels: `WorkspaceViewModel.FileIndex` owns one index per workspace, started on first use and invalidated from
  `OnFolderChange` (the folder events of ADR 0523) and from the workspace's own file operations. `QuickOpenViewModel`
  ranks on the thread pool (newest query wins), applies results through `IUiDispatcher`, and opens the highlighted file
  through `WindowViewModel.OpenDocumentAsync` (which activates an open tab). Without a workspace it offers the recent
  files and Open Folder. Seam: `IQuickOpenPresenter`, attached by `AppViewModel.AttachQuickOpen`.
- WPF: `QuickOpenWindow` and `QuickOpenWindowPresenter` follow the command palette's pattern; `HighlightedText`
  draws matched characters bold. Measured on 20,000 files: build 48 ms off-thread, a rank per keystroke 9 to 106 ms
  (ADR 0541).

### 4.7 LaTeX compile service (SPEC 5.5; folio-7kw.1 to .3, ADR 0013, 0201, 0202)

**[implemented in Core: folio-7kw.1, .2, .3; used by the PDF view and error panel, folio-7kw.4, section 4.8. SyncTeX:
folio-7kw.5, ADR 0848, `SyncTex.cs`.]** All of it is `src/Folio.Core/Latex/`, behind interfaces a view model can consume:

- `TectonicRelease.Pinned` (version, HTTPS URL, size, SHA-256 of the msvc asset; no VC++ runtime needed, ADR 0202) and
  `TectonicLayout` (paths under `AppPaths.TectonicDirectory`: `bin`, `cache`, `builds`).
- `ITectonicProvider` / `TectonicInstaller`: downloads the pinned zip on first use through an injected `HttpClient`, checks
  size and hash before extracting, extracts only `tectonic.exe` to a temp folder renamed into `bin\<version>`, progress
  (`TectonicInstallProgress`), cancellation, a 60 s stall limit, one install at a time across processes (`CacheFileLock`
  on `bin\install.lock`).
- `ILatexCompiler` / `TectonicCompiler`: one compile of a root document. `IExternalProcessRunner` (real:
  `ExternalProcessRunner`, kills only the tree it started) runs `tectonic --untrusted --synctex --keep-logs --color never
  --outdir <builds\..\staging> --makefile-rules <deps.mk> <root>` with `TECTONIC_CACHE_DIR`; the PDF, SyncTeX and log move to
  `out\` only on success; `LatexCompileResult` carries status, PDF and SyncTeX paths, a user message, diagnostics, log,
  console, dependencies, files downloaded and timings; `LatexCompileProgress` reports engine download, waiting, package
  downloads (a running count from `note: downloading`), format generation and the TeX/BibTeX/xdvipdfmx passes. Watchdog:
  5 minutes overall, 90 s without output after a download line.
- `ILatexBuildService` / `LatexBuildService`: `Open(texPath)` returns an `ILatexBuild` per open document; documents of one
  project share one per-root build. Opened and Build start at once; Saved and DependencyChanged after a 500 ms debounce
  (capped at 3 s). Any request cancels the running compile; the next waits until it has exited. Events (`Progress`,
  `Completed`) arrive on thread-pool threads; the view model marshals them. Dependencies are watched through
  `ILatexDependencyWatcher` (real: its own `FileChangeMonitor`).
- `LatexSources`: root detection (`% !TEX root`, `\documentclass`, including document up to three folders up) and
  dependency discovery (`\input`, `\include`, `\subfile`, `\bibliography`, `\addbibresource`, plus Tectonic's makefile rules).
- `TectonicLogParser`: `.log` plus console into `LatexDiagnostic` (severity, kind, file as TeX named it, full path when it
  is on disk, line, message, detail).
- `LatexBuildFolderPruner` (folio-06s.1, ADR 0829): at startup, after first paint, on the thread pool (wired next to the
  recent-list pruner in `PrimaryShell`), removes build folders not used for 30 days. "Used" is the `last-used` stamp the
  compiler sets on every compile (NTFS does not update a folder's time for writes below it) or any newer file inside. Keeps
  folders whose `build.lock` is held (`CacheFileLock.TryAcquire`, held during the delete) and those of roots open now
  (`LatexBuildService.OpenRootPaths()`); deletes only direct children of `builds` with a build-folder name, unlinks
  junctions without following them, refuses a `builds` that is itself a link; partial failures are retried next start.

Tests: `tests/Folio.Core.Tests/Latex/` (fake HTTP, fake process, fake clock; parser tests over real Tectonic 0.17.0 output
captured in `Latex/TestData/logs`); `LatexRealCompileTests` run the real Tectonic on the fixtures when
`FOLIO_LATEX_REAL_TESTS=1` (CI sets it and caches `Cache\Tectonic\bin` and `cache`).

### 4.8 LaTeX PDF view and error panel (SPEC 5.5; folio-7kw.4, ADR 0203)

**[implemented: folio-7kw.4]** A `.tex` tab has Raw, Rendered and Split again (`FormatInfo.HasRenderedView`; ADR 0200's text-only
rule is reversed by ADR 0201). Like HTML (`FormatInfo.HasIsolatedRenderedView`), its rendered view is not the editor page's
preview but a separate view the shell lays out beside the page (the page always shows Raw; `TabEditor.Panes`, ADR 0406):

- **View models** (`src/Folio.ViewModels/Latex/`): `LatexEngineViewModel`, one per process (Tectonic installed or not, the user's
  consent, download progress, Cancel, failure, "Not now"; nothing is downloaded without a yes); `LatexPreviewSession`, one per
  tab's PDF view (consent bar, compile states and phases, the PDF of the newest successful compile read whole into memory as a
  numbered revision, the stale mark after a failure, the reader's last position, the error list `LatexDiagnosticItem` with jumps
  to this file or an included file through `IDocumentLinkOpener.OpenDocumentTabAsync`, find through the shared
  `HtmlFindViewModel`, the tab's zoom, the theme, links). The tab's status bar shows `DocumentTabViewModel.LatexStatusDisplay`
  in every mode. The shell composes `TectonicInstaller`, `TectonicCompiler`, `LatexBuildService` and the engine view model into
  `EditorHostContext.Latex` (`PrimaryShell`).
- **Host** (`PdfPreviewView`, App.Wpf): a WebView2 of the user-content environment (section 5.1) showing Folio's own pdf.js page
  at `https://pdf.folio.invalid/pdf-viewer.html`. The request filter (`PdfViewHosting`, Core) serves only `web\pdfview` and
  `/document/<n>.pdf` (the newest revision, from memory); settings as an isolated HTML view plus scripts and web messages on
  (no host objects, no dev tools, no browser keys); every navigation away from the page is cancelled and links go to the
  session's link gate. WPF chrome: `LatexBuildBar` (consent, download, failure, declined, build status with Build and the stale
  mark), the shared find bar (`IsolatedFindBar`), and `LatexErrorPanel` below (rows with the UIA Invoke pattern).
- **Channel** (no bridge): WebView2 web messages carrying protocol v1 (`src/Folio.Web/src/pdfview/protocol.ts`,
  `Folio.Core.Latex.PdfViewChannel`), validated whole on both sides; see ADR 0203 for the messages.
- **Page** (`src/Folio.Web/src/pdfview/`, its own Vite build `vite.pdfview.config.ts` into `dist/pdfview`): pdf.js 6.5.438's
  `PDFViewer` with link service and find controller, no scripting, no forms or XFA, no annotation editor; CSP without
  `'unsafe-eval'`. Two viewer slots: a new revision opens hidden at the reader's position (`position.ts`, clamped to the last
  page) and is swapped in once that page is drawn, so a rebuild never shows page 1. Ctrl+wheel asks the host for the tab's zoom;
  a double-click reports a point (points from the page top-left, y down) for SyncTeX inverse search, and
  `reveal` scrolls to and highlights SyncTeX boxes (`sync.ts`; folio-7kw.5, ADR 0848).

Tests: Vitest `tests/unit/pdfview` (channel validation, position logic), Playwright `tests/e2e/pdfView.spec.ts` (real PDFs
compiled by the pinned Tectonic, `tests/e2e/assets/pdf`, regenerated by `tools/latex/Build-PdfViewAssets.ps1`; production
origin and CSP; no bridge, no other origin, no eval), Core `PdfViewChannelTests` and `PdfViewHostingTests`, ViewModels
`LatexPreviewSessionTests` (the state machine), App.Wpf `PdfViewTests` (real WebView2: isolation, refused messages and
requests, position across rebuilds, find, consent bar, error panel) and `LatexChromeTests`, FlaUI `LatexPdfUiTests`, Folio.Snap
`m8-latex.snap.json`.

---

## 5. WebView2 process model

### 5.1 Two environments, two user data folders

| | App environment | User-content environment |
|---|---|---|
| Used by | every tab's editor page (Monaco, preview, diff), Explorer preview handler uses its own copy (M7) | rendered view of HTML documents (SPEC 5.6), LaTeX PDF view (pdf.js, ADR 0203) |
| User data folder | `%LOCALAPPDATA%\Folio\Cache\WebView2\App` | `%LOCALAPPDATA%\Folio\Cache\WebView2\UserContent` |
| Bridge | yes (`IsWebMessageEnabled = true`), origin-checked | none: no host objects, no injected scripts. HTML views: `IsWebMessageEnabled = false`. The PDF view: web messages on for protocol v1 only (validated, not the bridge; ADR 0203) |
| Virtual hosts | `app.folio.invalid` -> `<exe dir>\web` (access `Deny`); `doc-<hash>.folio.invalid`: the document folder's images, served read-only by the request filter (ADR 0233) | `<hash>.folio-user.invalid`: the document's folder and its subfolders, served by the request filter (no folder mapping, ADR 0401); `pdf.folio.invalid`: `<exe dir>\web\pdfview` and the PDF from memory, by the PDF view's request filter (ADR 0203) |
| Network | blocked except per-document opt-in remote images | blocked except remote http(s) after the per-document bar or `html.allowRemoteContent` (ADR 0404) |
| Navigation | locked to `https://app.folio.invalid/` | locked to the document host; links open in the system browser |

**Built in M1:** the app environment and the app host `app.folio.invalid` (ADR 0017, 0090). **Built in M2 (folio-7aq.5):** the document-folder host (ADR 0233) and the remote-content opt-in (ADR 0234). **Built in M4 (`folio-7kw.6`):** the user-content environment and its host (section 5.5, ADR 0400 to 0406). **Built in M8 (`folio-7kw.4`):** the LaTeX PDF view uses it too (section 4.8, ADR 0203). `AppWebEnvironment` creates one `CoreWebView2Environment` per process on first use or at application idle (`PrewarmWhenIdle`, so creation is off the first tab's path), on a dedicated WebView2 thread that also owns every controller and the bridge transport; the UI thread only hosts the parent child windows and runs at `AboveNormal` priority (ADR 0135, `folio-6oh`), with `AreBrowserExtensionsEnabled = false`; a failed creation is not cached.

Facts this rests on, all **[verified: Microsoft Learn, WebView2 docs, pages updated 2026]**:

- One browser process per user data folder; WebView2 controls created from environments with the same UDF and options share it; a renderer process can serve several `CoreWebView2` instances that share a UDF. A second environment on the same UDF with different options fails to create WebViews. (Process model.)
- A WebView2 must be created on a thread with a message pump; all callbacks occur on that thread and all calls into it must be made there. It does not have to be the thread that owns the parent window (Folio uses this, ADR 0135). (Threading model.)
- For WPF, Microsoft recommends a custom UDF location created via `CoreWebView2Environment.CreateAsync(browserExecutableFolder, userDataFolder, options)`. The UDF must not be deleted while the browser process runs. (Manage user data folders.)
- Multiple profiles under one UDF exist as an alternative to separate UDFs; Folio uses a separate UDF for user content because SPEC 5.6 requires its own user data folder and a separate browser process is the stronger boundary.

### 5.2 Virtual host names

- **Chosen names:** app pages at `https://app.folio.invalid/editor.html`; per-document folders at `https://doc-<16 hex of SHA-256(normalized folder path)>.folio.invalid/`; user content at `https://<same hash>.folio-user.invalid/` (a different registrable domain from the app, so user pages are never same-site with app pages).
- **Why `.invalid`:** the `SetVirtualHostNameToFolderMapping` docs recommend names that real sites never use and cite RFC 6761 reserved names (`.example`, `.test`, `.invalid`); they warn that `.local` causes navigation delays and recommend distinct host names for content from sources with different trust. **[verified: CoreWebView2.SetVirtualHostNameToFolderMapping remarks]**
- **Access kinds:** `Deny` blocks cross-origin use entirely; `DenyCors` allows DOM loads (`img`, `script`, `iframe` src) but blocks fetch/XHR; `Allow` allows both. **[verified: CoreWebView2HostResourceAccessKind]** The document-folder host was planned with `DenyCors` so the preview can show relative images but page script cannot read files from it; the request filter that serves it instead (ADR 0233) gives the same result by answering only image requests (CSP `connect-src 'self'` stops `fetch` first). Vega relative data files are read through the bridge (`fs.readRelative`, Core enforces "same folder or below, size-capped"), not through CORS.
- **Mapping changes** may not apply to the current page until it reloads; mappings also apply to dedicated/shared workers but not service workers; media files over a virtual host can be slow. **[verified: same page; and measured in folio-7aq.5: a mapping added to a loaded page served no image]** Consequence: the document-folder host is **not** a mapping. The request filter serves its images (ADR 0233), so the spare page, Save As and a recreated WebView need no reload.
- `WebResourceRequested` is **not** raised for virtual-host URLs. **[verified: "Custom management of network requests"]** So the request filter below sees only non-local traffic, which includes `doc-<hash>.folio.invalid` because that host has no mapping.
- Source maps are not loaded over virtual hosts; Debug builds of Folio.Web use inline source maps. **[verified: "Using local content"]**

### 5.3 Locking down app pages (implemented in `folio-7aq.2`, ADR 0090; tests `LockdownTests`, `AppPagePolicyTests`, `RecoveryTests`)

1. Before the first navigation: `AddWebResourceRequestedFilter("*", All, All source kinds)` (the 3-parameter overload; the 2-parameter overload is deprecated) **[verified]**. The handler answers every request not on the app origin with a 403 response, with two exceptions that follow the tab's content policy, read per request **[implemented, folio-7aq.5]**: `GET` `Image` requests to the tab's document-folder host are answered by the filter itself with the file, after `DocumentFolderFiles` refused every way out of the folder (ADR 0233), read whole into memory and closed before the response is set so the image is never held open (`DocumentFolderFiles.Load`, ADR 0813); `Image` requests to a remote http(s) host, when the policy allows remote content (ADR 0234), are fetched by the host and answered with its result: the host resolves the name, refuses loopback, private, link-local, CGNAT, unique-local and its own addresses, and connects to the address it checked, so Chromium never connects to a remote host (ADR 0407, `Folio.Core.Net`).
2. `NavigationStarting` and `FrameNavigationStarting`: cancel anything not under `https://app.folio.invalid/`. Links in rendered Markdown are intercepted in the page and sent as `link.open`; the host resolves them (`LinkResolver`): `http`, `https` and `mailto` open through the shell (`IExternalLauncher`), relative links open in Folio, everything else is refused (ADR 0232). **[implemented, folio-7aq.5]** `#fragment` links scroll the preview. The sanitizer (ADR 0230) runs in the worker and again in the page with DOMPurify.
3. `NewWindowRequested`: handled and cancelled. `DownloadStarting`: cancelled. `PermissionRequested`: denied. Chromium refuses page-initiated `file:` navigations and loads from an https page before any event, so the host filter never sees them (tests in ADR 0090).
4. Settings: no host objects, no default script dialogs, no status bar, built-in zoom off (Folio implements zoom per view), dev tools, default context menu and browser accelerator keys only in Debug; also pinch zoom, swipe navigation, autofill, password save and SmartScreen off. **[verified: property names against Microsoft.Web.WebView2 1.0.4370.26; implemented in `AppPageLockdown.ApplySettings`, ADR 0090]**
5. Content Security Policy meta tag in `editor.html`: `default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob: https:; font-src 'self' data:; worker-src 'self' blob:; connect-src 'self'; frame-src 'none'; object-src 'none'; base-uri 'none'; form-action 'none'; media-src 'none'; manifest-src 'none'` (the last three added in folio-7aq.5). `img-src https:` is safe because the host filter (step 1) is the real gate. **[implemented for Monaco: the policy has not changed since M0 and the editor, its worker and the codicon font load under it; `tests/e2e/editor.spec.ts` fails on any console error such as a CSP violation, and nothing but the app origin is requested (ADR 0121). KaTeX and Shiki (folio-7aq.6, .10) needed no change: KaTeX fonts are same-origin woff2 files (ADR 0263) and Shiki uses its JavaScript regex engine, not WebAssembly (ADR 0264). Mermaid, Vega and Leaflet are M2; if one needs a relaxation, it is recorded with a reason then]** **[intent for those]**
6. The navigation URL carries the build id (`editor.html?build=<id>`) so a stale cached entry page is never used after an update.

### 5.4 Pooled vs per-tab WebView2: recommendation per-tab, lazily created

| | Per-tab WebView2 (recommended) | One pooled WebView2 per window |
|---|---|---|
| Monaco undo history, selections, scroll | survive tab switches for free | must save/restore view state on every switch; undo kept only if all models stay in the one page |
| Document-folder images and remote-content policy | one document per page: one policy per WebView, read per request (ADR 0233) | policy must be tracked per request and per document |
| Crash blast radius | one tab's page (renderer may still be shared) | all tabs of the window |
| Memory | higher: one page per open tab. Browser process is shared (same UDF), renderers may be shared | lowest |
| Tab tear-off | recreate from Core state (chosen, ADR 0130; reparenting was not tried) | recreate from Core state |

Reasoning: correctness and simplicity matter more than memory for a document viewer; most of the per-tab cost is the renderer for each page, and hidden tabs can shed memory with `TrySuspendAsync` (requires `IsVisible == false`, resumes automatically when visible, best effort) **[verified: CoreWebView2.TrySuspendAsync]**. What M1 built (ADR 0018, 0090, 0091, 0130, 0141, 0142; `folio-7aq.2`, `folio-72m.22`, `folio-72m.27`, `folio-72m.28`) **[implemented; tests in `Folio.App.Wpf.Tests`: `TabEditorTests`, `SpareEditorTests`, `SuspensionTests`, `MemoryTests`]**:

- **Hosting.** Each window has a `WindowEditorHost` that keeps every live editor of its tabs in one `EditorHostPanel` (a Grid). Only the active tab's editor is `Visible`; a tab switch flips `Visibility` and re-parents nothing. A tab's editor (an `EditorWebView` plus a `BridgeSession`, owned by the app-wide `EditorHostService`) is created when the tab is first shown, not at session restore.
- **Live-editor cap: 8 (owner decision q5, 2026-12-09).** Past the cap the least recently shown hidden editor is disposed; Core keeps the text and the editor is recreated when its tab is shown (about 260 ms; the page's undo history is lost). Shown editors are never evicted, so many windows can exceed the cap. `FOLIO_MAX_LIVE_EDITORS` (1 to 64) overrides it for measurement. With 20 tabs and cap 8 the browser tree held about 823 MiB private (8 renderers 535 MiB); suspension did not lower private bytes, so the cap is what bounds memory (ADR 0130).
- **Suspension.** A hidden editor calls `TrySuspendAsync` after 30 s. The transport resumes a suspended page before every post, and the page is suspended again 5 s after the last message (ADR 0091). Host edits to a suspended Monaco page are applied and echoed, and a burst of them ends equal to Core (ADR 0142).
- **Pre-warmed spare (built, `folio-72m.27`).** At most one per process, created at `ApplicationIdle` after an editor first renders, handshaken but with no `doc.open`, collapsed in the panel of the window where that editor rendered. A new tab in that window adopts it (`AssignDocument`); a tab in another window gets a new WebView and the spare moves. Measured median open-to-render: 336 to 447 ms without it, 53 to 194 ms with it (Debug, one machine). In Release (M8, folio-fh3, docs/PERFORMANCE.md), a new tab from a second launch: median 637 ms without it and 400 ms with it on 24 processors, 968 and 635 ms pinned to 2; it stays on by default and its memory rule is unchanged. It costs about 61 to 64 MiB private (one idle renderer), counts against the cap (no spare at 8 or more live editors) and is disposed under memory pressure (90 percent load or under 1 GiB free), on theme or settings change, and when its window closes. `FOLIO_SPARE_EDITOR=0` turns it off.
- **Hibernation** (dispose long-hidden WebViews beyond the cap logic) was not needed so far; it stays an M8 option.

**Tab tear-off and moves (`folio-72m.10`, ADR 0130, 0140, 0141).** Reparenting the WebView2 control was **not** tried: moving a WebView2 HWND across top-level windows needs `ParentWindow` changes outside the WPF control's support. A moved tab's editor is recreated in the target window from Core's text and the tab's saved view state (Monaco view-state blob, caret, zoom); the only loss is the page's undo history. Before a moved or evicted editor is disposed it is drained (`doc.flush`, wait until Core has every `doc.changed`, 2 s limit), and editors are released one by one rather than by tab. Tab drag is mouse capture, not OLE drag and drop, with its rules in `TabDragTracker` (ADR 0140).

### 5.5 User-content environment details (M4, `folio-7kw.6`)

**[implemented, `folio-7kw.6`, ADR 0400 to 0406; tests `UserContentTests` (Core), `HtmlPreviewSessionTests` (ViewModels), `HtmlPreviewTests` (App.Wpf, real WebView2 against hostile pages in `fixtures/html/isolation/`), `HtmlPreviewUiTests` (FlaUI)]**

- **Environment and thread (ADR 0400).** `UserContentWebEnvironment` creates its own `CoreWebView2Environment` on its own user data folder (`%LOCALAPPDATA%\Folio\Cache\WebView2\UserContent`), so user pages run in a separate browser process, on their own WebView2 thread (the ADR 0135 rule, separate from the app pages' thread). `UserContentLockdown` sets `IsWebMessageEnabled = false`, `AreHostObjectsAllowed = false`, no dev tools, no browser accelerator keys, no default script dialogs, and a context menu reduced to an allowlist. No script is injected. `window.chrome.webview` still exists in user pages and its `postMessage` does not throw; the test proves nothing reaches `WebMessageReceived` and host objects are refused.
- **Host and file scope (ADR 0401).** The document is served at `https://<16 hex of SHA-256(normalized folder)>.folio-user.invalid/<name>` (`UserContentHost`). There is no virtual host mapping: `WebResourceRequested` (filter `*`, all source kinds) answers every request. `UserContentFiles` serves only files in the document's folder or below, and refuses traversal (including encoded forms), dotfiles, alternate data streams, device names and any path through a link or junction. Every other host is refused unless it is remote http(s) and remote content is allowed.
- **What it shows (ADR 0402).** `HtmlPreviewSession` (ViewModels) serves the current buffer as UTF-8, not the file on disk, so unsaved edits show. It reloads 700 ms after typing stops, and at once on any other change to the document (such as a reload from disk) and when the folder, the scripts choice or the remote-content choice changes. The scroll position is kept across reloads. Above `largeFile.previewThresholdBytes` those automatic reloads pause while the view is shown, with a notice beside Reload, and resume when the text is back under the limit; Reload or switching to the view draws the current text at any size (ADR 0805). A page whose process ends is loaded again (a new view after a browser crash), at most three times within five minutes; then the view says so and offers Try again. Hidden views load when shown. The editor and the PDF view follow the same rule (`PageRecovery`, ADR 0865).
- **Navigation, links, permissions (ADR 0403).** `NavigationStarting` and `FrameNavigationStarting` cancel anything off the document host (frames may also load allowed remote pages). Top-level link clicks go through `UserContentPolicy.ClassifyNavigation`: http, https and mailto open in the system browser, another file of the same folder opens in Folio, anything else is blocked. `ExternalLinkGate` requires a user gesture and allows at most one external open per second, so a script cannot spam the browser. New windows, downloads, permission requests, basic auth, certificate errors, external schemes and screen capture are refused. A `Permissions-Policy` header turns off powerful features; service worker scripts are refused by the filter (a worker would answer the folder's requests itself).
- **Remote content and CSP (ADR 0404).** Each response carries a CSP from `UserContentPolicy.ContentSecurityPolicy(scriptsEnabled)`: local and `https: http:` sources (so remote requests reach the filter, which blocks and counts them), `object-src 'none'`, `form-action 'none'`, and `sandbox allow-same-origin allow-forms allow-popups`, plus `allow-scripts` only when scripts are on. Blocked remote requests show a bar ("Load remote content"), per document; `html.allowRemoteContent` is the global default. Allowed remote requests are fetched by the host through the same address rule as Markdown images and chart data (ADR 0407: resolve, check, connect to the checked address; buffered answers, no cookies, redirects passed back to the view, an extra `connect-src` CSP on proxied answers). Paths that never reach the filter (WebRTC, WebTransport, preconnect, DNS prefetch, speculation-rules prefetch) are closed by the user-content environment's browser arguments, which make every connection Chromium starts by itself fail: a resolver rule that fails every lookup, an unreachable proxy with no loopback bypass, and no WebRTC UDP (`UserContentLockdown.BrowserArguments`, ADR 0820; `HtmlNetworkPathTests`).
- **Scripts (ADR 0405).** On by default (`html.scriptsEnabledByDefault`), with a per-document "Disable scripts" toggle that applies through both `IsScriptEnabled` and the CSP sandbox. The toggle is kept with the session as the tab's optional `"htmlScripts"` boolean (ADR 0405 addendum, folio-7kw.8); absent means follow the setting.
- **Layout and keys (ADR 0406).** An HTML tab has two columns in `EditorHostPanel`: Monaco (kept in Raw mode by `BridgeSession`) and the HTML view. The view mode chooses Raw (editor only), Rendered (view only) or Split. `HtmlViewKeys` passes shell command gestures out of the view, and handles F5/Ctrl+R (reload) and Ctrl+0 (reset zoom).
- **Not built:** saving the per-document scripts toggle with the session; reloading when a file the page loads (CSS, script, image beside it) changes on disk; a draggable splitter in Split mode.

---

## 6. Bridge v1 protocol

### 6.1 Transport

- Page to host: `window.chrome.webview.postMessage(object)`; the object is JSON-converted and delivered in order for a given page. **[verified: WebMessageReceived remarks]** Host reads `args.WebMessageAsJson`.
- Host to page: `CoreWebView2.PostWebMessageAsJson(json)`; the page listens with `window.chrome.webview.addEventListener('message', e => ...)` and reads `e.data`. **[verified: "Interop of native and web code"]** Must be called on the UI thread **[verified: threading model]**. `WebViewBridgeTransport` (App.Wpf; there is no `WebViewHost` class) does this: it enqueues each message in a FIFO queue and wakes the UI thread with a Win32 `PostMessage` to a message-only window it owns, so thread-pool senders never take the dispatcher lock (ADR 0134); the UI thread posts one queued message per wake. It resumes a suspended page before each post (ADR 0091). **[implemented: `WebViewBridgeTransportTests`]**
- `CoreWebView2.WebMessageReceived` fires only for the **top-level document**, not iframes. **[verified]** App pages contain no iframes (CSP `frame-src 'none'`).
- No `AddHostObjectToScript` anywhere.

### 6.2 Envelope

```ts
// src/Folio.Web/src/bridge/protocol.ts (source of truth; ADR 0048 explains where it differs from the first sketch)
export type Kind = "request" | "response" | "event";

export interface Envelope {
  v: 1;                    // protocol major version
  id: string;              // unique per sender: "h-<n>" from host, "w-<n>" from page (at most 64 characters)
  kind: Kind;
  type: string;            // "domain.action", e.g. "doc.open"; a response repeats its request's type
  correlationId?: string;  // response only: the id of the request it answers
  payload?: unknown;       // request params, response result, or event data (a JSON object)
  error?: BridgeError;     // response only; when present, payload is absent
  transfer?: TransferRef;  // payload travels in transfer.chunk events instead (section 6.5, ADR 0045)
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

- A response repeats the request's `type`; `correlationId` links them. Every request gets exactly one response (result or error). Default timeout 10 s, per-type overrides in the catalogue: `doc.flush` 5 s, `doc.open` and `doc.getText` 60 s. **[implemented: `BridgeEndpoint`, `BridgeClient`; ADR 0048]**
- Events are fire-and-forget; ordering within one direction of one page is preserved by WebView2. Each side handles messages in arrival order; a message behind an incomplete chunked carrier waits for it (ADR 0045).
- Unknown fields are ignored by both sides (the schema has `additionalProperties: true`, the generated records skip unknown properties); an explicit `null` in an optional envelope field means absent. Unknown request `type` gets `unknown_type`; unknown events are logged and dropped. An unknown error code from a newer peer reads as `internal` (ADR 0046).
- Parse failures and schema violations are logged and answered with `bad_request` if an `id` and `kind: "request"` can be read; otherwise dropped. **Who validates what (ADR 0046):** the host checks every envelope and deserializes each payload into the generated records (required members, enums, integers); the page checks envelopes only and trusts host payloads, with Ajv checking the golden payloads against the schema in Vitest. Before sending, the page replaces lone surrogates with U+FFFD in every string, so `JSON.stringify` output the host's reader would reject never leaves the page and the flush hash still agrees.

### 6.3 Versioning and compatibility

- `v` is the major version. Additive changes (new optional fields, new message types, new error codes handled as `internal` by old receivers) do not bump it. Removing or renaming a field, changing a meaning, or making an optional field required bumps it.
- The host and the bundle ship together, so mismatches should only come from a broken install or a stale cache. Still: the page's first message is `bridge.hello` with `{protocolVersion, buildId, page}`; the host answers with its own and the initial app state. Nothing but `bridge.hello` is accepted before it succeeds (other requests get `bad_request`, events are dropped). A second hello (page reload) fails the host's pending requests with `cancelled` and restarts the handshake. A major mismatch is answered `version_mismatch` and leaves the client in state `incompatible`; a `buildId` mismatch is logged as a warning. **[implemented: ADR 0048; build id stamped by MSBuild, ADR 0133]** **Not built:** the fixed error view the page should show when incompatible; no page code reacts to the state yet.
- Contract fixtures (section 6.8) are versioned with the schema; a breaking change must update them in the same commit.

### 6.4 Origin checks (both ends)

- **Host:** `AppPagePolicy` (applied by `EditorWebView`) accepts a message only if the sender is this tab's current `CoreWebView2` and `args.Source` passes `OriginValidator.IsAppOrigin`; anything else is dropped with a security log entry and no reply. `OriginValidator` (Core, ADR 0047) requires printable ASCII only, the exact prefix `https://app.folio.invalid` ignoring ASCII case, then end of string or `/`, `?`, `#` (so any port, trailing dot, userinfo and backslash fail), and `Uri.TryCreate` must agree (scheme `https`, default port, empty userinfo). `args.Source` goes unchanged to `BridgeEndpoint.ReceiveAsync`, which checks again (defense in depth). **[implemented: about 50 hostile variants in `OriginValidatorTests`; a real foreign-origin page in `LockdownTests`]** The docs themselves say to always validate the source **[verified: WebView2 sample comment "Always validate that the origin of the message is what you expect"]**.
- **Page:** the bridge client starts only if `location.origin === "https://app.folio.invalid"` and `window.top === window` (if reading `top` throws it stays off; `createBridgeTransport` in `guards.ts`); it listens only on `window.chrome.webview` (never `window.onmessage`, so other frames or windows cannot inject). In the Playwright/Vitest harness a `TestTransport` replaces `WebView2Transport` explicitly; there is no fallback that silently enables a fake host in production. A bundle for a WebKit shell (`pnpm run build:webkit`, ADR 0884) has its own origin and channel instead, chosen by the build; on the host `OriginValidator.FromWebKit` names the sender.
- **User content never sees the bridge:** different environment, `IsWebMessageEnabled = false`, different site (section 5).

### 6.5 Size limits and chunking

- No documented per-message size limit was found for `PostWebMessageAsJson`/`postMessage`. Folio sets its own: **`maxMessageBytes` = 1 048 576 UTF-8 bytes per serialized envelope** (`ProtocolConstants`, generated into both sides). A single message above it is refused with `too_large` (answered if it is a readable request). **[implemented, ADR 0024, 0045; the limit was not tuned: it is a conservative round number, and the 50 MB measurement below shows it costs no freeze]**
- Larger payloads use a transfer (ADR 0045, which amends the first design). Any envelope may carry `transfer: {transferId, totalLength, chunkCount, sha256}` instead of `payload`; `totalLength` counts UTF-16 units of the payload JSON and `sha256` is the lowercase hex SHA-256 of its UTF-8 bytes. Transfer ids are `ht-<n>` (host) and `wt-<n>` (page). A transfer is used only when the whole envelope would exceed `maxMessageBytes`. The payload JSON follows in `transfer.chunk` events `{transferId, index, data}` of at most **`chunkChars` = 131 072** UTF-16 units each (768 KiB even if every unit is escaped as `\uXXXX`, so every chunk envelope fits the cap); a chunk never ends between the halves of a surrogate pair. The first sketch (a `{kind: "chunked"}` marker inside the payload, 512 Ki-unit chunks) needed union payload types outside BridgeGen's subset and could exceed 1 MiB after JSON escaping.
- **Receiving:** chunks may arrive in any order; the receiver rejects duplicate, out-of-range and overlong chunks, checks length and SHA-256, and only then parses the payload. Messages are handled in arrival order, so a message behind an incomplete carrier waits for it (up to the idle timeout). Limits: 256 Mi units buffered (`maxTransferChars`), at most 16 open transfers, 10 s idle timeout per transfer (`transferIdleTimeoutMs`). A failed chunked request is answered `bad_request`, `too_large` or `timeout`; a failed chunked response fails the pending request; a failed chunked event is logged and dropped. **[implemented: `Transfers.cs`, `transfer.ts`, `tests/bridge-contract/transfer/`]**
- Host-to-page alternative for very large documents: `CoreWebView2.PostSharedBufferToScript` delivers a shared-memory `ArrayBuffer` to the page (`sharedbufferreceived` event, `getBuffer()`, `chrome.webview.releaseBuffer`), recommended only for trusted pages. **[verified: PostSharedBufferToScript]** **Not adopted:** a 50 MB (50 000 000 UTF-16 units, CRLF, non-ASCII, emoji) `doc.open` through real WebView2 takes about 2.0 to 3.4 s end to end with a longest UI-thread wait of 9 to 55 ms, and `doc.getText` back 1.5 to 2.4 s (ADR 0092, 0124, 0134). The UI thread never waits on the transfer: serialization and chunking run on thread-pool threads and each post is one short dispatcher operation. There is no page-to-host equivalent of shared buffers, so the page-to-host direction always chunks. Shared buffers return only if a later measurement misses the "no freeze" goal; that would be a new ADR.

### 6.6 Message catalogue

Direction: H = host, W = web page. Kind: Req (request/response) or Ev (event). "When" is the milestone that introduces the message. **Every M1 row is built, and so is `view.setMode` (M2, ADR 0170)** (`ProtocolMap` in `protocol.ts`, the generated records and `BridgeMessages` in Core, golden files in `tests/bridge-contract/`). Other rows marked M2 or M3 are design only: they are not in `ProtocolMap` yet, and adding one means editing `protocol.ts` and `MESSAGES` in `catalogue.ts`, adding golden files and regenerating (section 6.8). The table shows the shipped shapes, which differ from the first sketch as ADR 0048 lists (`newLineEol` is `lf`/`crlf`, `doc.open` returns `{version}`, `view.state` wraps its state, `args` and `context` are string maps).

| Type | Dir | Kind | Payload (summary) -> result | When |
|---|---|---|---|---|
| `bridge.hello` | W->H | Req | `{protocolVersion, buildId, page:"editor"}` -> `{protocolVersion, buildId, theme:{mode,accent,reducedMotion}, settings:{wordWrap,minimap,lineNumbers,fontFamily,fontSize,tabSize,insertSpaces}, forwardedShortcuts:[{chord,commandId}], locale}` | M1 |
| `doc.open` | H->W | Req | `{docId, displayName, languageId, newLineEol:"lf"\|"crlf", content, version, readOnly, viewState?}` -> `{version}` (a large `content` travels as a transfer, 6.5; timeout 60 s) | M1 |
| `transfer.chunk` | both | Ev | `{transferId, index, data}` | M1 |
| `doc.changed` | W->H | Ev | `{docId, baseVersion, version, altVersionId, changes:[{range:{startLine,startColumn,endLine,endColumn}, text}], origin:"user"|"undo"|"redo"|"host"}`. The ranges are Monaco's: all against the text before the event, end of document first, applied by the host as one batch (ADR 0049) | M1 |
| `doc.flush` | H->W | Req | `{docId}` -> `{version, lfSha256, length}` (the page first sends any pending `doc.changed`; timeout 5 s) | M1 |
| `doc.applyEdits` | H->W | Req | `{docId, baseVersion, edits:[range+text], reason:"reload"|"revert"|"eolChange"|"acceptHunk"|"replaceInFiles", highlight, keepScroll}` -> `{version}`, or `conflict` / `bad_request`; the page then sends one `doc.changed` with `origin:"host"` (ADR 0122). `highlight` marks the changed lines in the raw and rendered views for 1.8 s; with `reason:"reload"` it also shows the "What changed" bar (ADR 0352 to 0357); `keepScroll` keeps the same text in view and the carets on their text (ADR 0357); `replaceInFiles` is Replace in Files on an open tab, one batch and so one undo step (ADR 0825) | M1 (revert), M3 (reload, implemented in the page: folio-e33.7) |
| `doc.getText` | H->W | Req | `{docId}` -> `{version, content}` (a transfer if large; resync only, never exact bytes; timeout 60 s) | M1 |
| `doc.saved` | H->W | Ev | `{docId, version, altVersionId}` | M1 |
| `doc.setOptions` | H->W | Ev | `{docId, languageId?, wordWrap?, minimap?, lineNumbers?, fontSize?, tabSize?, readOnly?, eol?, displayName?}` | M1 (`eol` "lf"|"crlf" added in M2, ADR 0221; `displayName` in M9: the new name after a rename or Save As) |
| `view.state` | W->H | Ev | `{docId, state:{cursor, selections, firstVisibleLine, scrollTop, zoom, viewMode}}` (throttled, plus one when a document has opened; feeds status bar and session). M9 adds the optional `edit:{pane, canUndo, canRedo, readOnly, hasSelection}` for the Edit menu, sent again only when it changed (ADR 0851) | M1 |
| `view.reveal` | H->W | Ev | `{docId, line, column?, endLine?, endColumn?}`: caret to `line`/`column` and centre it (CLI `--line`); with `endLine` (added in M5) the range up to `endLine`/`endColumn` (exclusive; absent `endColumn` = end of the line) is selected and centred, caret at its end (Find in Files, ADR 0532). Older pages ignore the end **[implemented, `revealRangeIn` in `monacoAdapter.ts`]** | M1 (end: M5) |
| `view.ready` | W->H | Ev | `{docId, surface:"editor"|"preview", seq}` | M1 |
| `theme.changed` | H->W | Ev | `{mode:"light"|"dark"|"highContrast"|"highContrastLight", accent, reducedMotion}` | M1 |
| `settings.changed` | H->W | Ev | the editor settings subset (same shape as `hello.settings`; M2 adds the optional `previewThresholdBytes`, ADR 0215; M7 adds the optional `defaultZoom` and `interfaceScale`, ADR 0734) | M1 |
| `command.invoke` | W->H | Ev | `{commandId, args?: Record<string,string>}` (app shortcuts pressed while the page has focus) | M1 |
| `command.typedAhead` | W->H | Ev | `{commandId, text}`: one key typed behind a shortcut marked `holdTyping`, while the page still had the keyboard; the page does not enter it, the shell puts it where the command went (ADR 0887) **[implemented on Windows, `editor/keyboard.ts`, `BridgeSession.TypedAhead`, `WindowEditorHost`]** | M9 |
| `log.write` | W->H | Ev | `{level, message, context?: Record<string,string>}` -> Folio log file | M1 |
| `error.report` | W->H | Ev | `{message, stack?, source:"error"|"unhandledRejection"|"bridge"}` for unhandled page errors; the host logs it and re-checks the flush hash (ADR 0131) | M1 |
| `view.revealPreview` | W->H | Ev | `{docId, headingIndex, line}`: an HTML outline entry was picked; `headingIndex` is its 0-based position among the document's `h1`-`h6` in document order. The host scrolls the isolated HTML view (no bridge there) with a fixed script that carries only that integer (`UserContentScripts.RevealHeading`), when Split or Rendered shows it (ADR 0533) **[implemented]** | M5 |
| `view.toggleOutline` | H->W | Ev | `{docId, open?}`: View > Toggle Outline; without `open` the page toggles its outline panel, with it sets that state; ignored for another document or a format without an outline (ADR 0534) **[implemented]** | M5 |
| `view.regions` | H->W | Req | `{docId}` answers `{regions, focused?}`: the page regions shown (`whatChanged`, `editor`, `preview`, `outline`, in page order) and the one holding `document.activeElement`. Asked by Focus Next/Previous Region (F6, Shift+F6); without an answer (older page, timeout, `not_found`) the host uses the regions the view mode implies (ADR 0821) **[implemented]** | M8 |
| `view.focusRegion` | H->W | Ev | `{docId, region}`: give that page region the keyboard (Monaco or the open diff, the preview pane, the outline's current heading, the What changed button), after the host gave the page the system focus; a region not shown is ignored (ADR 0821) **[implemented]** | M8 |
| `view.setMode` | H->W | Ev | `{docId, mode:"raw"|"rendered"|"split"}` (ADR 0170) | M2 |
| `view.setZoom` | H->W | Ev | `{docId, zoom}`: the tab's content zoom for every pane of the page (zoom commands, the HTML view's own zoom, a new `editor.zoom` for a tab that follows it). The page's own zoom changes go back in `view.state` (ADR 0734) **[implemented]** | M7 |
| `render.completed` | W->H | Ev | `{docId, seq, version, durationMs, blockErrors}`: the preview shows the newest seq and version; sent only while the preview is shown (ADR 0215) **[implemented]** | M2 |
| `link.open` | W->H | Req | `{docId, href}` -> `{opened, outcome:"external"|"document"|"refused"|"notFound"}`; the host resolves and validates (`LinkResolver`, ADR 0232) **[implemented]** | M2 |
| `content.requestRemote` | W->H | Req | `{docId}` -> `{allowed}`: the user clicked "Load for this document"; the new policy arrives as `content.policy` first (ADR 0234, 0235) **[implemented]** | M2 |
| `content.readData` | W->H | Req | `{docId, url}` -> `{text}`: a chart (or map) reads a data file of the document folder (relative, percent-encoded path) or, when remote content is allowed, a public http(s) URL; errors `not_found`, `forbidden`, `too_large` (ADR 0310) **[implemented]** | M2 |
| `content.dataChanged` | H->W | Ev | `{docId, urls}`: files of the document folder that the host served to this page through `content.readData` changed on disk, in the page's own spellings. Sent in Live only, coalesced (300 ms, at most 2 s); the page draws the blocks that used one again and keeps the scroll position (ADR 0310 addendum) | M9 **[implemented: `BridgeSession.DataFiles`, `LivePreview.dataFilesChanged`]** |
| `content.dataFiles` | W->H | Ev | `{docId, urls}`: the data files the shown preview uses, when that changed. The host follows files because it served them; this message only releases the ones not named, and a name the host did not serve is ignored (ADR 0310 addendum) | M9 **[implemented: `BridgeSession.OnDataFilesUsed`, `LivePreview`]** |
| `content.policy` | H->W | Ev | `{docId, policy:{resourceBase?, remoteAllowed}}`: the policy changed (Save As, Load, setting); replaces the planned `content.remoteAllowed`. The initial policy is `doc.open.contentPolicy` (ADR 0235) **[implemented]** | M2 |
| `fs.readRelative` | W->H | Req | Planned `{docId, path, as:"text"|"base64"}` -> `{data}`; **not built: replaced by `content.readData`** (text only, also remote data when allowed; ADR 0310) | M2 |
| `clipboard.pasteImage` | W->H | Req | `{docId}` -> `{relativePath}`: the host reads the clipboard image itself and saves a new file under `assets/` (ADR 0244) | M2 **[implemented: `BridgeSession`, `ImageAssets`, `PasteImageTests`, `markdownHelpers.spec.ts`]** |
| `editor.action` | H->W | Event | `{docId, action}` (`formatTable`; ADR 0243) | M2 **[implemented]** |
| `editor.edit` | H->W | Req | `{docId, command:"undo"|"redo"|"cut"|"copy"|"paste"|"selectAll"|"type", text?, expectText?}` -> `{target:"editor"|"preview"|"none", text?, richCopy?}`: Edit menu commands in the pane of `view.state.edit`, and `type`: text the shell kept while the page was opening, entered in the source editor as typing (ADR 0850); the page never touches the clipboard (copy answers the text, paste gets the host's clipboard text, cut deletes only while its copy still equals `expectText`; ADR 0851) | M9 **[implemented: `BridgeSession.Edit`, `editor/editCommands.ts`]** |
| `image.show` | H->W | Ev | `{docId, name, url?, format?, width?, height?, bytes, maxBytes, complete, problem?:"unreadable"\|"tooManyPixels"\|"tooLarge"\|"notServed"}`: the image file to show, after `doc.open` and after each new version; `url` is in the document's folder and ends in the file's hash; no `url` when there is a problem (ADR 0875) | M9 **[implemented: `BridgeSession.SendImage`, `image/imageView.ts`]** |
| `comments.passage` | H->W | Req | `{docId}` -> `{version, view:"editor"\|"preview", range?, none?:"noSelection"\|"emptyLine"\|"noSource"\|"notSupported"\|"diffOpen"\|"versionOpen"\|"pending"}`: the passage a new comment would be about, in the pane used last: the exact selection or the caret's line in the source view, whole source lines in the rendered Markdown. `not_found` for another document. Timeout 10 s (ADR 0869) | M9 **[implemented: `BridgeSession.GetCommentPassageAsync`, `editor/commentMarks.ts`, `render/previewPassage.ts`]** |
| `comments.marks` | H->W | Ev | `{docId, version, marks:[{id, range, kind:"found"\|"changed", uncertain}]}`: the comments to mark, in place of the ones before; empty clears; ignored for another version than the page's; at most 200. The page moves them with the text until the next set (ADR 0869) | M9 **[implemented: `BridgeSession.SetCommentMarks`, `render/commentLayer.ts`]** |
| `issues.marks` | H->W | Ev | `{docId, issues:[{id, title, state, stateText?}], source}`: the issues whose ids stand in the document, in place of the ones before; empty clears; at most 500. It names no version and no places: the page finds the ids in the rendered text. Titles and `stateText`, the source's own word for a state Folio does not know, are untrusted (ADR 0880, 0882) | M9 **[implemented: `BridgeSession.SendIssues`, `render/issueMarks.ts`]** |
| `comments.activated` | W->H | Ev | `{docId, ids}`: the person clicked a comment mark or pressed Enter on it; the host drops ids it did not send (ADR 0869) | M9 **[implemented: `BridgeSession.CommentsActivated`]** |
| `theme.customCss` | H->W | Ev | `{css}` from `styles\preview.css` in the settings folder; empty string removes it. `bridge.hello` also carries it as optional `customCss` (ADR 0271). **[implemented, folio-7aq.11]** | M2 |
| `shortcuts.changed` | H->W | Ev | `{forwardedShortcuts:[{chord,commandId,holdTyping?}]}`: the whole new table after the user changed a shortcut; it replaces the one of `bridge.hello`. An empty `commandId` gives one of the page's zoom keys back to the editor (ADR 0866) **[implemented, `BridgeSession`, `editor/keyboard.ts`]** | M9 |
| `diff.open` | H->W | Req | `{docId, diskText, diskLabel?, kind?:"disk"|"history"}` -> `{version}`: the page shows the diff view, the text on disk (read-only, left; with `kind` `history` an older version from local history, ADR 0868) against its live model (right); `not_found` when the document is not open in the page, `bad_request` for `kind` `reload`. A large `diskText` is a transfer (6.5; timeout 60 s) (ADR 0350, 0351) **[implemented, `BridgeSession.OpenDiffAsync`, `OpenComparisonAsync`]** | M3 |
| `diff.close` | H->W | Ev | `{docId}`: hide the diff view (ignored when none is open) (ADR 0350) **[implemented, `BridgeSession.CloseDiff`]** | M3 |
| `export.html` | H->W | Req | `{docId, theme?}` -> `{html, images:[{token,url}], version, blockErrors}`: the page renders the open Markdown document again off screen (in `theme` when given, diagrams and charts included, else the page's theme; `theme` added by folio-pq3, ADR 0614, optional and backward compatible) and returns one self-contained HTML file (styles and KaTeX fonts inlined, Mermaid/Vega/maps as inline SVG, no script); each image the preview would load is a token the host replaces with a `data:` URL. `not_found`, `forbidden` (not Markdown, over the preview threshold), `internal`. Large `html` is a transfer (6.5; timeout 120 s) (ADR 0600 to 0602) **[implemented, `HtmlExporter` and `BridgeSession.ExportHtmlAsync`; see 6.9]** | M6 |
| `clipboard.richSelection` | H->W | Req | `{docId, pictures?, offscreen?}` -> `{empty, html, text, rtf, images:[{token,url,alt,width?,height?}], blocks?:[{token,kind,source,display,renderSource?,language?,x?,y?,width?,height?,pasteWidth?,pasteHeight?}], viewportWidth?, viewportHeight?, contentWidth?}`: the selection of the rendered Markdown view, cleaned like the export (no script, handlers, app UI or page attributes), math and diagram blocks as their source, each loadable image a token (HTML `src`, RTF `{\*\folioimage token}`) that the host resolves; `empty` when nothing in the preview is selected. With `pictures: true` (folio-u6y.6, ADR 0621 amendment) each drawn, wholly visible formula, diagram, chart or map is a `blocks` entry with its viewport box and a placeholder (HTML `<img src="folio-block-picture-…">`, RTF `{\*\folioblock token}`) that the host fills with a picture cut from `CapturePreviewAsync`, or with the source. Only a light page gives rectangles; with `offscreen: true` (folio-5ct, ADR 0621 second amendment) every block is listed with its `renderSource` and the host draws the ones without a rectangle on its hidden capture surface. `not_found` for another document. Timeout 30 s; large answers are transfers (6.5) (ADR 0620 to 0622) **[implemented, `RichCopy` and `BridgeSession.CopyRichSelectionAsync`; see 6.11]** | M6 |
| `clipboard.captureDone` | H->W | Evt | `{docId}`: the host captured (or gave up capturing) the blocks of the last `clipboard.richSelection` with `pictures`; the page shows their selection highlight again (it also does so on its own after 5 s) (folio-u6y.6, ADR 0621 amendment) **[implemented]** | M9 |
| `render.report` | H->W | Req | `{docId}` -> `{state:"complete"\|"pending"\|"notice"\|"hidden", version?, blockErrors, remoteBlocked, notice?, problems:[{kind, line?, message, source?}], problemsOmitted}`: what the live preview shows now, read from its DOM (nothing is rendered again): every inline error box (math, Mermaid, Vega, map) with its message, source and `data-source-start` line, images left out (remote, outside the folder) or not loaded, refused links; at most 200, text cut to 2000 characters. `not_found` for another document. Timeout 10 s. For `folio mcp`'s `render_report` (folio-8mi, ADR 0713) **[implemented, `LivePreview.report`, `render/renderReport.ts`, `BridgeSession.RenderReportAsync`]** | M7 |
| `diff.state` | W->H | Ev | `{docId, open, hunkCount, closeReason?:"user"|"host"|"documentReplaced", kind?:"disk"|"reload"|"history"}` (`kind` absent means `disk`; `reload` is the page's own "What changed" diff, ADR 0352; `history` an older version, ADR 0868): the view opened, its number of changes changed (accept, typing) or it closed (ADR 0350) **[implemented, `BridgeSession.IsDiffOpen`, `DiffHunkCount`, `DiffStateChanged`]** | M3 |

Shortcut ownership: the command registry (Core-defined gestures, ADR 0025, 0064) owns keybindings; `bridge.hello` tells the page which key chords to forward as `command.invoke` instead of handling them in Monaco. A chord is `[Ctrl+][Alt+][Shift+]<KeyboardEvent.code>`, for example `Ctrl+Shift+KeyP`. Only gestures with Ctrl or Alt, or F-keys, are forwarded; Win chords never (ADR 0131, 0123). This keeps keybindings in one place and works the same in a WinUI shell. The user's changes (`keyboard.shortcuts`) are resolved in the registry, which raises one `ShortcutsChanged` for menus, key bindings, tooltips and pages; a page gets `shortcuts.changed`, and `command.invoke` is checked against the table in effect (ADR 0866). **[implemented]** On a Mac `Ctrl` in gestures and chords is the Command key and `Win` the Control key; `MacShortcuts` holds the shortcuts that differ (ADR 0871).

Keys and focus between the page and the shell (ADR 0136):

- **Shell keys.** While the page has focus, WPF sees no key messages. The host takes only a few keys, in
  `CoreWebView2Controller.AcceleratorKeyPressed` on the WebView2 thread:
  - Alt plus a top-level menu access key (no Ctrl, Shift or Win), unless a command is bound to that `Alt+X`;
  - a lone Alt press and release (cancelled by a mouse press in the page, so Alt+click is safe);
  - F10, unless bound.
- **How a key is handled.** `EditorKeyRouter` decides without waiting on another thread and sets `Handled`.
  `EditorKeyboard`, on the UI thread, opens the menu or enters menu mode; the action reaches it through
  `UiThreadMailbox`, the ADR 0134 post.
- **What stays with the page.** Every other key: Monaco's Alt bindings, AltGr (Ctrl+Alt), IME, and the chords the
  page forwards through the bridge. So no command fires twice.
- **Focus return.** `EditorKeyboard` remembers whether the page or a WPF element had the keyboard last. If it was the
  page, the active tab's editor gets focus back (`EditorWebView.FocusPage`: WPF focus to the host, then
  `MoveFocus(Programmatic)` on the WebView2 thread) in two cases:
  - when the window is activated again (palette, dialogs, Settings, Alt+Tab);
  - when the menu bar is left.
- **Focus on the host window.** `WM_SETFOCUS` on `WebViewHostWindow` also passes focus to the page.

**[built, folio-72m.36. The routing table and the focus logic are unit tested; real keys and real window activation
are checked by the owner only (ADR 0136 "Not verified")]**

### 6.7 Page-side structure

`src/Folio.Web/src/bridge/` (README.md there is the module guide): `protocol.ts` (the types, source of truth), `catalogue.ts` (`PROTOCOL` constants and the run-time `MESSAGES` table, checked by the compiler against `ProtocolMap`), `envelope.ts` (envelope validation mirroring Core's `EnvelopeCodec`), `transfer.ts` (chunking and reassembly), `text.ts` (`lfSha256`, `toWellFormed`), `monaco.ts` (`fromMonacoChanges`, no Monaco import), `transport.ts` (`WebView2Transport`, `TestTransport`), `guards.ts` (`createBridgeTransport`: origin and top-window checks), `client.ts` (`BridgeClient`: handshake, id counter, pending-request map with timeouts, chunk reassembly, ordered dispatch, `emit`, `on`, `handle`). The page registers its handlers before `connect()`, because the host may send requests right behind its hello reply (`src/host/pageHost.ts`). The typed page-to-host `request()` helper is built (folio-7aq.5, ADR 0235): `link.open`, `content.requestRemote`, `content.readData` (ADR 0310) and `clipboard.pasteImage` (ADR 0245) use it. **[implemented: Vitest `tests/unit/bridge`, Playwright `editor.spec.ts`, `monaco.spec.ts`]**

**Outline panel [implemented, `folio-y2u.2`, ADR 0530, 0531; Vitest `tests/unit/outline`, Playwright `outline.spec.ts`]:** `src/Folio.Web/src/outline/` holds `extract.ts` (headings of a Markdown document through the isolated module's `parse(...).headings`, and of an HTML document through hast-util-from-html; both parsers are lazy chunks; `latex.ts` scans a LaTeX document's sectioning commands, folio-06s.4; no outline for any other language), `outlinePanel.ts` (`OutlinePanel`, a `DocumentObserver` fanned out with the preview by `combineObservers`: debounced rebuild from the live model, closed by default, floating toggle plus Alt+Shift+O, keyboard list) and `navigate.ts` (what a click moves: the Monaco caret and top line, and `LivePreview.revealLine` for Markdown; for LaTeX the editor only (PDF navigation needs SyncTeX, folio-7kw.5); for HTML the editor, then `view.revealPreview` to the host, which scrolls its isolated WebView2 to the n-th `h1`-`h6` with a fixed script, ADR 0533). The host's View > Toggle Outline command (`view.toggleOutline`, no default gesture; an HTML tab in Rendered switches to Split, ADR 0534) reaches the panel through `OutlinePanel.toggleFromHost`. folio-y2u.2 added no bridge message; folio-y2u.7 added these two (M5).

### 6.8 Source of truth and C# generation

Decision **(ADR 0023, shape in ADR 0048)**: TypeScript protocol types are the source. A pinned schema extractor produces a committed JSON Schema; a small in-repo C# generator turns that schema into committed C# records. Round-trip contract tests guard both ends. **[implemented: folio-7aq.1]**

```
src/Folio.Web/src/bridge/protocol.ts             hand-written, one file: ProtocolConstants, Envelope, BridgeError, TransferRef,
                                                 one interface per payload/result, and ProtocolMap
                                                 { "doc.open": {kind, direction, milestone, timeoutMs, payload, result} ... }
  -> pnpm --dir src/Folio.Web run gen:bridge   (ts-json-schema-generator 3.0.0, MIT, devDependency, pinned; then BridgeGen)
src/Folio.Web/src/bridge/generated/bridge.schema.json   committed
  -> dotnet run --project tools/Folio.BridgeGen   (run by the same gen:bridge command)
src/Folio.Core/Bridge/Generated/*.g.cs           committed: BridgeRecords, BridgeEnums (string-literal unions with JSON
                                                 string converters), BridgeConstants (ProtocolConstants), BridgeMessages
                                                 (registry of message types, kind, direction, timeout), BridgeJsonContext
                                                 (System.Text.Json source-generated serializer context)
```

Authoring rules for `protocol.ts`, so the schema stays in the subset BridgeGen supports: exported interfaces with plain properties; string-literal unions only as named exported aliases (they become enums; `@fallback` names the member an unknown value maps to, used for `ErrorCode`); arrays; optional properties; `Record<string, string>` for string maps; `Record<string, unknown>` only for `BridgeError.details`; `unknown` only for `Envelope.payload`; no generics, intersections, non-literal unions or nullable types; integers declared with `type Int = number` carrying `@asType integer` (BridgeGen maps `Int` to `long`, plain `number` to `double`). BridgeGen fails with a clear error on any construct outside the subset rather than guessing (tested). It is 648 lines, above the roughly 500 at which NJsonSchema was named as the fallback; it stays because its output is small and reviewable (ADR 0048).

Why this and not the alternatives:

- **quicktype** (Apache-2.0) can read TypeScript and emit C#, but its general-purpose output for unions and enums is harder to review and to keep stable across versions. **NJsonSchema** (MIT) is the fallback if BridgeGen grows past roughly 500 lines.
- **Hand-mirrored records** drift silently; generation over a deliberately small subset is cheap.

Guards:

1. CI regenerates schema and C# (`pnpm --dir src/Folio.Web run gen:bridge`) and fails if anything under `src/Folio.Web/src/bridge/generated` or `src/Folio.Core/Bridge/Generated` differs from the commit or is untracked (`.github/workflows/ci.yml`).
2. `tests/bridge-contract/` (`valid/`, `invalid.json`, `tolerant/`, `transfer/`, `text/`): golden envelopes per message type and the text cases (CRLF, lone CR, astral-plane characters, multi-cursor, undo, the LF hash), chunk carriers, errors, unknown fields and unknown error codes. Vitest validates each payload against `bridge.schema.json` (Ajv 8.20.0, MIT, dev only); xUnit deserializes each into the generated records, re-serializes, and compares JSON semantically, and applies the text cases to `TextDocument`; Playwright types the editor cases into the real Monaco page. **[implemented]**
3. `graphify affected` on any protocol type before dispatching work that changes it (EXECUTION_PLAN section 2).

### 6.9 Export path: self-contained HTML (SPEC 5.8, M6, folio-u6y.2, ADR 0600 to 0603; HTML documents folio-u6y.5, ADR 0630)

1. **Command.** `file.exportHtml` (File > Export > HTML..., palette "Export to HTML...") runs
   `DocumentTabViewModel.ExportHtmlAsync` for a Markdown or HTML tab: the save-dialog seam asks for a path (title "Export to
   HTML", `<name>.html`; in no-activate mode the shell's path prompt, ADR 0603); choosing the document itself is refused.
2. **Page.** `BridgeSession.ExportHtmlAsync` sends `export.html`. The page's `HtmlExporter` (`src/Folio.Web/src/export/`)
   renders the Monaco model's text again with its own worker and block host in a hidden stage, under the current content
   policy and theme; `prepareContent` cleans an inert copy (app UI, page attributes, anything executable) and turns each
   loadable image into a token; `buildStylesheet` inlines the preview styles, the user's stylesheet (neutralized) and,
   with math, KaTeX's CSS and woff2 fonts as `data:` URLs; `buildExportDocument` writes the file with a closed CSP and no
   script. The live preview is not touched; Raw mode works.
3. **Host.** `Folio.Core.Export.HtmlExportImages` replaces the tokens with `data:` URLs, reading folder images only
   through `DocumentFolderFiles.Resolve` and remote images only when allowed, through `RemoteContentProxies.Images`
   (`EditorHostContext.RemoteImages`); anything else gets `src=""` and is reported. `HtmlExportFile.Write` writes UTF-8
   without BOM atomically (`AtomicFile`) and refuses the source document (also via a hard link).
4. **Tests.** Vitest `tests/unit/export/` (assembly, styles, the XSS corpus through the whole export); Playwright
   `tests/e2e/export.spec.ts` (a Raw-mode export opened offline with every request aborted: images decode, KaTeX fonts
   load from `data:`, diagram/chart/map SVG present); Core `HtmlExportImagesTests`, `HtmlExportFileTests`; ViewModels
   `HtmlExportTests`; FlaUI `ExportHtmlTests`.
5. **HTML documents (ADR 0630).** No page and no bridge: the isolated view (ADR 0400) takes no part. The tab confirms the
   editor's text, then Core `HtmlDocumentExport.AssembleAsync` parses Core's buffer (the text the view shows) with AngleSharp,
   resolves references against the view's own document URL, and embeds stylesheets (`@import` as `data:text/css`), fonts,
   images, media and scripts as `data:` URLs through `ExportResources`: folder files only via `UserContentFiles.Resolve`/`Read`
   (dot names, traversal and links refused), remote files only when the document's remote content is allowed, only public
   addresses, only through the host fetcher (`AppViewModel.AttachHtmlDocumentRemoteFetcher`, wired to
   `RemoteContentProxies.Images`). Scripts follow the view (`DocumentTabViewModel.HtmlScriptsEnabled`, shared with
   `HtmlPreviewSession`): off, every script and handler is removed; on, the page is put in a
   `sandbox="allow-scripts allow-top-navigation-by-user-activation"` `srcdoc` frame. Frames, objects, `<base>`, meta refresh and
   the page's CSP are left out; the file has a closed CSP (no network at all) and is UTF-8. Tests: Core
   `HtmlDocumentExportTests`, `ExportCssTests`; ViewModels `HtmlDocumentExportTests`; Playwright
   `tests/e2e/htmlDocumentExport.spec.ts` (loads the files in `tests/e2e/html-export/`, which the Core test pins to the
   assembler's output for `fixtures/html/export-site`, with every request aborted); FlaUI `ExportHtmlDocumentTests`.

### 6.10 Export to PDF and Print (SPEC 5.8, M6, folio-u6y.1, ADR 0610 to 0612; HTML documents folio-hgo, ADR 0613, 0849)

1. **Commands.** `file.exportPdf` (File > Export > PDF...) and `file.print` (File > Print..., Ctrl+Alt+P) run
   `DocumentTabViewModel.ExportPdfAsync` / `PrintAsync` for Markdown and HTML tabs. A Markdown tab asks the page for the
   export document exactly as 6.9 does; an HTML tab uses Core's `HtmlDocumentExport` (6.9 item 5) with **scripts off**
   whatever the view does (ADR 0613: the print view runs no script and the scripts frame would print as one clipped page;
   the user is told after a PDF when the view runs the page's scripts). **Scripted pages (folio-o6j, ADR 0849):** when the view
   runs the page's scripts and the export removed script elements, `HtmlPreviewSession.PrepareLivePrintAsync` makes the isolated
   view current (typing inside the edit delay is loaded), sets `prefers-color-scheme: light` on it for `print.theme` light, and
   waits for Core's `PrintSettle` (a constant probe in the `folio-print` isolated world every 200 ms plus the view's requests in
   flight; quiet 500 ms, cap 10 s); the request then carries `LivePage` (the view, `IPrintablePage`) and the printer prints the
   view's own `CoreWebView2` (top-level, so paginated) instead of the export; the scheme is removed afterwards. Raw view, a view
   not on screen, paused for size or not loading in time falls back to the scripts-off export with the reason after a PDF.
   Both then hand the file to the shell seam `IDocumentPrinter`
   (`RenderPdfAsync`, `PrintAsync`) with a `PdfPageLayout` built by Core from the `print.*` settings
   (`print.pageSize`, `print.orientation`, `print.marginMm`, `print.backgrounds`, `print.headerAndFooter`, `print.theme`). Backgrounds
   are forced only for a dark Folio export (ADR 0610), never for an HTML page.
   **Print theme (folio-pq3, ADR 0614):** `print.theme` (`light` default | `document`). Light: a Markdown tab sends
   `export.html` with `theme: "light"`; the page's export stage carries `data-folio-theme="light"`, `preview.css` gives it the
   light `--folio-md-*` values (`:root .folio-pane-preview[data-folio-theme=x]` outranks the page's theme rule), and Mermaid
   and Vega read the theme at the block (`render/themeAt.ts`), so diagrams and charts are drawn light while the live preview
   stays dark. Both kinds set `PrintDocumentRequest.PreferLightColorScheme`, and `PrintDocumentView` emulates
   `prefers-color-scheme: light` for that view only (DevTools `Emulation.setEmulatedMedia`, before navigation): an HTML page
   prints its own light variant if it has one; Folio does not restyle it. Export to HTML never asks for a theme.
2. **Engine.** `WebViewDocumentPrinter` (WPF) loads the document in a hidden `PrintDocumentView` on the user-content
   WebView2 environment: no bridge, no host objects, scripts off, document served from memory, every other request
   refused. PDF: `PrintToPdfStreamAsync` then Core `PdfExportFile.Write` (atomic, never the source). Print: the WPF
   `PrintDialog` choices are mapped by `PrintJobChoices` onto `CoreWebView2PrintSettings`, then `PrintAsync`.
3. **Stylesheet.** `@media print` in `src/Folio.Web/src/export/export.css`.
4. **Tests.** Core `PdfExportFileTests`, `PdfPageLayoutTests`, `ExportedThemeTests`, `PrintSettingsTests`; ViewModels
   `PrintExportTests`; Playwright `tests/e2e/exportPrint.spec.ts`; WPF `DocumentPrintingTests`, `PrintJobChoicesTests`;
   FlaUI `ExportPdfTests`. Printing to a physical printer is not tested.

### 6.11 Copy as Rich Text (SPEC 5.8, M6, folio-u6y.3, ADR 0620 to 0622)

1. **Gestures.** In the rendered view the page's `RichCopy` (`src/Folio.Web/src/clipboard/`) takes Ctrl+C (the `copy`
   event: `text/plain` set at once, default prevented) and its own context menu's Copy, and emits `command.invoke`
   `markdown.copyRichText`; File > Copy as Rich Text and the palette run the same command
   (`DocumentTabViewModel.CopyRichTextAsync`, Markdown tabs).
2. **Page.** `BridgeSession.CopyRichSelectionAsync` sends `clipboard.richSelection`. `extractSelection` clones the range
   (clamped to the article, wrapped in its list/table ancestors) into an inert document; `cleanSelection` swaps math and
   diagram blocks for their source (ADR 0621), runs the export's `prepareContent` (image tokens, ADR 0601) and a
   clipboard pass (attribute allowlist, inline styles, Shiki colours); `toRtf` and `toPlainText` write the other forms.
3. **Host.** Core `RichClipboard.BuildAsync` resolves each token again (ADR 0622): folder images through
   `DocumentFolderFiles.Resolve` as `file:` URLs in the HTML and PNG/JPEG pictures in the RTF, remote images as URLs only
   when allowed, the rest as alt text; `CfHtml.Build` writes the "HTML Format" block with exact UTF-8 byte offsets.
   `IClipboard.SetRichTextAsync` (WPF `WpfClipboard`) places HTML Format, RTF and Unicode text in one data object.
4. **Tests.** Vitest `tests/unit/clipboard/richCopy.test.ts` (extraction, cleaning, RTF, text, the XSS corpus over every
   form, gestures, and the paste sample `tests/bridge-contract/clipboard/rich-selection.json`); Playwright
   `tests/e2e/copyRichText.spec.ts`; Core `CfHtmlTests`, `RichClipboardTests`; ViewModels `CopyRichTextTests`; WPF
   `RichClipboardPasteTests` (RichTextBox paste); FlaUI `CopyRichTextTests`.
5. **HTML documents (folio-u6y.8, ADR 0623).** No page cleans for the isolated view, so the host does: `HtmlPreviewView` runs the
   constant `UserContentScripts.ReadSelection` in a fresh DevTools isolated world (page world if refused) for Ctrl+C,
   Ctrl+Insert, its own context-menu Copy or the command; `HtmlPreviewSession.CopyRichSelectionAsync` passes the untrusted
   answer to Core `HtmlSelectionCleaner` (allowlist cleaning, image tokens, `HtmlClipboardRtf`, `HtmlClipboardText`), then
   `RichClipboard.BuildAsync` with `RichClipboardSources.UserContent` (images by `UserContentFiles.Resolve`, image types only).
6. **Pictures of formulas, diagrams, charts and maps (folio-u6y.6, ADR 0621 amendment).** A session attached with an
   `IPreviewPictureSource` (the WPF `EditorWebView`) asks with `pictures: true`. The page (`blockPictures.ts`) lists each drawn,
   wholly visible block with its viewport box (a formula's glyphs, a diagram's drawing), puts placeholders in the HTML and RTF and
   hides the blocks' selection highlight (`data-folio-capturing`). The shell captures the page once (`CapturePreviewAsync`) and
   `PreviewBlockPictures` cuts each box at the capture's own scale (`BlockPictureLimits`: size caps, rounding); Core
   `RichClipboard` puts each PNG as a `data:` URL image (HTML) and `\pngblip` (RTF) with the source as alt text, or the source as
   code when there is no picture; `clipboard.captureDone` releases the page. Nothing is scrolled, resized or re-themed.
7. **Light pictures of every block, off screen (folio-5ct, ADR 0621 second amendment).** With an `IBlockRenderSurface` the session
   also asks `offscreen: true`: the page lists every block with its render source (`renderSource`, `language`) and
   `contentWidth`, and gives a rectangle only to visible blocks of a light page (pictures are always light). Those are cut as in
   item 6; the rest go to `BlockCaptureSurface` (WPF; created on demand, one copy at a time, 10 s per copy, closed after 60 s
   idle), which drives `capture.html` (`src/capture/`: the preview pipeline in the light theme, no bridge, stricter CSP) in
   `WebViewCaptureView`: a WebView2 of the app environment in a never-activated tool window placed off every monitor
   (`CaptureWindowGeometry`, checked with `MonitorFromRect` before each capture). Core `CaptureSurfaceDriver` sends the blocks,
   shows one at a time with a per-step marker colour, and `PreviewBlockPictures.CutShot` keeps a capture only when it shows
   that step's marker. `RichClipboard` takes `BlockPicture` (PNG plus the surface's paste size).

---

### 6.12 Content zoom and interface size (M7, folio-4x5.16, ADR 0734)

- **Content zoom, one per tab:** `DocumentTabViewModel.ContentZoom` (null: follows `editor.zoom`, kept in `DefaultZoom` by
  `AppViewModel`/`WindowViewModel`) and `EffectiveZoom`; saved as the `zoom` view-state blob. Commands `view.zoomIn`,
  `view.zoomOut`, `view.zoomReset` (Ctrl+Plus, Ctrl+Minus, Ctrl+0). `BridgeSession` sends `view.setZoom` and opens documents
  at the tab's zoom; it takes the page's own zoom from `view.state`. `HtmlPreviewSession.Zoom`/`ZoomChanged`/`ReportViewZoom`
  connect the isolated HTML view, which applies it as `CoreWebView2Controller.ZoomFactor`. The page (`EditorSession`) applies one
  zoom to Monaco, the diff editors and the preview pane's children (CSS `zoom`, `views.css`), never to exported HTML.
- **Interface size:** `DisplayScale` (ViewModels) = `display.interfaceScale` × Windows text size (`IWindowsTextScale`, WPF
  `WindowsTextScale` reads `UISettings.TextScaleFactor`) when `display.followWindowsTextSize`, capped at 3.0. WPF
  `InterfaceScaling` puts a `ScaleTransform` at the content of every Folio window; `EditorHostContext.UpdateInterfaceScale`
  passes it to pages for their own bars (`--folio-ui-scale`).

## 7. Threading and async

| Context | Runs | Rules |
|---|---|---|
| WPF UI thread | windows, ViewModels, all WebView2 calls and events | WebView2 must be created and called on its UI thread; all its callbacks arrive there. **[verified: threading model]** Never block it (`.Result`, `.Wait()`, synchronous file I/O): WebView2 completions need the message pump. **[verified]** Never show a modal dialog from inside a WebView2 event handler; post it to the dispatcher. **[verified: reentrancy section]** Use `using (args.GetDeferral())` for async work inside WebView2 events. **[verified]** |
| Core services | threadpool, async | Thread-safe, no UI types. Each document has a single serialized work queue (`Channel` or `SemaphoreSlim`) for edits, saves, reloads and probes, so buffer mutations never race |
| File monitor | `FileSystemWatcher` callbacks (threadpool) | Callbacks only enqueue into a `Channel`; coalescing, probing and hashing run on a dedicated consumer task |
| Search, hashing, LaTeX compile, export | threadpool / external process | Take a `CancellationToken`; "latest wins" operations (compile, auto-reload, search-as-you-type) cancel the previous run through a per-document `CancellationTokenSource` |
| Web page | browser main thread + Monaco workers | Monaco workers are created through Vite's `?worker` imports and `MonacoEnvironment.getWorker` (not `getWorkerUrl`). **[verified: Monaco docs/integrate-esm.md]** Virtual-host mapping covers dedicated worker scripts. **[verified]** Markdown parsing for the live preview runs in a dedicated worker (ADR 0213, `src/render/renderWorker.ts`, folio-7aq.14). Worker bundles resolve `decode-named-character-reference` to its DOM-free entry (ADR 0214) |

Core events reach ViewModels on background threads; ViewModels marshal with `IUiDispatcher`. Bridge flow: `WebMessageReceived` (UI thread) -> origin check and `BridgeEndpoint.ReceiveAsync` (envelope checks, reassembly, handler dispatch in arrival order) -> `BridgeSession` -> response serialized and chunked on a thread-pool thread, then queued in `WebViewBridgeTransport`, which wakes the UI thread with a Win32 post to its own message-only window and posts one message per wake with `PostWebMessageAsJson` (ADR 0134). Do not call `Dispatcher.InvokeAsync`/`BeginInvoke` from a hot cross-thread loop: WPF posts the wake-up while holding the dispatcher lock, and on a saturated machine the UI thread then blocks on that lock (the cause of the 284 ms CI stall, folio-72m.29). The occasional callers (`AutomationHost`, `PrimaryShell`, `WpfUiDispatcher`, `BridgeSession`) are not hot loops. WebView2 environment and controller creation still waits on the UI thread for 20 to 200 ms (up to 705 ms once on a loaded machine); the idle-created spare moves it off the new-tab path but does not remove it (`folio-6oh`, Deferred).

Cancellation and shutdown: app exit cancels a root token, waits briefly for document queues to drain, writes hot-exit snapshots, closes WebView2 controllers, then exits. Hot-exit writes never wait on a WebView (Core already has the text). `SessionStore.Update` only records an immutable snapshot and arms a timer; encoding, hashing and file writes run on the thread pool, one write at a time (section 8.1).

---

## 8. Persistence locations

Core's `AppPaths` service is the only code that knows these paths. All roots can be redirected for tests with `--data-dir <path>` or `FOLIO_DATA_DIR` (both roots then live under that folder as `roaming/` and `local/`, and the Low-integrity root as `locallow/`); FlaUI tests and Folio.Snap always use this so they never touch the user's real data. The table is for Windows; the macOS locations are in the ADR 0026 amendment (folio-kgc.10).

| Data | Location | Why |
|---|---|---|
| `settings.json` (Core schema, live reload on external edit) | `%APPDATA%\Folio\settings.json` | User preferences; roaming is Velopack's recommended place for settings that must survive updates and uninstall **[verified: Velopack "Preserving Files & Settings"]** |
| Custom CSS for rendered view | `%APPDATA%\Folio\styles\preview.css` (one file, ADR 0271) | "Settings folder" from SPEC 4.1; sent to pages via the bridge, never mapped as a host. **[implemented, folio-7aq.11]** `UserStyleStore` watches it (ADR 0273: 256 KiB limit), the `markdown.customCss` setting turns it off, the page applies it as a constructable stylesheet after the built-in ones, and the page CSP and the request filter still refuse what the document may not load (ADR 0272) |
| Session (windows, tabs, view modes, scroll) | `%LOCALAPPDATA%\Folio\State\session.json` | Machine-specific paths and window geometry |
| Recent files and folders | `%LOCALAPPDATA%\Folio\State\recent.json` | Machine-specific paths |
| Hot-exit buffers | `%LOCALAPPDATA%\Folio\HotExit\<sha256>.fhx`, one self-describing, content-addressed file per dirty tab (ADR 0080) | Unsaved work: must survive restarts, updates and crashes; can be large, so not roaming. Written with `AtomicFile` as `<sha256>.pending` and renamed to `.fhx` only after `session.json` references it (ADR 0800 amendment), never rewritten in place, debounced about 1 s after the last update and on shutdown **[implemented: `Folio.Core.Session`, folio-72m.4]** |
| Logs and crash reports | `%LOCALAPPDATA%\Folio\Logs\`, `%LOCALAPPDATA%\Folio\Crash\crash-*.txt`; run marker `%LOCALAPPDATA%\Folio\State\running.json` | Rolling files (SPEC 5.10). Crash reports (at most 10) hold the exception, versions, the buffer flush outcome and the last 200 log lines, no document text; the run marker exists only while Folio runs, so finding it at start means the last run crashed **[implemented: `Folio.Core.Diagnostics`, folio-8gx.3, ADR 0800]** |
| Local history (ADR 0833) | `%LOCALAPPDATA%\Folio\History\`: `blobs\<sha256>` (each distinct content once, exact bytes), `files\<sha256 of the normalized path>.jsonl` (one JSON line per version) with `files\<key>.lock`, and `store.lock` | Not regenerable, so not in `Cache`: kept across updates and uninstall like settings. **[implemented: `Folio.Core.History.HistoryStore`, folio-d64.1.1; capture, panel and settings are folio-d64.1.2 to .5]** Blob first, index line second, under a cross-process reader-writer lock (`store.lock`: records shared, trim/garbage collection and clear exclusive, ADR 0833 addendum); retention 30 days / 200 per file / 1 GiB of blobs, oldest first; deletion only of Folio's own names directly in `blobs` and `files`, never through a link (ADR 0829 rules); failures are statuses, never exceptions |
| Kept versions (ADR 0853) | `%LOCALAPPDATA%\Folio\KeptVersions\<UTC time>-<id>-<file name>` | A version another program wrote during Folio's save, when local history does not hold it. Not regenerable, so not in `Cache`; at most 100 files and 512 MiB, oldest first **[implemented: `KeptVersionStore`]** |
| Issue lists from Eponine (ADR 0882) | `%LOCALAPPDATA%\Folio\IssueLists\<hash of the project id>.json` (list, tag, time of the last check) | Deleted when the source is switched off, at Disconnect, and 30 days after the last check |
| Secrets (ADR 0882) | `%LOCALAPPDATA%\Folio\Secrets\<name>.bin`, encrypted by Windows for the account (`ISecretStore`); today `eponine`: the server's address and Folio's key for it | Never in settings, logs, messages or crash reports |
| Review comments (ADR 0869) | `%LOCALAPPDATA%\Folio\Comments\<sha256 of the normalized path>.json` (one versioned file for each commented document, with `<key>.lock` while there are comments) | The person's own text, so not in `Cache` and without a retention limit. Written by Folio and by `folio mcp`, each change under the document's lock; damaged and newer files are never overwritten **[implemented: `Folio.Core.Comments.CommentStore`; in the app `Folio.ViewModels.Comments`: one `CommentHub` for the process watches the folder (`IFileChangeMonitor.WatchFolderChildren`) and tells the tabs, one `CommentsPanelViewModel` for each tab lists, places and marks them; the panel is `Controls/CommentsPanel.xaml` (folio-d64.6)]** |
| WebView2 user data folders | `%LOCALAPPDATA%\Folio\Cache\WebView2\App`, `...\UserContent` | Regenerable cache |
| Explorer preview handler's log and WebView2 user data | `%USERPROFILE%\AppData\LocalLow\Folio\PreviewHandler\Logs` and `...\WebView2` (`AppPaths.LowIntegrityRoot`, FOLDERID_LocalAppDataLow; ADR 0736 amendment, folio-4x5.18) | Explorer's preview host starts the handler at Low integrity, and a Low process may write only LocalLow. Removed on uninstall, and when the handler is turned off with no handler process running |
| Tectonic binary, its package cache and LaTeX build output | `%LOCALAPPDATA%\Folio\Cache\Tectonic\bin\<version>\` (pinned release, downloaded on first LaTeX compile, ADR 0013), `...\cache\` (`TECTONIC_CACHE_DIR`), `...\builds\<name>-<hash>\{staging,out}\` (one folder per root document, ADR 0202) | Regenerable; nothing is written next to the user's .tex files (SPEC 5.3). Created only when a LaTeX document is compiled **[implemented: folio-7kw.1, folio-7kw.2]** |
| Installed app (Velopack) | `%LOCALAPPDATA%\<packId>\` with `current\` | Velopack replaces `current\` on update and deletes the whole `%LOCALAPPDATA%\{packId}` folder on uninstall **[verified: Velopack docs, "Uninstalling", "How updates work"]** |

Consequence of the Velopack fact: if the packId were `Folio`, the install root would be `%LOCALAPPDATA%\Folio` and an uninstall would delete hot-exit buffers along with the app. So the **packId must not be `Folio`**; this file proposes `FolioApp` (install at `%LOCALAPPDATA%\FolioApp`). Velopack's uninstall hook (`--veloapp-uninstall` / `OnBeforeUninstallFastCallback`) deletes `%LOCALAPPDATA%\Folio\Cache` and the preview handler's `LocalLow\Folio\PreviewHandler` only (the latter since folio-4x5.18). **[implemented, folio-4x5.1, ADR 0700]** packId `FolioApp`; `Folio.Core.Updates.UninstallCleanup` deletes only `Cache` (refuses when the data root would be inside the install root) and `InstallLayout.DataPathsInside` is tested against the default install root. Dev builds use the same data paths as installed builds.

### 8.2 Installer and updates (Velopack, SPEC 5.9, folio-4x5.1, ADR 0700 to 0706)

**[implemented; install, update and uninstall not yet run on a machine: folio-4x5.8]** Release process: `docs/RELEASING.md`.

- **Layers.** `Folio.Core.Updates`: `UpdateFeed` (GitHub Releases of `bbuehne/Folio`, channel `win`, packId `FolioApp`), `UpdatePolicy` (when checks are allowed), `InstallLayout` (is this exe in `<root>\current\` next to `Update.exe`), `UninstallCleanup`. `Folio.ViewModels.Updates`: the `IUpdateService` seam and `UpdateCoordinator` (dialogs, command `app.checkForUpdates`, restart through `AppViewModel.ExitAsync`). `Folio.App.Wpf.Updates`: `VelopackStartup` (hooks) and `VelopackUpdateService` (`UpdateManager` + `GithubSource`, no token).
- **Startup.** `Program.Main` runs `VelopackApp.Build()...Run()` first, but only for install layouts and `--veloapp-*` hook arguments, so dev and test runs never initialize Velopack. Auto-apply on startup is off (a second launch must never kill the primary).
- **Checks.** Only from File > Check for Updates..., or once after startup when `updates.checkOnStartup` is on (default on, owner decision q14). Never with `--data-dir`/`FOLIO_DATA_DIR`, `--automation`, `FOLIO_DISABLE_UPDATES`, or outside an install: then no `UpdateManager` is created.
- **Apply.** Nothing is downloaded before the user chooses. Restart and Update runs the normal exit flow (session and hot exit written, unprotected dirty tabs prompted) and sets the restart flag only if it completes; `Program.Main` hands the update to the updater (`WaitExitThenApplyUpdates`) as its last step after every store is disposed. Install When Folio Closes does the same without restart.
- **Packaging.** `tools/packaging/Pack-Folio.ps1`: self-contained win-x64 publish (web layer included), `vpk pack --framework webview2`, output in `artifacts/` (ignored). CI `package` job: artifact only. `.github/workflows/release.yml`: manual dispatch, draft release only. Unsigned (ADR 0704).
- **Preview handler.** The updater kills processes under `current\`; the preview handler (folio-4x5.4) is out of process and tolerates that (ADR 0706, 0736; section 8.4). `Pack-Folio.ps1` publishes it self-contained to its own folder and merges it beside `Folio.exe` (identical shared files only; the app's `WindowsBase.dll` wins).

### 8.3 Windows integration: file associations, "Open with Folio", `folio` on PATH, first run, make Folio the default (SPEC 5.9, folio-4x5.2, folio-4x5.3, folio-4x5.9, folio-4x5.12, folio-4x5.14, ADR 0720 to 0724, 0731, 0735, 0737)

**[implemented; not yet run in a real install: RELEASING.md 8.1, folio-4x5.8]**

- **Core `Folio.Core.Integration`.** `IRegistryAccess` is the only way to the registry (ADR 0723); `WindowsRegistryAccess` is
  its HKCU implementation (`CurrentUser()` for the app, `ForTests(name)` confined to `HKCU\Software\Folio.Tests\<name>`).
  `FileAssociations` (ProgIDs `Folio.Markdown`/`Folio.Html`, `OpenWithProgids`, `SystemFileAssociations\.ext\shell\Folio.Open`;
  never the extension default, never `UserChoice`; exact removal with empty-key pruning, ADR 0720), and with
  `fileAssociations.folders` the folder verbs `Directory\shell\Folio.Open` (`"%1"`) and `Directory\Background\shell\Folio.Open`
  (`"%V"`), removed the same way (ADR 0737). `PathList`/`UserPath`
  (byte-exact PATH editing, type preserved, ADR 0722). `ShellIntegration` (for one install root: `ApplySettings` = the PATH
  migration then `Apply(associations, folioOnPath)`; `Uninstall`; notifying only on change), `ShellIntegrationPolicy` and
  `ShellIntegrationFollower` (ADR 0724, 0731). PATH follows `shell.folioOnPath` (default off, owner decision q15); an install
  from before the setting keeps its entry (`MigratePathSetting` writes true when the key is not in settings.json and the entry
  is on PATH; `SettingsStore.IsSetInFile` tells the two apart). `FirstRunWelcome` decides what the first-run notice describes and
  when it shows.
  `IShellChangeNotifier` seams `SHChangeNotify` and the `WM_SETTINGCHANGE` broadcast.
- **Paths.** Everything points into `<root>\current\` (ADR 0721): associations start `current\Folio.exe`, PATH holds
  `current\bin`. Velopack replaces `current\` in place, so the paths survive updates; the after-update hook re-applies.
- **Shell.** `VelopackStartup` adds the after-install and after-update hooks and extends the before-uninstall hook;
  `Integration/WindowsShellChangeNotifier` is the real notifier; `Integration/ShellIntegrationStartup` starts the follower in
  `PrimaryShell.Run` only for an installed copy without `--data-dir` or `--automation`. `VelopackApp.OnFirstRun` sets
  `VelopackStartup.IsFirstRun`; after the windows the primary shows the first-run notice (`AppViewModel.ShowFirstRunNotice`:
  `RecoveryNoticeViewModel.ShowFirstRun` in the `Controls/RecoveryBanner` bar, no focus; its button opens Settings on the
  Windows integration page) and opens Getting Started in a read-only tab (ADR 0731 amendment, owner 2026-12-20: the Welcome
  window is gone). Nothing is written to settings; the startup update check follows the saved setting.
- **Help (folio-tdo).** The build copies `docs/USER_GUIDE.md`, `docs/GETTING_STARTED.md` and the pictures the guide shows to
  `<output>\docs\`. Core `Help/HelpDocuments` copies a document byte for byte into `<Cache>\Help` (marked read-only, pictures
  beside it) and ViewModels `Help/HelpViewer` opens that copy in a tab (`AppViewModel.AttachHelp`, `help.userGuide` F1,
  `help.gettingStarted`), so a save never reaches the install folder. `help.keyboardShortcuts` is the command palette with
  `shortcutsOnly`; `help.about` is the shell's choice dialog.
- **Make Folio the default (folio-4x5.14, ADR 0735).** `FileAssociations` also registers Folio as a capable application
  (`Software\RegisteredApplications\Folio` = `Software\Folio\Capabilities`: `ApplicationName`, `ApplicationDescription`,
  `ApplicationIcon`, `FileAssociations\.ext` = ProgID for the enabled types). Core `DefaultApps` reads who opens each type
  (`Check`, read only, via `IAssociationQuery`; `WindowsAssociationQuery` = `AssocQueryStringW` ProgID and `open` executable)
  and holds the page URI `ms-settings:defaultapps?registeredAppUser=Folio`. ViewModels `Integration/DefaultAppViewModel`
  (attached by `AppViewModel.AttachDefaultApp`, shown in Settings) offers once per run (`OfferAtStart`, from
  `PrimaryShell.StartAsync` after the windows and the first-run notice) and re-checks on `Application.Activated` after opening Settings, through
  `Shell/IDefaultAppsLauncher`. App.Wpf: `Controls/DefaultAppBanner` under the menu, `Integration/DefaultAppStartup` (installed
  copies only; the `FOLIO_TEST_DEFAULT_APPS` hook with fakes for test runs). Setting `fileAssociations.askToMakeDefault`.
- **`src/Folio.Cli`** (assembly `folio`, references nothing of Folio): the launcher published NativeAOT to
  `current\bin\folio.exe` by `Pack-Folio.ps1`. GUI subsystem like Folio.exe; `CreateProcessW` of `..\Folio.exe` with the raw
  argument tail, standard handles passed through when redirected, console attached otherwise, waits, returns the exit code
  (ADR 0722). Tests: `tests/Folio.Cli.Tests` with the `tests/Folio.Cli.TestEditor` double, including git.
- **`src/Folio.Setup`** (assembly `Folio-Setup`, references nothing of Folio): `Folio-Setup.exe`, the installer users
  download, published NativeAOT by `Pack-Folio.ps1` with Velopack's Setup embedded. A task dialog asks Install / Cancel;
  Install extracts, verifies and runs Velopack's Setup from a private temp folder and deletes it (ADR 0732). Tests:
  `tests/Folio.Setup.Tests` (no dialog is shown; the run step uses test doubles).

### 8.4 Explorer preview pane for Markdown (SPEC 5.9, folio-4x5.4, ADR 0736)

**[implemented and tested against a test pane through COM; not yet run in Explorer: RELEASING.md 8.1, folio-4x5.8]**

- **Opt-in, per user.** The setting is `shell.explorerPreview` (default off), shown in Settings > Windows integration (ADR 0808).
  - Core `Integration/ExplorerPreviewRegistration` writes, through `IRegistryAccess` (section 8.3):
    - `HKCU\Software\Classes\CLSID\{7AC1DBD7-76AA-48FB-9CFD-C90B0A6ED294}`: name, `DisplayName`, and `LocalServer32` =
      the quoted `<root>\current\Folio.PreviewHandler.exe`.
    - `Software\Classes\.md` and `.markdown`: `ShellEx\{8895B1C6-B41F-4C1C-A562-0D564250836F}` = that CLSID.
    - The per-user `Software\Microsoft\Windows\CurrentVersion\PreviewHandlers` value.
  - An extension whose per-user value names another handler is left alone and reported as `Blocked`.
  - Removal (setting off, uninstall) deletes only values naming Folio's CLSID, then the keys that are left empty.
  - `ShellIntegration.Apply`/`Uninstall` call it, so the follower and the Velopack hooks need nothing new (section 8.3).
- **`src/Folio.PreviewHandler`** (WinExe; references `Folio.Core` and `Microsoft.Web.WebView2.Core` only):
  - `Program`: `-Embedding`, plus `--data-dir`, `--clsid`, `--web-root` and `--idle-seconds` for tests. It sets the current
    directory to its own folder, starts a COM STA, and registers the class object
    (`CoRegisterClassObject(LOCAL_SERVER, MULTIPLEUSE|SUSPENDED)`, then `CoResumeClassObjects`). It exits 60 s after the
    last handler object is released.
  - `StaLoop`: the Win32 message loop, a `SynchronizationContext` posting to a message-only window, and timers.
  - `PreviewHandlerObject`: source-generated COM (`[GeneratedComClass]`). It implements `IPreviewHandler`,
    `IInitializeWithStream`, `IInitializeWithFile`, `IObjectWithSite`, `IOleWindow` and `IPreviewHandlerVisuals`. Every
    method catches every exception and returns an HRESULT.
  - `PreviewSession`, one per Initialize to Unload:
    - It creates the child window `FolioPreviewHandlerHost` in `DoPreview` and follows `SetWindow`/`SetRect`.
    - It reads the content off the STA: the stream on an MTA thread (marshalled), a file on the thread pool, both
      time-boxed.
    - It never blocks the STA.
    - It sets the window properties `Folio.PreviewHandler.Rendered` (sequence number) and `.Fallback` (tests read them).
  - `PreviewContent`: size limit (`largeFile.previewThresholdBytes`; the stream size comes from `IStream::Stat` before
    reading), `DocumentCodec` decoding, and notices for binary, missing and locked files. Files are opened read-only with
    share `ReadWrite|Delete`.
  - `PreviewTheme`: high contrast, then Windows' app mode (`AppsUseLightTheme`; unreadable means light). Folio's `theme`
    setting is not an input: the preview matches the Explorer window around it (owner decision q17, ADR 0736 amendment 2);
    Folio's own windows still follow the setting. Settings are still read for `largeFile.previewThresholdBytes`. Test hook
    `FOLIO_TEST_APPS_USE_LIGHT_THEME` (`1`/`0`), honoured only with `--data-dir`/`FOLIO_DATA_DIR`, stands in for the app
    mode.
  - **Low integrity (folio-4x5.18, ADR 0736 amendment).** Explorer's preview host is Low, and COM starts the server with
    its token. So the server keeps everything it writes in `AppPaths.PreviewHandlerDirectory` =
    `%USERPROFILE%\AppData\LocalLow\Folio\PreviewHandler` (`Logs\preview-handler-*.log`, `WebView2\`). It does this at every
    level; the level is logged at start (`ProcessIntegrity`). Settings are only read, from `%APPDATA%\Folio`.
  - `PreviewWebView`: a WebView2 Core controller with user data folder `<LocalLow>\Folio\PreviewHandler\WebView2`.
    - The app folder is mapped as `app.folio.invalid` with access Deny.
    - A request filter allows only that host and document-folder files (Core `DocumentFolderFiles`).
    - Navigation, frames, new windows, downloads and permissions are refused. No devtools, context menu or script dialogs.
    - It shows `show` messages and waits for `rendered`. On failure or timeout the window paints a plain GDI message. The
      message says what failed and names the log folder. Only a missing runtime is called missing.
- **`Folio.Web` `explorer-preview.html`** (`src/explorerPreview/`) is the editor's `LivePreview` in rendered mode (same
  worker, sanitizer, themes and async blocks). It has no bridge and no remote content. Messages:
  - `show` {seq, theme, text | notice, resourceBase?}, validated by `protocol.ts`.
  - `rendered` {seq, blockErrors}.
- **Packaging.** `Pack-Folio.ps1` publishes it self-contained to `artifacts\publish\preview-handler-<rid>` and merges it
  into the app's publish folder. Shared files must be identical, except `WindowsBase.dll`, where the app's copy is kept.
  It checks the handler's runtime packs, and requires `Folio.PreviewHandler.exe` and `web\explorer-preview.html`.
- **Tests.**
  - Core: registration on the in-memory and test-root registries, plus `ShellIntegration` and the follower.
  - Vitest and Playwright for the page.
  - `tests/Folio.PreviewHandler.Tests`, two kinds:
    - Unit tests: content, theme, messages, command line.
    - Process tests: the real exe as a COM server under a fresh, unregistered CLSID, called through COM's proxies from an
      STA, with an off-screen, non-activating WPF window as the pane. They cover rendering in light and dark
      (screenshots), resize, re-use after Unload, document-folder images, notices, out-of-order calls, a missing page, the
      server being killed mid-preview, idle exit and focus.
    - Low-integrity process tests (folio-4x5.18) reproduce Explorer's setup:
      - The server is started with a Low copy of the test's token (`CreateProcessAsUser`).
      - The data dir's `locallow` folder is labelled Low with icacls.
      - The COM client thread impersonates a Low token, with dynamic cloaking set by `CoInitializeSecurity`. A Medium
        client gets `REGDB_E_CLASSNOTREG` from a Low server.
      - The pane is a Low Win32 window in `tests/Folio.PreviewHandler.TestPane`. A Low process cannot parent a window to a
        Medium one.
      - They check rendering, the settings read and the write locations. They also reproduce the 0.0.8 failure: a WebView2
        folder labelled Medium must produce the new message.
      - The Low launch passes the environment (the Windows mode test hook) as an explicit block to `CreateProcessAsUser`.
  - Process tests never read or change the machine's light/dark mode: `HandlerServer` always sets the test hook (light by
    default).
  - `FOLIO_PREVIEW_HANDLER_UNDER_TEST` points the process tests at a published handler.
- **Owner test, 0.0.8:**
  - Explorer does activate the `LocalServer32` handler and stays stable.
  - The handler then ran at Low integrity and could not write its log or WebView2 folder in `%LOCALAPPDATA%`; that is
    fixed by folio-4x5.18.
  - The fixed handler has not yet been run in Explorer.

### 8.1 Session restore and hot exit (`Folio.Core.Session`, ADR 0080 to 0082)

**[implemented: Core store folio-72m.4; wired into the view models and shell by folio-72m.20, ADR 0100 to 0103; tests `Folio.Core.Tests/Session`, `SessionCoordinatorTests`, `SessionRestoreTests` (FlaUI)]**

- **Model.** `session.json` (schema 1) holds windows in creation order with placement (DIPs plus the monitor's work area, fitted to the current monitors with `WindowPlacement.FitTo`, ADR 0081), the active window, ordered tabs and the active tab. A tab has an id, a path or untitled number, the view mode string, view state (caret, first visible line, bounded opaque blobs such as Monaco's view state), the last known `DiskState`, and a reference to its hot-exit buffer when it was dirty.
- **Buffers.** One `<sha256>.fhx` file per dirty tab: header JSON (encoding, BOM, new-line ending, read-only reason, disk state, sizes) + decoded text + the split CR/LF offsets, so restore rebuilds the identical `TextDocument` and a save after restore writes the same bytes it would have before (SPEC 5.3).
- **Crash safety (ADR 0800 amendment, folio-8gx.12).** A write has four steps: (1) each new buffer is written as `<sha256>.pending` (flushed, atomic); (2) `session.json` is replaced atomically, referencing each buffer by final name, hash and length, with `"bufferCommit": "afterSession"`; (3) each pending file is renamed to `<sha256>.fhx`; (4) unreferenced buffer, pending and temp files are deleted. A kill before step 2 restores the previous session; a kill at or after it restores the new one, with missing `.fhx` files read from their hash-checked `.pending` files. A final `.fhx` file is therefore never newer than the session, so with a marked session no unreferenced buffer is offered back, and no file times are compared. Older unmarked sessions keep the file-time `RecoveredBuffers` rule; a missing or unusable session offers every valid buffer. A buffer whose file now holds exactly its encoded bytes (the user saved before the clean session was written) restores `Clean`. Every kill point is covered by `SessionStoreKillPointTests`.
- **Restore.** `RestoreAsync` never throws for file problems; per tab it returns `Clean`, `DirtyRestored` (with `DiskChange`: unchanged, changed, missing, unknown), `Missing` or `BufferUnavailable`. No buffer that exists at restore is deleted before `CompleteRestore()`.
- **Setting.** With `hotExit` off, files and view state are still restored, no buffers are written, and existing buffers live until the next clean exit (ADR 0082). Tabs whose text is not protected (setting off, size limits, write failure) are listed in `UnprotectedTabIds` so the shell prompts for them on exit.
- **Threading.** `Update` and `HotExitEnabled` never block; writes are serialized on the thread pool; `WriteCompleted` is raised off the UI thread.
- **Restore into view models (ADR 0100).** `SessionCoordinator` (ViewModels) reads every file concurrently, then creates windows and tabs in one UI-thread pass. A restored dirty tab has a baseline only if the file on disk equals what the buffer was based on; a file that changed while Folio was closed marks the tab externally changed so Save asks first. Problems become one notice shown after startup. Restore runs before command-line targets open, so those open in the restored most recent window.
- **View of a newly opened file (folio-4x5.15, ADR 0733).** Restored tabs keep their saved view mode. A file opened from disk (every route ends in `WindowViewModel.LoadIntoNewTabAsync`) starts in `view.defaultMode` (default `rendered`) when its format offers it, else Raw; Markdown and CSV/TSV above `largeFile.previewThresholdBytes` start Raw. Untitled tabs start Raw. Callers that ask for a mode (automation, display `open --view`) set it afterwards; line reveals call `DocumentTabViewModel.ShowEditorForReveal`, which turns Rendered into Split.
- **Snapshots (ADR 0103).** The coordinator observes windows, tabs, active tab, placement, edits and view state and pushes one immutable snapshot per dispatcher turn; the store's debounce (1 s quiet, at most 5 s) bounds disk writes, so a crash loses at most that much.
- **Exit (ADR 0101).** With hot exit on, the final session is written first and only tabs the store could not protect are prompted for; closing the last window is exit; closing one of several windows prompts for that window's dirty tabs. With hot exit off every dirty tab is prompted for first. A cancelled exit resumes updates on a fresh store.
- **Window placement (ADR 0081, 0102).** Stored in DIPs with the monitor's work area and fitted on restore (`WindowPlacementTracker`, `MonitorInterop`); verified for one monitor only (see PROGRESS, known issues).
- **Crash handler (folio-8gx.3, ADR 0800).** `CrashHandler` (WPF shell) hooks `AppDomain.UnhandledException` (fatal: log, crash flush, crash report, log flush, each guarded and time-boxed, never re-entrant), `Dispatcher.UnhandledException` (handled, Folio keeps running, a session write starts at once; 5 within 30 s is fatal and exits 1) and `TaskScheduler.UnobservedTaskException` (logged, observed). `SessionStore.FlushForCrash(timeout)` writes the newest snapshot only if it is newer than the last write and not empty, deletes nothing, never throws; off the UI thread `ShellSession` first asks the UI thread for a fresh snapshot (500 ms at most). `RunMarker` (`State\running.json`) is written at start and deleted after a clean exit; finding it at the next start shows the recovery notice (`RecoveryNoticeViewModel`, `RecoveryBanner`) after restore, with the crash report or that run's log. An editor WebView2 process failure shows the same notice with its own wording. Without a handler (hard kill, power loss, fail-fast) the debounce bounds the loss to about 5 s. Verified by `CrashRecoveryTests` (real processes) and Core/ViewModels unit tests; minidumps are not written.

---

## 9. Single instance, named pipe IPC, CLI (SPEC 5.9)

Components (built in folio-72m.5): `Folio.Core.CommandLine.CommandLineParser` (parse and validate, pure; ADR 0040), `Folio.Core.Ipc.InstanceIdentity`, `SingleInstance` (mutex election + pipe), `InstanceServer` / `InstanceClient` (framed JSON protocol, `IpcProtocol`), App startup glue (WPF, folio-72m.8), the shell's `OpenRequestHandler` (ViewModels/WPF).

- **CLI:** `folio [options] [--] [paths...]` with `--new-window`, `--line N` (applies to the next path, or to the only path when placed last), `--wait`, `--help`, `--version`. Subcommand: `folio mcp [--data-dir <path>]` (see below). Hidden: `--data-dir <path>`, `--automation` (section 10; ADR 0110; exits 2 without a data-dir override, rejected with `--wait`), `--background-primary` (ADR 0150; only with `--data-dir`/`--automation`, not with paths, `--wait` or `--new-window`). Exit codes: 0 success; 1 unexpected internal error; 2 invalid command line; 3 no instance reachable or startable, or a foreign pipe or mutex holds Folio's name (ADR 0041 amendment, `folio-72m.34`); 4 rejected by the primary; 5 `--wait` only: the primary exited, crashed or shut down after acknowledging; 6 `--wait` only: cancelled with Ctrl+C or Ctrl+Break, documents stay open (ADR 0040, 0150); 7 `--ask-open` only: busy (ADR 0881). Paths and `--line` follow ADR 0040 (a hand-written parser, no third-party library). A folder argument opens a notice that folders arrive in a later version (ADR 0181; M5). **[implemented: `CommandLineParser`, `ExitCodes`; `WaitLaunchTests`, `ShellTests`]** The client resolves relative paths against its own working directory and also sends that directory; the primary re-resolves any relative path against it, never against its own.
- **Identity:** `id = hash(user SID + data-dir root + elevation + session id)` (ADR 0027, 0042). Mutex `Folio.<id>` created with `NamedWaitHandleOptions { CurrentUserOnly, CurrentSessionOnly }`, pipe `Folio.<id>`. Including the data dir keeps test instances away from the user's running Folio; including elevation keeps an elevated and a standard Folio of the same user apart (the pipe server also refuses a client of another elevation, see below); the session keeps two logons of the same user apart (pipe names are machine-wide).
- **macOS (ADR 0041 and 0042, amendments, `folio-kgc.5`):** the same election and protocol over a lock file in the data folder (`PrimaryLockFile`) and a Unix socket in the user's cache folder (`CurrentUserPipe.Mac.cs`); both sides check the other's user id, and the session is not part of the identity.
- **Startup race (ADR 0041):** try to take the mutex without waiting (a dedicated thread owns it). Winner: start the pipe server with `FirstPipeInstance | Asynchronous` and become the primary. Pipe security (`Core.Ipc.CurrentUserPipe`, ADR 0041 amendment, folio-72m.33): owner and the only allowed user are the token's user SID; clients check owner and DACL against that SID, and that the process serving the pipe instance (`GetNamedPipeServerProcessId`, then its token) runs as that SID at their own elevation (folio-6rf; anything unreadable fails closed, exit 3), before sending anything; the server identifies each client from its token (identification-level impersonation) after its first message and drops it unless user SID and elevation match its own. `PipeOptions.CurrentUserOnly` is not used because it keys both sides on the token's default owner, which differs between processes of the same user and elevation (e.g. elevated vs started from Git's MSYS2 `sh.exe`). Loser: connect for up to 1 s, else retry the election, until 10 s (exit 3). The kernel decides the race; a crashed primary's mutex is abandoned and taken over. **[verified by tests: 12 in-process and 6 real processes give exactly one primary; FirstPipeInstance throws when the pipe exists]**
- **Foreign or squatted names (ADR 0041 amendments, `folio-72m.34`, `folio-6rf`):** an `UnauthorizedAccessException` from connecting (access denied, the client refusing the pipe's owner/DACL, or the server process not running as the client's user at its elevation) and a `WaitHandleCannotBeOpenedException` from the mutex become `InstanceUnavailableException` at once, with no retry to the deadline; `Program` logs it, prints `folio: <message>` on stderr and exits 3. Nothing is written to a pipe that fails the client check, and a second primary is never created. An interactive launch with no console shows nothing beyond the log (**message box not built, `folio-lt8`, M8**). **Integrity label (`folio-sp0`, M8, ADR 0041 amendment):** the server-process check binds a process id to the pipe, leaving a small time-of-check window; it is closed at the object level: an elevated Folio creates its pipe with a High mandatory label and No-Write-Up (`CreateNamedPipeW` with an SDDL descriptor, never unlabelled), and an elevated client refuses a pipe without that label (`PipeIntegrityException`, exit 3). Non-elevated: no label, no check. Five label tests need an elevated process and run only on the elevated CI runner (skipped with a reason locally). **Verification:** Core tests cover the created pipe's owner/DACL, client refusal of an over-permissive pipe, the server dropping an unidentifiable client, and the user-and-elevation rule with stubs; a real elevated server against a non-elevated client could not be produced locally (UAC), so the elevated behaviour is verified only by the CI run on the elevated runner (the git `core.editor` test).
- **Protocol (ADR 0041):** 4-byte little-endian length + UTF-8 JSON (max 1 MiB), envelope `{v, type, payload}`. `hello {minVersion, maxVersion, clientProcessId}` -> `welcome {version, serverProcessId, capabilities}`; `open {workingDirectory, targets[{path, line?}], newWindow, wait}` -> `opened {requestId}`; with `wait` later `completed {requestId}`; `error {code, message}` at any point. New request types (the Snap commands) are new `type` values announced in `capabilities`; unknown types get `error unknownType`. Core-only, separate from the bridge schema.
- **Foreground:** the shell calls `AllowSetForegroundWindow` for `InstanceClient.ServerProcessId` before forwarding, so the primary can bring its window forward (`Program.cs`). It is skipped in no-activate mode, where the primary never activates either (ADR 0114: `ShellActivation`, `ShowActivated = false`, `WS_EX_NOACTIVATE` on every main window and shell dialog, because WebView2 focuses its child window and would otherwise take the foreground when an editor appears). No-activate is on only with a data-dir override and either `--automation` or `FOLIO_NO_ACTIVATE=1`, never on the real profile. **[built, folio-72m.8; the normal activating path is verified by hand only, not by any test, because every test runs in no-activate mode]** **Quiet start (folio-cat, ADR 0714 amendment):** a background primary `folio mcp` starts gets `--quiet-start`; until the person clicks a Folio window, brings one to the foreground or launches Folio, every window it shows (the restored session included) is shown with `ShowActivated = false` and `WS_EX_NOACTIVATE`, nothing calls `Activate`, maximizing uses `ShellActivation.MaximizeWithoutActivation`, and restore notices wait (`Services/QuietStart.cs`). Tested without no-activate mode by `QuietStartFocusTests`, which fails on a Folio window becoming the foreground window or the active window of its UI thread.
- **Shell glue (folio-72m.8, ADR 0070):** `Program.Main` (own `StartupObject`) parses the CLI before any WPF object or app data exists and writes help and errors to the parent console, then `AppPaths` -> logging -> `SingleInstance`; a secondary forwards and exits with the forwarded code. `PrimaryShell` builds settings, recents, the seams and `AppViewModel`, queues open requests onto the UI thread (accepted = queued), and `WaitTracker` completes `--wait` requests when none of their tabs is open.- **Routing:** the primary's handler opens paths as tabs in the most recently active window (or a new window with `--new-window`), reveals `--line`, and for `--wait` calls `OpenRequest.Completion.Complete()` when the tabs it opened for that request are closed; the waiting client then exits 0. `OpenRequest.ClientDisconnected` tells the shell a waiting client went away.
- **`--wait` never becomes the primary (ADR 0150, `folio-72m.18`).** `Program` routes every `--wait` launch to `SingleInstance.ConnectOrStartPrimaryAsync`: it looks at the identity's mutex without owning it; if no primary exists it starts one in the background with `--background-primary` (same exe and `--data-dir`, via `CreateProcessW` with `bInheritHandles = FALSE`, `DETACHED_PROCESS`, new process group and job breakaway where allowed, git's command-scoped environment variables removed, so a long-lived primary never holds the pipe git waits on), then connects to whichever primary wins (1 s attempts, 30 s deadline) and forwards like any second launch. The background primary restores the session but opens no empty window; if it has no window and no request 60 s after starting it exits. Ctrl+C or Ctrl+Break in the waiting launch (it attaches to the parent console) closes the pipe and exits 6; the primary stops tracking the request and the tabs stay open. A started primary that ends before any primary exists fails the launch fast (exit 3). With a real `git commit` and `core.editor = 'Folio.exe' --wait` the commit finishes when the message tab is closed, whether or not Folio was running, and Folio stays open. **[implemented; `WaitLaunchTests` includes a real `git commit`; Ctrl+C in a real console is not verified, ADR 0150]**
- **`folio --ask-open` (folio-15c4, ADR 0881).** A connector's request to open a project file: one JSON line on standard input, one on standard output, exit codes 0, 2, 3, 4 and 7 (busy). `Program` hands it to `OpenRequests/AskOpenLaunch.cs`; `Core.OpenRequests.AskOpenCommand` checks the form and sends `fileAskOpen` (capability `openRequests`) to the running Folio, and never starts one. There `OpenRequestEndpoint` checks the form again and asks `OpenRequestPromptViewModel` (switch, window, `OpenRequestGate`) for the answer **before anything touches the disk**. Then `ProjectFileCheck` follows links one by one through `IProjectDisk` and never contacts another computer, the bar `OpenRequestBar` asks the person unless the folder is in `connections.openRequestFolders`, the check runs again, and `WindowViewModel.OpenForConnectorAsync` opens the tab without a dialog, HTML with scripts off. No window is activated. **[built; `OpenRequests` tests in Core, `OpenRequestPromptTests`, `OpenRequestUiTests` on CI]**
- **`folio mcp` and the display commands (folio-8mi, ADR 0710 to 0714).** `folio mcp [--data-dir <path>]` (only as the first argument) runs a stdio MCP server in the same exe: `Program.Run` hands it to `Mcp/McpLaunch.cs`, which serves `Folio.Core.Mcp.FolioMcpServer` (official C# SDK `ModelContextProtocol.Core`, low-level `tools/list` and `tools/call` handlers) on the raw stdin/stdout streams with `Console.Out` replaced by a null writer; logs go to files only. The tools (`FolioMcpTools`: `open`, `render_report`, `list_tabs`, `close`, `reveal`; strict schemas; untrusted paths checked by `Core.Ipc.DisplayPaths`) call `IFolioDisplay`; `PipeFolioDisplay` sends one pipe request per call through `DisplayClient`. `list_comments` and `reply_to_comment` (ADR 0869) use `Core.Comments.CommentStore` directly and need no running Folio. Only `open` starts Folio, with the `--wait` mechanism above (`ConnectOrStartPrimaryAsync` + `--background-primary`); the others report "not running". On the pipe the primary announces capability `display` and accepts `displayOpen`, `displayListTabs`, `displayRenderReport`, `displayClose`, `displayReveal`: `DisplayEndpoint` validates, then calls the shell's `Display/DisplayHost`, which probes the file read-only, opens or selects the tab, sets the view, reveals, waits for render-complete like the automation channel (10.1), and reports through `DocumentTabViewModel.RenderReportAsync` and the bridge request `render.report`. Display only: nothing edits, saves or discards; `displayClose` refuses a tab with unsaved changes. No window is activated (ADR 0714: `WindowManager.NewWindowQuietly`, `ShellActivation.Quiet` puts WS_EX_NOACTIVATE on a background window while a command works in it, `RestoreWithoutActivation`). HTML documents are reported as `isolated` (never inspected). **[implemented; Core `DisplayProtocolTests`, `FolioMcpToolsTests`, `FolioMcpServerTests`, `DisplayPathsTests`; FlaUI `McpServerTests` end to end in no-activate mode; the quiet period on the real profile is not covered by a test]**

---

## 10. Testing strategy

All .NET test projects are xUnit v3 on Microsoft.Testing.Platform (ADR 0012). CI (`.github/workflows/ci.yml`, windows-latest) runs: web install, `gen:bridge` drift check, `pnpm run ci` (typecheck, lint, Vitest, build), Playwright, `node --test` for the tools, a Release build with warnings as errors, every `*.Tests` project except UiTests, then `Folio.UiTests` as its own step. A second job on macos-latest runs the Core, ViewModels and Architecture tests (ADR 0012, amendment). A third job builds `Folio.App.Maui` on a Mac and starts it once (`tools/mac/check-start.sh`) and checks that a page in the HTML view reaches nothing on the network (`tools/mac/check-network.swift`).

| Layer | Project / framework | What is tested |
|---|---|---|
| Core | `Folio.Core.Tests` (xUnit); `Folio.Core.IpcTestHost` is a helper exe, not a test project | **Built in M1:** encoding/BOM/EOL detection and round-trip on every fixture variant, buffer edits by line/column, atomic save strategies, settings schema and live reload, recent lists, session and hot exit (including torn writes), logging, CLI parsing, IPC framing, the single-instance race (in process and with real processes through `IpcTestHost`), pipe security, foreign pipes and mutexes, automation protocol, bridge codec, transfers, origin validator, AppPaths redirection. **Built in M3 (folio-e33.1, e33.2):** change monitor on a fake clock, file system and watchers (`Watching/ChangeMonitorEngineTests`, `SelfSaveSuppressionTests`, `FolderWatchTests`, `FileChangeMonitorTests`), real-watcher integration tests in a temp folder (`FileChangeMonitorIntegrationTests`: temp + rename, `File.Replace`, delete + create, bursts, self-save through `DocumentFile`), and the save path's registration (`DocumentFileSelfSaveTests`). **Built in M3 (folio-e33.3, e33.4):** the per-document state machine on a fake clock (`Changes/DocumentChangeStateMachineTests`), the line diff with random LF/CRLF cases (`LineDiffTests`), the monitor engine's fakes feeding the machine (`ChangePipelineTests`: 100-write burst, temp + rename, `File.Replace`, delete + create inside and outside the grace window, rename away, overflow rescan, self-save and an external write right after it, dirty never reloads, line-ending-only, locked file), and a real `FileChangeMonitor` in a temp folder (`ChangePipelineIntegrationTests`) |
| ViewModels | `Folio.ViewModels.Tests` (xUnit, fake seams) | Commands and the registry, close prompts (batched), tab and window semantics, tab moves between windows, session restore and exit flows, autosave with a fake clock, settings view model, command palette ranking, `BridgeSession` routing against a scripted page over a real `BridgeEndpoint` (conflict, resync, flush-hash paths). **Built in M3 (folio-e33.3, e33.4):** external change wiring with a fake change source and clock (`ExternalChangeServiceTests`: watch hashes, self-save announcements, Save As and close, notices and their actions, save asks after Keep mine, grace window, burst, tab moves, restored tabs, auto-reload off), the page-first reload and the keystroke race (`Editor/BridgeSessionReloadTests`), folio-75j (`RestoredTabTests`). **Banner XAML (folio-e33.5):** `Folio.App.Wpf.Tests/ExternalChangeBannerTests` (Fluent light, dark and high contrast brushes, button set per notice, automation peer, Keep mine and Dismiss through the real service on the WPF dispatcher) and five FlaUI tests in `Folio.UiTests/ExternalChangeBannerTests` |
| Architecture | `Folio.Architecture.Tests` (xUnit) | Reference rules (section 1.2) |
| Bridge contract | xUnit + Vitest + Playwright | Golden envelopes and text cases in `tests/bridge-contract/` (section 6.8) |
| Web units | Vitest (`src/Folio.Web/tests/unit`: `bridge`, `editor`, `app`, `tooling`, `markdown`) | Bridge client (timeouts, chunking, origin guard), envelope and transfer codecs, the Monaco session and change mapping, render-state tracker, the Markdown module in the node environment (every fixture, each syntax feature, positions, front matter, slugs, toHast stages, serialize fidelity with the written normalization list, splice), and the live preview (`render`: worker renderer and URL policy, block patching, scroll-map math and scroll sync with fakes, the preview controller with seq dropping, coalescing, threshold and notices; folio-7aq.14). Playwright `preview.spec.ts` covers latency, scroll sync both ways, scroll preservation and render-complete in Rendered and Split |
| Web rendering | Playwright (`msedge` channel) against the built bundle served through `context.route`, `TestTransport` as the host (`tests/e2e`) | The editor page under its real CSP and origin guard, Monaco behaviours (EOL, undo, multi-cursor), no request leaves the app origin; waits on the render-complete marker, never on sleeps. **Snapshots per fixture, light and dark (`snapshots.spec.ts`, `pnpm run test:e2e:update` regenerates the baselines), built in folio-7aq.18, ADR 0320 to 0324** |
| WPF in process | `Folio.App.Wpf.Tests` (xUnit, net10.0-windows, STA threads) | Real WebView2 and real WPF controls inside the test process, in non-activating off-screen windows: lockdown and origin policy, recovery from renderer and browser crashes, suspension, per-tab editors and the live-editor cap, the spare, tab drag rules and tab drop handling, jump list mapping, settings window load, transport ordering, 50 MB `doc.open` and new-tab responsiveness with a UI-thread latency probe and stall sampler (ADR 0092, 0134), memory with 20 tabs. Timing limits (250 ms UI wait) are asserted; the timings themselves are logged |
| Shell | `Folio.UiTests` (FlaUI, net10.0-windows), serial | At least one test per user-facing M1 feature (the map is in `tests/Folio.UiTests/README.md`). It launches the real `Folio.exe` with `--data-dir <temp>` and `FOLIO_NO_ACTIVATE=1`, copies fixtures first, and drives only UI Automation patterns, never real mouse or keyboard input (ADR 0072). `ForegroundGuard` is an assembly-level before/after attribute that fails a test when a window of a Folio started during the run becomes the foreground window (ADR 0114); it polls every 25 ms, so a shorter flash can be missed. A real `git commit` with `core.editor` set to `Folio.exe --wait` runs in `WaitLaunchTests` |
| Visual | `tools/Folio.Snap` | Screenshots per milestone from a JSON manifest (`tools/Folio.Snap/m1.snap.json`), light and dark, inspected by eye, stored in `docs/screenshots/mN/` (ADR 0113). `SnapIntegrationTests` run it from the UI test project |

### 10.1 Render-complete signal

One signal, two consumers:

- **In the page:** every render or editor load gets a `seq`. A tracker counts outstanding async work for that `seq`. For the editor (M1) it is: `pending` when `doc.open` starts; `complete` once the model is set, the saved view state and zoom are restored and two animation frames have passed (ADR 0124). Later milestones add Markdown render, each Mermaid/Vega/KaTeX/Shiki/Leaflet block settling to success or inline error, `img` load/error and `document.fonts.ready`. **[implemented for KaTeX and Shiki blocks, folio-7aq.6, .10, ADR 0260]:** the preview stays `pending` until `AsyncBlockHost` reports every new block of the newest render settled (KaTeX fonts loaded; `pending` and `whenSettled()` are exposed for folio-7aq.18); `img` load/error is waited for (ADR 0320). When the count reaches zero for the newest `seq`, the page sets `document.documentElement.dataset.folioRenderSeq = seq` and `dataset.folioRenderState = "complete"` and sends `view.ready` (M1, editor). With the live preview (M2, ADR 0215) the page is `complete` only when the editor finished the seq and the preview shows the newest version (`PageRenderTracker`); an edit in Rendered or Split makes it `pending` with the same seq until the preview caught up, and the preview reports `render.completed`, which `BridgeSession.IsRenderComplete` (and so Folio.Snap's `automationWaitRendered`) also waits for when the tab is not Raw. A superseded `seq` never reports complete. Before any `doc.open` the empty page reports `complete` for seq 0 after fonts load. `requestAnimationFrame` only runs in a visible page, so a hidden WebView2 does not reach `complete` until it is shown. **[implemented: `renderState.ts`, `renderState.test.ts`; used by every editor test]**
- **Playwright** waits for the `data-folio-render-state="complete"` attribute with the expected `seq`. **[implemented]**
- **Folio.Snap** starts Folio with `--automation` and `--data-dir <temp>` (Folio exits 2 without the override). In that mode the primary's pipe announces the capability `automation` and accepts ten versioned commands (ADR 0110, 0378): `automationOpenWindow`, `automationSetTheme`, `automationWaitRendered`, `automationCapture`, `automationCloseWindow`, `automationQuit`, the two dialog commands `automationCaptureDialog` and `automationDismissDialog` (for the modal restore notice, which has no window id), `automationRunCommand` (runs a command-registry id; Snap's `command` step) and `automationCaptureOwned` (captures an owned window such as Quick Open by AutomationId; Snap's `captureWindow`). Snap rejects a main-window capture whose WPF chrome band is flat, retries once, then fails (ADR 0379). `automationWaitRendered` waits for the shell (window loaded, dispatcher at `ContextIdle`, two composition ticks) and then for every visible `IAutomationSurface`, which each editor registers and which completes on `view.ready` for the newest `doc.open`, then confirms by reading the page's `data-folio-render-state` (ADR 0112, 0130, 0324). Captures use `PrintWindow(PW_RENDERFULLCONTENT)`, cropped to the visible frame, with the WebView2 image pasted over its element, repeated until two consecutive images match (ADR 0111); the PNGs are written under the data dir and Snap moves them. **[implemented: `AutomationCaptureTests`, `SnapManifestTests`, `SnapIntegrationTests`]** **Not built:** the mirror of render state into a UI Automation property on the status bar's render-status element (ADR 0110 left it to `folio-7aq.18`; the FlaUI tests wait on UIA text and window state instead), and the originally sketched `openFixture` command (replaced by `automationOpenWindow`). **[intent: the UIA property]**

---

## 11. Open decisions -> ADRs

Each item below is a judgment call made in this file. `folio-53h.5` records them as ADRs with status "Accepted (revisit)" unless noted.

1. **Buffer ownership:** Core holds the authoritative document; the Monaco model is the single in-page linearization point; host edits go through `doc.applyEdits` with `baseVersion` and `conflict`.
2. **Edit protocol in line/column (UTF-16) ranges** with per-line terminators in Core; dominant EOL for new lines; LF-normalized hash check before every save.
3. **Undecodable or non-round-trippable files open read-only** (open-time re-encode check).
4. **Virtual host names:** `app.folio.invalid`, `doc-<hash>.folio.invalid` (DenyCors), `<hash>.folio-user.invalid` (Deny).
5. **Per-tab WebView2, lazily created, one pre-warmed spare, suspend hidden tabs;** hibernation only if measurement demands it. Outcome (M1): built, with a live-editor cap of 8 (owner q5); ADR 0018, 0130.
6. **Tab tear-off:** recreate the editor in the target window from Core state, losing the page's undo history; reparenting the WebView2 was not tried (ADR 0130, 0140).
7. **Separate user data folder (not a profile) for user content,** as SPEC 5.6 requires.
8. **Remote content in user HTML:** blocked by default with the same one-click bar as Markdown (SPEC is silent; agent HTML often uses CDNs, so revisit after use).
9. **Vega relative data through the bridge** (`content.readData`, planned as `fs.readRelative`) instead of `Allow` CORS on the document host (ADR 0022, 0310).
10. **Bridge codegen:** TS types -> ts-json-schema-generator -> in-repo `Folio.BridgeGen` -> committed C# records; CI diff check; golden contract fixtures.
11. **Message size cap 1 MiB with chunked transfers** (envelope-level carrier, 128 Ki-unit chunks, ADR 0045); shared buffers only if measurement requires (not needed at 50 MB).
12. **Keyboard shortcuts:** Core owns keybindings; the page forwards app chords via `command.invoke`.
13. **Persistence split:** settings and styles roaming; session, recent, hot exit, logs, caches local; `--data-dir`/`FOLIO_DATA_DIR` override.
14. **Velopack packId not `Folio`** (`FolioApp`, built in folio-4x5.1) so uninstall cannot delete `%LOCALAPPDATA%\Folio`; uninstall hook clears only `Cache`. Packaging, update checks and apply: ADR 0700 to 0706, section 8.2.
15. **Single-instance identity includes data dir and elevation.**
16. **Folio.Snap automation channel** on the instance pipe behind `--automation`, plus a UIA render-status property.
17. **Architecture enforcement** by `net10.0` targets plus a reflection test (no third-party architecture library). The graphify path check was dropped as a gate in M0 (it cannot prove absence; see 1.2).
18. **Markdown module isolation** enforced by ESLint `no-restricted-imports` and node-environment tests; WYSIWYG edits splice serialized blocks by source position. Plugin set, syntax and hast stages: ADR 0210, 0211, 0212.
19. **Save replace strategy:** temp file + `File.Replace` with backup, in-place fallback (ADR 0031, built in `folio-72m.1`).
20. **Markdown parse on main thread vs worker:** measured in `folio-7aq.4`; the preview parses in a dedicated worker (ADR 0213).
21. **Bridge, WebView2 hosting and Monaco moved into M1** (owner decision q2, 2026-12-09): status **Accepted**, not "revisit".
