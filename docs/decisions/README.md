# Architecture decision records

Why Folio is built the way it is. One file per decision, `NNNN-kebab-title.md`,
using [0000-adr-template.md](0000-adr-template.md). Rules are in
[ADR 0001](0001-record-decisions-as-adrs.md).

Status meanings:

- **Accepted**: the owner decided it, or SPEC.md fixes it.
- **Accepted (revisit)**: an agent's judgment call (SPEC 9.3); the owner should review it.
- **Proposed**: deferred to the named Beads task.
- **Superseded by NNNN**: replaced; kept for history.

## Index

| No. | Title | Status | Date |
|---|---|---|---|
| [0001](0001-record-decisions-as-adrs.md) | Record decisions as ADRs in docs/decisions | Accepted | 2026-12-09 |
| [0002](0002-github-repo-private-mit.md) | Repository: GitHub bbuehne/Folio, private, MIT license | Accepted | 2026-12-09 |
| [0003](0003-bridge-webview2-monaco-in-m1.md) | Bridge, WebView2 hosting and Monaco move into M1 | Accepted | 2026-12-09 |
| [0004](0004-dotnet-sdk-pin.md) | Pin the .NET SDK with global.json (10.0.405 since 2026-12-20, latestPatch, no prerelease) | Accepted (revisit) | 2026-12-09 |
| [0005](0005-analyzer-baseline.md) | Analyzer baseline: AnalysisLevel=latest, AnalysisMode not Recommended (yet) | Accepted (revisit) | 2026-12-09 |
| [0006](0006-byte-exact-fixtures.md) | Keep the fixture corpus byte-exact in git and in editors | Accepted | 2026-12-09 |
| [0007](0007-graphify-output-in-git.md) | Ignore graphify-out/ except GRAPH_REPORT.md | Accepted (revisit) | 2026-12-09 |
| [0008](0008-markdown-pipeline-unified.md) | Markdown pipeline: unified / remark / rehype, not markdown-it | Accepted | 2026-12-09 |
| [0009](0009-velopack-installer.md) | Installer and updates: Velopack | Accepted | 2026-12-09 |
| [0010](0010-velopack-packid-not-folio.md) | Velopack packId must not be "Folio"; uninstall clears only the cache | Accepted (revisit) | 2026-12-09 |
| [0011](0011-pnpm-for-web-layer.md) | pnpm as the package manager for Folio.Web | Accepted (revisit) | 2026-12-09 |
| [0012](0012-test-stack.md) | Test stack: xUnit v3 on MTP, Vitest, Playwright, FlaUI | Accepted | 2026-12-09 |
| [0013](0013-tectonic-acquisition.md) | Tectonic: download a pinned release on first use, verify SHA-256 | Accepted (0201) | 2026-12-09 |
| [0014](0014-core-owns-document-buffer.md) | Core owns the authoritative document; Monaco is the in-page linearization point | Accepted (revisit) | 2026-12-09 |
| [0015](0015-line-column-edit-protocol.md) | Edit protocol in line/column ranges; per-line terminators in Core; hash check before save | Accepted (revisit) | 2026-12-09 |
| [0016](0016-non-round-trip-files-read-only.md) | Files that do not round-trip open read-only | Accepted (revisit) | 2026-12-09 |
| [0017](0017-virtual-host-names.md) | Virtual host names under .invalid, with minimal access kinds | Accepted (revisit) | 2026-12-09 |
| [0018](0018-per-tab-webview2.md) | One WebView2 per tab, created lazily, with a spare and suspension (spare measured and built, amended 2026-12-10) | Accepted (revisit) | 2026-12-09 |
| [0019](0019-tab-tear-off-webview2.md) | Tab tear-off: try reparenting the WebView2, fall back to recreating from Core | Accepted (revisit) | 2026-12-09 |
| [0020](0020-separate-udf-for-user-content.md) | Separate WebView2 user data folder (not a profile) for user content | Accepted | 2026-12-09 |
| [0021](0021-remote-content-in-user-html.md) | Remote content in user HTML: blocked by default, one-click allow per document | Accepted (revisit) | 2026-12-09 |
| [0022](0022-vega-relative-data-via-bridge.md) | Vega relative data files are read through the bridge, not CORS | Accepted (revisit); built as `content.readData` by 0310 | 2026-12-09 |
| [0023](0023-bridge-codegen.md) | Bridge protocol: TypeScript types are the source; C# records are generated | Accepted (revisit) | 2026-12-09 |
| [0024](0024-bridge-message-size-and-chunking.md) | Bridge messages capped at 1 MiB; larger payloads are chunked | Accepted (revisit) | 2026-12-09 |
| [0025](0025-keybindings-owned-by-core.md) | Core owns keybindings; the page forwards app shortcuts | Accepted (revisit) | 2026-12-09 |
| [0026](0026-persistence-locations.md) | Persistence: settings roaming, state and caches local, one override for tests | Accepted (revisit) | 2026-12-09 |
| [0027](0027-single-instance-identity.md) | Single-instance identity includes user, data dir and elevation | Accepted (revisit) | 2026-12-09 |
| [0028](0028-snap-automation-channel.md) | Folio.Snap drives the app over the instance pipe behind --automation | Accepted (revisit) | 2026-12-09 |
| [0029](0029-architecture-enforcement.md) | Layering is enforced by target frameworks and a reflection test | Accepted (revisit) | 2026-12-09 |
| [0030](0030-markdown-module-isolation.md) | Isolated Markdown module; WYSIWYG edits splice serialized blocks by source range | Accepted (revisit) | 2026-12-09 |
| [0031](0031-save-replace-strategy.md) | Save replace strategy: temp file + File.Replace with backup, in-place fallback | Accepted (revisit) | 2026-12-09 |
| [0032](0032-markdown-parse-thread.md) | Markdown parsing on the main thread vs a Web Worker: deferred to folio-7aq.4 | Superseded by 0213 | 2026-12-09 |
| [0033](0033-repo-public-before-m7-update-feed.md) | Make bbuehne/Folio public before M7; Velopack updates from its GitHub Releases (owner q3, amends 0002) | Accepted | 2026-12-09 |
| [0034](0034-encoding-detection-and-document-model.md) | Encoding detection, binary refusal, Windows-1252 fallback and the line model | Accepted (revisit) | 2026-12-09 |
| [0040](0040-cli-grammar-and-exit-codes.md) | Command-line grammar (`--line` binding, `--`, errors) and exit codes 0-5 | Accepted (revisit) | 2026-12-09 |
| [0041](0041-single-instance-protocol-and-election.md) | Single-instance election by mutex; pipe protocol v1 with hello/welcome and capabilities (refines 0027) | Accepted (revisit) | 2026-12-09 |
| [0042](0042-instance-identity-includes-session.md) | Instance identity also includes the logon session; mutex scoped by NamedWaitHandleOptions (refines 0027) | Accepted (revisit) | 2026-12-09 |
| [0045](0045-bridge-transfer-envelope-chunking.md) | Bridge transfers: envelope-level chunking, 128 Ki chunks, ordered delivery (amends 0024) | Accepted (revisit) | 2026-12-09 |
| [0046](0046-bridge-validation-split-and-well-formed-strings.md) | Bridge validation: the host checks payloads, the page checks envelopes; strings are well-formed | Accepted (revisit) | 2026-12-09 |
| [0047](0047-bridge-origin-validator-rules.md) | Bridge origin check: exact app origin, printable ASCII, two parsers must agree | Accepted (revisit) | 2026-12-09 |
| [0048](0048-bridge-protocol-shape-and-codegen-layout.md) | Bridge v1 protocol shape and codegen layout (deviations from ARCHITECTURE 6.6 to 6.8) | Accepted (revisit) | 2026-12-09 |
| [0049](0049-doc-changed-uses-monaco-change-semantics.md) | doc.changed carries Monaco's change list: old ranges, one batch | Accepted (revisit) | 2026-12-09 |
| [0050](0050-settings-schema-and-defaults.md) | Settings schema: sections, defaults, versioning, additive growth | Accepted (revisit) | 2026-12-09 |
| [0051](0051-settings-file-read-write-contract.md) | Settings file: tolerant read, key-level atomic write, never overwrite a broken file | Accepted (revisit) | 2026-12-09 |
| [0052](0052-settings-live-reload-watcher.md) | Settings live reload: directory watcher, debounce, hash guard | Accepted (revisit) | 2026-12-09 |
| [0055](0055-logging-mel-with-in-house-rolling-file-sink.md) | Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink | Accepted (revisit) | 2026-12-09 |
| [0058](0058-recent-lists-limits-pins-and-trimming.md) | Recent lists: 20 files, 10 folders, pins are exempt from the limit | Accepted (revisit) | 2026-12-09 |
| [0059](0059-recent-path-identity.md) | Recent path identity: normalized, case-insensitive, no disk access | Accepted (revisit) | 2026-12-09 |
| [0060](0060-recent-file-persistence.md) | recent.json: coalesced atomic writes, corrupt file replaced on next write, last writer wins | Accepted (revisit) | 2026-12-09 |
| [0061](0061-recent-prune-unknown-keeps-entry.md) | Pruning: explicit, off the caller's thread, "unknown" keeps the entry | Accepted (revisit) | 2026-12-09 |
| [0062](0062-viewmodel-base-communitytoolkit-mvvm.md) | View model base types: CommunityToolkit.Mvvm 8.4.2 | Accepted (revisit) | 2026-12-09 |
| [0063](0063-tab-window-app-view-model-semantics.md) | Tab, window and app view model semantics | Accepted (revisit) | 2026-12-09 |
| [0064](0064-command-registry-and-gestures.md) | Command registry and gesture strings | Accepted (revisit) | 2026-12-09 |
| [0070](0070-shell-startup-and-open-request-routing.md) | Shell startup, open-request routing and `--wait` in the WPF shell | Accepted (revisit) | 2026-12-09 |
| [0071](0071-wpf-fluent-theme-and-theme-service.md) | WPF Fluent theme without Mica; how IThemeService resolves the theme | Accepted (revisit) | 2026-12-09 |
| [0072](0072-shell-ui-testing-without-foreground-input.md) | Shell UI tests never send real input to the foreground window | Accepted (revisit) | 2026-12-09 |
| [0080](0080-session-and-hot-exit-store.md) | Session and hot exit: content-addressed buffers, buffers before session, cleanup last | Accepted (revisit) | 2026-12-09 |
| [0081](0081-window-placement-in-session.md) | Window placement stored in DIPs with its work area, fitted on restore | Accepted (revisit) | 2026-12-09 |
| [0082](0082-hot-exit-setting-off.md) | Turning hot exit off keeps existing buffers until the next clean exit | Accepted (revisit) | 2026-12-09 |
| [0090](0090-webview2-app-page-hosting-and-lockdown.md) | WebView2 app-page hosting: one lazy environment, per-tab lockdown, recovery from Core | Accepted (revisit) | 2026-12-09 |
| [0091](0091-suspended-pages-resume-before-host-messages.md) | Messages to a suspended page: resume first, suspend again after a quiet period | Accepted (revisit) | 2026-12-09 |
| [0092](0092-50mb-doc-open-through-webview2-and-pre-monaco-page.md) | 50 MB doc.open through real WebView2 meets "no freeze" with chunking; pre-Monaco page host | Accepted (revisit) | 2026-12-09 |
| [0110](0110-automation-channel-protocol.md) | Automation channel: six versioned pipe commands, only with --automation and a data-dir override | Accepted (revisit) | 2026-12-09 |
| [0111](0111-window-capture-printwindow.md) | Window capture: PrintWindow, cropped to the visible frame, web surface overlays, captured until stable | Accepted (revisit) | 2026-12-09 |
| [0112](0112-render-complete-contract-automation-surface.md) | Render-complete for automation: shell idle now, IAutomationSurface for web views | Accepted (revisit) | 2026-12-09 |
| [0113](0113-folio-snap-cli-and-manifest.md) | Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot | Accepted (revisit) | 2026-12-09 |
| [0114](0114-no-activate-mode-for-automation-and-tests.md) | No-activate mode: automation and UI test runs never take the foreground | Accepted (revisit) | 2026-12-09 |
| [0130](0130-tab-editor-hosting-and-live-editor-cap.md) | Tab editors: one panel per window, created on first show, 8 live (owner q5), moves recreate, spare built (amended 2026-12-10, folio-72m.27) | Accepted; cap by owner (q5) | 2026-12-09 |
| [0131](0131-bridge-session-keeps-core-and-the-page-in-step.md) | BridgeSession: one ApplyEdits per doc.changed, host echo, reopen from Core when out of step | Accepted (revisit) | 2026-12-09 |
| [0132](0132-flush-and-hash-check-before-every-save.md) | Every save flushes the page and checks the LF hash; on mismatch the editor wins and nothing is saved | Accepted (revisit) | 2026-12-09 |
| [0133](0133-one-build-id-for-host-and-page.md) | One build id (version + commit) stamped into Folio.exe and the editor bundle | Accepted (revisit) | 2026-12-09 |
| [0134](0134-wake-the-ui-thread-without-the-dispatcher-lock.md) | Wake the UI thread without the dispatcher lock: transport posts and the latency probe | Accepted (revisit) | 2026-12-10 |
| [0150](0150-wait-launch-starts-a-background-primary.md) | A `--wait` launch never becomes the primary: it starts a background primary (no inherited handles) and waits as a client; exit 6 on Ctrl+C | Accepted (revisit) | 2026-12-10 |
| [0165](0165-command-palette-in-the-wpf-shell.md) | Command palette: a WPF window over the registry, logic in Folio.ViewModels, subsequence ranking, new default shortcuts | Accepted (revisit) | 2026-12-10 |
| [0170](0170-view-modes-raw-rendered-split.md) | View modes Raw/Rendered/Split: the host owns the mode, `view.setMode`, the page lays out, toolbar | Accepted (revisit) | 2026-12-10 |
| [0180](0180-read-only-attribute-is-file-state.md) | The Windows read-only attribute is file state, shown from the first paint | Accepted (revisit) | 2026-12-09 |
| [0181](0181-folders-open-in-a-later-version.md) | A folder on the command line says folders open in a later version | Superseded by 0525 | 2026-12-09 |
| [0182](0182-prune-recent-list-after-first-paint.md) | Prune the recent list after first paint, on the thread pool | Accepted (revisit) | 2026-12-09 |
| [0183](0183-selected-tab-style.md) | The shell draws the document tab: accent bar, fill and primary text when selected | Accepted (revisit) | 2026-12-09 |
| [0184](0184-taskbar-jump-list.md) | Taskbar jump list from the recent store, applied through a seam | Accepted (revisit) | 2026-12-09 |
| [0200](0200-latex-out-of-the-initial-release.md) | LaTeX is out of the initial release | Superseded in scope by 0201 | 2026-12-10 |
| [0201](0201-latex-back-in-scope.md) | LaTeX is back in scope (Tectonic on first use, pdf.js) | Accepted | 2026-12-16 |
| [0202](0202-latex-compile-service.md) | LaTeX compile service: build folder, untrusted mode, root detection, debounce, timeouts | Accepted (revisit) | 2026-12-16 |
| [0203](0203-pdf-view-pdfjs.md) | PDF view: pdf.js in the user-content WebView2, a narrow message channel, consent before the first download | Accepted (revisit) | 2026-12-16 |
| [0210](0210-markdown-plugin-set.md) | Markdown module plugin set: maintained remark packages, small in-repo extensions where none exist | Accepted (revisit) | 2026-12-10 |
| [0211](0211-sub-sup-mark-abbr-syntax.md) | Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off | Accepted (revisit) | 2026-12-10 |
| [0212](0212-markdown-hast-stages-positions-and-sanitizer-seam.md) | Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam | Accepted (revisit) | 2026-12-10 |
| [0213](0213-markdown-parse-in-a-worker.md) | Markdown parsing runs in a dedicated Web Worker for the live preview (supersedes 0032) | Accepted (revisit) | 2026-12-10 |
| [0214](0214-live-preview-worker-coalescing-and-block-patching.md) | Live preview: render worker, coalesced renders and keyed block patching (measured latency) | Accepted (revisit) | 2026-12-10 |
| [0215](0215-render-completed-render-state-and-preview-threshold.md) | `render.completed`, the page render state with a preview, and the preview size threshold | Accepted (revisit) | 2026-12-10 |
| [0216](0216-interim-preview-link-and-image-policy.md) | Interim preview link and image policy until sanitization and remote content land | Superseded by 0230-0234 | 2026-12-10 |
| [0217](0217-scroll-sync-and-preview-scroll-preservation.md) | Bidirectional scroll sync and preview scroll preservation | Accepted (revisit) | 2026-12-10 |
| [0220](0220-encoding-commands-reopen-and-save-with-encoding.md) | Encoding commands: Reopen with Encoding and Save with Encoding | Accepted (revisit) | 2026-12-10 |
| [0221](0221-line-ending-conversion-and-doc-setoptions-eol.md) | Line-ending conversion and the page's model EOL (`doc.setOptions.eol`) | Accepted (revisit) | 2026-12-10 |
| [0222](0222-status-bar-word-count-render-state-and-clickable-items.md) | Status bar: word count, render status and clickable items | Accepted (revisit) | 2026-12-10 |
| [0230](0230-preview-sanitization-in-the-worker-and-the-page.md) | Preview sanitization runs in the render worker and again in the page (DOMPurify) | Accepted (revisit) | 2026-12-10 |
| [0231](0231-preview-style-attribute-and-containment.md) | The `style` attribute in the preview: property and function allowlists, and paint containment | Accepted (revisit) | 2026-12-10 |
| [0232](0232-preview-links-through-the-host.md) | Preview links go to the host as `link.open`; relative links open in Folio | Accepted (revisit) | 2026-12-10 |
| [0233](0233-document-folder-images-served-by-the-request-filter.md) | Document-folder images are served by the request filter, not a virtual host mapping | Accepted (revisit) | 2026-12-10 |
| [0234](0234-remote-content-bar-setting-and-network-enforcement.md) | Remote images: blocked by default, a per-document bar, a global setting, enforced in three places | Accepted (revisit); amended by 0310, 0407 | 2026-12-10 |
| [0235](0235-content-policy-bridge-messages-and-page-requests.md) | Content policy bridge messages and the page's typed `request()` | Accepted (revisit) | 2026-12-10 |
| [0240](0240-markdown-emphasis-toggle.md) | Markdown emphasis toggle (Ctrl+B / Ctrl+I) | Accepted (revisit) | 2026-12-10 |
| [0241](0241-ctrl-k-link-binding-and-chord-prefix.md) | Ctrl+K link binding and the Monaco chord prefix | Accepted (revisit) | 2026-12-10 |
| [0242](0242-markdown-link-and-paste-url-rules.md) | Markdown link and paste-URL rules | Accepted (revisit) | 2026-12-10 |
| [0243](0243-markdown-table-formatter-and-editor-action.md) | Markdown table formatter and the editor.action event | Accepted (revisit) | 2026-12-10 |
| [0244](0244-paste-image-host-saves-asset.md) | Paste image: the host reads the clipboard and saves the asset | Accepted (revisit) | 2026-12-10 |
| [0245](0245-page-to-host-request-helper.md) | Minimal page-to-host request helper | Accepted (revisit) | 2026-12-10 |
| [0250](0250-csv-tsv-parsing-rules.md) | CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser | Accepted (revisit) | 2026-12-10 |
| [0251](0251-table-header-row-and-column-sorting.md) | Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation | Accepted (revisit) | 2026-12-10 |
| [0252](0252-table-worker-row-cap-and-render-state.md) | Table view: parse in a worker, cap rows, reuse the preview's render state | Accepted (revisit) | 2026-12-10 |
| [0253](0253-table-scroll-sync-by-source-line.md) | Table view: scroll sync by source line, off while sorted | Accepted (revisit) | 2026-12-10 |
| [0260](0260-async-block-seam-and-scoped-sanitization.md) | Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page | Accepted (revisit) | 2026-12-10 |
| [0261](0261-inline-math-dollar-rules.md) | Inline math: Pandoc's dollar rules, so prices are not math | Accepted (revisit) | 2026-12-10 |
| [0262](0262-katex-options-and-math-scope.md) | KaTeX options, HTML-only output, the math scope allowlist and error boxes | Accepted (revisit) | 2026-12-10 |
| [0263](0263-katex-fonts-bundled-ofl.md) | KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1 | Accepted (revisit) | 2026-12-10 |
| [0264](0264-shiki-engine-themes-and-limits.md) | Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits | Accepted (revisit) | 2026-12-10 |
| [0265](0265-shiki-grammar-set-and-licenses.md) | Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded | Accepted (revisit) | 2026-12-10 |
| [0266](0266-code-block-copy-button-and-line-numbers.md) | Code blocks: copy button through the async clipboard, one page-wide line-number toggle | Accepted (revisit) | 2026-12-10 |
| [0270](0270-rendered-themes-and-the-folio-md-variable-contract.md) | Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast | Accepted (revisit) | 2026-12-10 |
| [0271](0271-user-preview-stylesheet-location-delivery-and-setting.md) | The user's preview stylesheet: `styles\preview.css`, a watched store, `theme.customCss`, `markdown.customCss` | Accepted (revisit) | 2026-12-10 |
| [0272](0272-user-stylesheet-security-model.md) | The user's stylesheet and the security model: restyle yes, network no | Accepted (revisit) | 2026-12-10 |
| [0273](0273-user-stylesheet-size-limit-encoding-and-failures.md) | The user's stylesheet: 256 KiB limit, UTF-8, last good kept on failure | Accepted (revisit) | 2026-12-10 |
| [0274](0274-preview-stylesheet-variable-names-and-the-first-party-contract.md) | The `--folio-md-*` variables are the contract between preview stylesheets | Accepted (revisit) | 2026-12-10 |
| [0280](0280-task-marker-offsets-from-the-worker.md) | Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`) | Accepted (revisit) | 2026-12-10 |
| [0281](0281-task-toggle-is-one-monaco-edit.md) | A task toggle is one Monaco edit, verified against the buffer | Accepted (revisit) | 2026-12-10 |
| [0282](0282-task-checkbox-enabling-focus-and-read-only.md) | When a task checkbox is clickable, and how it behaves | Accepted (revisit) | 2026-12-10 |
| [0283](0283-task-toggle-test-coverage-and-uia.md) | Task toggle tests: what is covered where | Accepted (revisit) | 2026-12-10 |
| [0284](0284-link-fragments-reveal-the-heading.md) | A relative link's `#fragment` reveals the heading, through `editor.action` | Accepted (revisit) | 2026-12-10 |
| [0290](0290-mermaid-runs-on-the-page-lazily-one-at-a-time.md) | Mermaid runs on the page, loaded lazily, one diagram at a time | Accepted (revisit) | 2026-12-10 |
| [0291](0291-mermaid-scope-allowlist-and-style-element.md) | The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>` | Accepted (revisit) | 2026-12-10 |
| [0292](0292-mermaid-document-configuration-allowlist.md) | What a document may configure in Mermaid | Accepted (revisit) | 2026-12-10 |
| [0293](0293-mermaid-theme-from-folio-md-variables.md) | Mermaid colours from `--folio-md-*`, drawn again on a theme change | Accepted (revisit) | 2026-12-10 |
| [0294](0294-mermaid-no-html-labels-no-foreignobject.md) | Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject` | Accepted (revisit) | 2026-12-10 |
| [0295](0295-mermaid-bundle-licenses-elk-and-katex-stubs.md) | Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed | Accepted (revisit) | 2026-12-10 |
| [0300](0300-charts-rendered-to-svg-in-a-worker-json-specs-only.md) | Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only | Accepted (revisit) | 2026-12-10 |
| [0301](0301-charts-no-eval-no-network-refusing-loader.md) | Charts: no eval, no network, a refusing loader | Accepted (revisit) | 2026-12-10 |
| [0302](0302-charts-vega-scope-allowlist-and-ids.md) | Charts: the vega scope allowlist and per-chart ids | Accepted (revisit) | 2026-12-10 |
| [0303](0303-charts-theme-config-cache-and-errors.md) | Charts: theme config, caching, errors | Accepted (revisit) | 2026-12-10 |
| [0304](0304-charts-license-closure-and-delaunay-stub.md) | Charts: license closure and the d3-delaunay stub | Accepted (revisit) | 2026-12-10 |
| [0305](0305-charts-relative-data-interaction-deferred.md) | Charts: relative-file data, interaction and links deferred | Accepted (revisit); relative data superseded by 0310 | 2026-12-10 |
| [0305](0305-charts-relative-data-interaction-deferred.md) | Charts: relative-file data, interaction and links deferred | Accepted (revisit) | 2026-12-10 |
| [0306](0306-charts-voronoi-enabled-unlicense-accepted.md) | Charts: voronoi enabled, robust-predicates (Unlicense) accepted by the owner | Accepted | 2026-12-10 |
| [0310](0310-chart-data-files-through-a-bridge-request.md) | Chart data next to the document: read by the host through `content.readData`, not fetched by the page; addendum: charts follow their data files and the content policy | Accepted (revisit) | 2026-12-10 |
| [0320](0320-render-complete-waits-for-images.md) | Render-complete waits for images | Accepted (revisit) | 2026-12-10 |
| [0321](0321-playwright-snapshot-tests-over-fixtures.md) | Playwright snapshot tests over the fixtures | Accepted (revisit) | 2026-12-10 |
| [0322](0322-snapshot-baselines-in-ci.md) | Snapshot baselines compared in CI with a tolerance | Accepted (revisit) | 2026-12-10 |
| [0323](0323-snapshots-neutralize-relative-data-charts.md) | Snapshots neutralize charts with relative data (temporary) | Superseded | 2026-12-10 |
| [0324](0324-host-confirms-page-render-state.md) | Host confirms the page render state before capture | Accepted (revisit) | 2026-12-10 |
| [0330](0330-maps-drawn-as-folio-built-svg-not-leaflet.md) | Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet | Accepted (revisit) | 2026-12-10 |
| [0331](0331-maps-static-inline-data-properties-as-text.md) | Maps: static, inline data only, properties as plain text, checked input with limits | Accepted (revisit) | 2026-12-10 |
| [0332](0332-map-scope-allowlist.md) | The map scope allowlist | Accepted (revisit) | 2026-12-10 |
| [0333](0333-map-chunk-topojson-client-and-license-closure.md) | Map chunk: topojson-client, lazy loading and the license closure | Accepted (revisit) | 2026-12-10 |
| [0340](0340-file-change-monitor-design.md) | File change monitor: watcher, coalescer, probe, events | Accepted (revisit) | 2026-12-10 |
| [0341](0341-self-save-suppression.md) | Self-save suppression: registration before the write, no time window after it | Accepted (revisit) | 2026-12-10 |
| [0342](0342-polling-and-network-paths.md) | Polling fallback and poll-only network and WSL paths | Accepted (revisit) | 2026-12-10 |
| [0343](0343-per-document-change-state-machine.md) | Per-document change state machine: pure, effects out, five notice kinds | Accepted (revisit) | 2026-12-10 |
| [0344](0344-reload-as-a-line-diff.md) | A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits | Accepted | 2026-12-10 |
| [0345](0345-reload-rate-limit.md) | Automatic reloads: at most one per 250 ms per document, the newest content wins | Accepted (revisit) | 2026-12-10 |
| [0346](0346-deleted-file-grace-window.md) | Deleted files: a 3 s grace window, renamed away is deleted | Accepted (revisit) | 2026-12-10 |
| [0347](0347-reload-never-discards-input.md) | A reload never discards input: applied in the page first, taken into Core from the echo | Accepted (revisit) | 2026-12-10 |
| [0348](0348-change-monitor-app-wiring.md) | One change monitor per app; tabs watch through ExternalChangeService | Accepted (revisit) | 2026-12-10 |
| [0349](0349-disk-equal-buffer-and-lossy-content.md) | Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content | Accepted (revisit) | 2026-12-10 |
| [0350](0350-diff-bridge-messages.md) | Diff view bridge: `diff.open` request, `diff.close` and `diff.state` events, host API not yet wired | Accepted (revisit) | 2026-12-10 |
| [0351](0351-diff-view-in-the-page.md) | Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes | Accepted (revisit) | 2026-12-10 |
| [0352](0352-reload-edit-contract-and-page-local-what-changed.md) | Reload edit contract: doc.applyEdits already says why and whether to highlight, What changed is page-local, diff.state kind | Accepted (revisit) | 2026-12-10 |
| [0353](0353-change-highlight-look-fade-reduced-motion-themes.md) | Change highlight: whole lines, 1.8 s CSS fade, reduced motion removes the animation not the highlight, three themes | Accepted (revisit) | 2026-12-10 |
| [0354](0354-what-changed-diff-kind-and-revert-wording.md) | What changed reuses the diff view as kind reload; accepting is allowed and worded as reverting | Accepted (revisit) | 2026-12-10 |
| [0355](0355-changed-lines-and-block-intersection.md) | Changed lines from the applied ranges; rendered blocks marked by source-line intersection after the render of that version | Accepted (revisit) | 2026-12-10 |
| [0356](0356-what-changed-bar-placement-lifetime-keyboard.md) | The What changed bar: placement, lifetime, keyboard, accessibility | Accepted (revisit) | 2026-12-10 |
| [0357](0357-keep-the-same-text-in-view-after-a-host-edit.md) | keepScroll: the same text stays in view and the carets on their text; no pixel or selection restore | Accepted (revisit) | 2026-12-10 |
| [0358](0358-host-side-external-reload-cause.md) | Host side: DocumentChangeCause.ExternalReload makes the reload edit highlighted | Accepted (revisit) | 2026-12-10 |
| [0359](0359-what-changed-memory-and-deferred-items.md) | What the reload highlight does not do yet: memory, tables, unverified surfaces | Accepted (revisit) | 2026-12-10 |
| [0360](0360-change-banner-and-tab-marker.md) | The change banner and the tab marker: actions by notice, theme brushes, live region, no focus, dialog owner | Accepted (revisit) | 2026-12-10 |
| [0370](0370-csv-table-reload-highlight.md) | CSV/TSV table: rows changed by a reload are highlighted by source line (sort-safe, shown page only) | Accepted (revisit) | 2026-12-10 |
| [0375](0375-reads-and-other-programs-replace-renames.md) | Folio's reads can make another program's atomic save fail; keep them short and rare (measured) | Accepted (revisit) | 2026-12-10 |
| [0376](0376-snap-settings-afterload-steps-and-windows-tfm.md) | Folio.Snap: per-shot settings and afterLoad steps through UI Automation; Snap becomes net10.0-windows | Accepted (revisit) | 2026-12-10 |
| [0377](0377-test-windows-open-on-a-chosen-monitor.md) | Test-launched Folio windows open on a chosen monitor (FOLIO_TEST_MONITOR, default right-most) | Accepted (revisit) | 2026-12-10 |
| [0378](0378-snap-command-step-and-owned-window-capture.md) | Folio.Snap runs registry commands over the automation pipe (`command` step) and captures owned windows (`captureWindow`) | Accepted (revisit) | 2026-12-11 |
| [0379](0379-snap-rejects-captures-without-wpf-chrome.md) | Folio.Snap rejects a capture with no WPF chrome, retries once, then fails | Accepted (revisit) | 2026-12-11 |
| [0390](0390-readable-text-on-author-backgrounds.md) | Raw HTML with an author background and no colour gets a contrasting text colour | Accepted (revisit) | 2026-12-10 |
| [0391](0391-gantt-axis-duplicate-ticks-and-sub-clipping.md) | Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped | Accepted (revisit) | 2026-12-10 |
| [0400](0400-html-view-own-environment-thread-and-lockdown.md) | The rendered HTML view runs in its own WebView2 environment, on its own thread, with no bridge | Accepted (revisit) | 2026-12-10 |
| [0401](0401-html-view-folder-host-and-file-scope.md) | An HTML document is served from a per-folder host; only its folder and subfolders are reachable | Accepted (revisit) | 2026-12-10 |
| [0402](0402-html-view-shows-the-buffer-and-reloads.md) | The HTML view shows Core's buffer, reloads after a typing pause or at once on a disk change, keeps the scroll position | Accepted (revisit) | 2026-12-10 |
| [0403](0403-html-view-navigation-links-and-permissions.md) | The HTML view never navigates away: clicked links go to the system browser or open in Folio, at most once a second | Accepted (revisit) | 2026-12-10 |
| [0404](0404-html-view-remote-content-and-csp.md) | Remote content in the HTML view: off by default, allowed per document or by a setting; the request filter decides | Accepted (revisit); amended by 0407 | 2026-12-10 |
| [0405](0405-html-scripts-toggle-per-document.md) | "Disable scripts" is per document and per session; only a difference from the default is stored | Accepted (revisit) | 2026-12-10 |
| [0406](0406-html-tab-layout-and-keys.md) | An HTML tab: Monaco left, isolated view right; the editor page stays Raw; shell keys taken from the view | Accepted (revisit) | 2026-12-10 |
| [0407](0407-remote-content-public-addresses-through-a-host-proxy.md) | Remote preview content reaches only public addresses: the host resolves, checks and connects, Chromium never does | Accepted (revisit) | 2026-12-10 |
| [0500](0500-workspace-enumeration-and-gitignore-semantics.md) | Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports | Accepted (revisit) | 2026-12-10 | | [0501](0501-find-in-files-defaults-and-limits.md) | Find in Files defaults and limits: skipped folders, size and match caps, regex timeout, parallelism (measured) | Accepted (revisit) | 2026-12-10 | | [0502](0502-find-in-files-encoding-lines-columns-and-matching.md) | Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules | Accepted (revisit) | 2026-12-10 | | [0503](0503-find-in-files-streaming-and-cancellation-contract.md) | Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins | Accepted (revisit) | 2026-12-10 |
| [0501](0501-find-in-files-defaults-and-limits.md) | Find in Files defaults and limits: skipped folders, size and match caps, regex timeout, parallelism | Accepted (revisit) | 2026-12-10 |
| [0502](0502-find-in-files-encoding-lines-columns-and-matching.md) | Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules | Accepted (revisit) | 2026-12-10 |
| [0503](0503-find-in-files-streaming-and-cancellation-contract.md) | Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins | Accepted (revisit) | 2026-12-10 |
| [0504](0504-find-in-files-query-opening-and-seeding.md) | Find in Files query: Ctrl+Shift+F, the editor's one-line selection as seed, search 300 ms after typing | Accepted (revisit) | 2026-12-10 |
| [0505](0505-find-in-files-results-reach-the-ui-in-coalesced-batches.md) | Find in Files results reach the UI thread in coalesced batches (at most one queued, 200 files each), sorted by path | Accepted (revisit) | 2026-12-10 |
| [0506](0506-opening-a-find-in-files-match.md) | Opening a Find in Files match: the window's open path, then view.reveal line and column (no range selection yet) | Accepted (revisit) | 2026-12-10 |
| [0507](0507-find-in-files-panel-placement-and-keys.md) | Find in Files panel takes the window's left pane in place of the tree; Escape cancels, then closes | Accepted (revisit) | 2026-12-10 |
| [0508](0508-find-in-files-skipped-folders-stay-a-constant.md) | The folders Find in Files skips stay a constant for now (no settings key) | Accepted (revisit) | 2026-12-10 |
| [0510](0510-host-edits-converge-and-rebase.md) | Host edits converge on the page and rebase past a racing keystroke; the user's edit wins on overlap | Accepted (revisit) | 2026-12-10 |
| [0511](0511-confirmed-destructive-actions-snapshot-rule.md) | A confirmed Revert, Reopen or Reload discards only what the user saw; a later edit cancels it | Accepted (revisit) | 2026-12-10 |
| [0512](0512-host-edit-inventory.md) | Inventory of host edits and how each meets a racing keystroke | Accepted (revisit) | 2026-12-10 |
| [0513](0513-reopen-from-core-keeps-keystrokes.md) | Reopening the page from Core reads and folds the page's text first; keystrokes during the reopen are kept | Accepted (revisit) | 2026-12-10 |
| [0520](0520-workspace-tree-semantics.md) | Workspace tree: lazy Core lister, hidden and ignored entries (ignored shown dimmed), supported-only filter, follows the active tab | Accepted (revisit) | 2026-12-10 |
| [0521](0521-workspace-file-operations-never-overwrite.md) | Workspace New File, New Folder and Rename never overwrite; name validation | Accepted (revisit) | 2026-12-10 |
| [0522](0522-delete-to-recycle-bin-only.md) | Delete moves to the Recycle Bin only (IFileOperation with a PreDeleteItem guard); refusal path unverified | Accepted (revisit) | 2026-12-10 |
| [0523](0523-workspace-folder-watch-routing.md) | Live tree updates: one folder watch per workspace, routed by root, coalesced re-listing | Accepted (revisit) | 2026-12-10 |
| [0524](0524-open-tabs-follow-rename-and-delete.md) | Open tabs follow a rename (DocumentChangeCause.Moved); a delete leaves them to the deleted-file notice | Accepted (revisit) | 2026-12-10 |
| [0525](0525-opening-a-folder.md) | Opening a folder: the window's workspace, or a new window if it already has another | Accepted (revisit) | 2026-12-10 |
| [0530](0530-outline-panel-scope-extraction-and-placement.md) | Outline panel: Markdown and HTML headings only, parsed on the page, closed by default with a floating toggle | Accepted (revisit) | 2026-12-10 |
| [0531](0531-outline-navigation-targets.md) | Outline navigation: what a click moves (editor, Markdown preview) and why the HTML preview does not move yet | Accepted (revisit) | 2026-12-10 |
| [0532](0532-view-reveal-selects-a-range.md) | view.reveal selects a range: optional endLine and endColumn (Find in Files selects the whole match) | Accepted (revisit) | 2026-12-10 |
| [0533](0533-outline-scrolls-the-isolated-html-view.md) | The outline scrolls the isolated HTML view: view.revealPreview and a fixed host script (n-th h1-h6, integer only) | Accepted (revisit) | 2026-12-10 |
| [0534](0534-view-toggle-outline-command.md) | View > Toggle Outline: a host command and the view.toggleOutline event | Accepted (revisit) | 2026-12-10 |
| [0540](0540-quick-open-fuzzy-scoring.md) | Quick Open scoring: subsequence match, best alignment, filename over folder, smart case, stable ties | Accepted (revisit) | 2026-12-10 |
| [0541](0541-quick-open-file-index.md) | Quick Open file index: one per workspace, built off the UI thread, debounced rebuild on folder events; 20,000-file measurement | Accepted (revisit) | 2026-12-10 |
| [0542](0542-quick-open-without-a-folder.md) | Quick Open without a folder: recent files and Open Folder | Accepted (revisit) | 2026-12-10 |
| [0543](0543-quick-open-command-gesture-and-window.md) | Quick Open command (Ctrl+P, "Go to File..."), presenter and window | Accepted (revisit) | 2026-12-10 |
| [0600](0600-html-export-assembled-in-the-page.md) | HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request | Accepted (revisit) | 2026-12-10 |
| [0601](0601-html-export-images-embedded-by-the-host.md) | HTML export images: page tokens, embedded by the host under the preview's own rules | Accepted (revisit) | 2026-12-10 |
| [0602](0602-html-export-styles-fonts-theme-and-csp.md) | HTML export: inlined styles, embedded KaTeX fonts (OFL), the app's theme at export time, no script, a closed CSP | Accepted (revisit) | 2026-12-10 |
| [0603](0603-no-activate-save-dialog-prompt.md) | In no-activate mode the Save dialog is the shell's own path prompt | Accepted (revisit) | 2026-12-10 |
| [0610](0610-print-and-pdf-settings-stylesheet-and-scope.md) | Print and PDF: settings, defaults, print stylesheet, dark-theme limit, gestures | Accepted (revisit) | 2026-12-10 |
| [0611](0611-print-the-export-document-in-a-hidden-locked-down-webview2.md) | Print the export document in a hidden, locked-down WebView2 | Accepted (revisit) | 2026-12-10 |
| [0612](0612-print-and-pdf-scope-markdown-only.md) | Print and PDF scope: Markdown only (HTML follow-up, LaTeX out of scope) | Accepted (revisit) | 2026-12-10 |
| [0613](0613-print-and-pdf-of-html-documents.md) | Print and PDF of HTML documents: the host's export with scripts off, in the existing print view | Accepted (revisit) | 2026-12-11 |
| [0614](0614-light-print-theme.md) | Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme | Accepted (revisit) | 2026-12-11 |
| [0620](0620-copy-as-rich-text-flow-and-clipboard-formats.md) | Copy as Rich Text: the page extracts and cleans, the host resolves images and writes CF_HTML, RTF and text | Accepted (revisit) | 2026-12-10 |
| [0621](0621-copy-as-rich-text-math-diagrams-charts-as-source.md) | Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source | Accepted (revisit) | 2026-12-10 |
| [0622](0622-copy-as-rich-text-images.md) | Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host | Accepted (revisit) | 2026-12-10 |
| [0623](0623-copy-as-rich-text-of-html-documents.md) | Copy as Rich Text of HTML documents: the host reads the isolated view's selection with a fixed script and cleans it itself | Accepted (revisit) | 2026-12-18 |
| [0630](0630-export-an-html-document-assembled-by-the-host.md) | Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame | Accepted (revisit) | 2026-12-11 |
| [0700](0700-velopack-in-the-shell-startup-and-hooks.md) | Velopack lives in the shell; Run() first in Main, only for installs and hooks | Accepted (revisit) | 2026-12-11 |
| [0701](0701-self-contained-win-x64-and-webview2-bootstrapper.md) | Package self-contained win-x64; WebView2 through Velopack's bootstrapper | Accepted (revisit) | 2026-12-11 |
| [0702](0702-update-checks-user-initiated-opt-in-at-startup.md) | Update checks: on request, opt-in at startup, never in test or automation runs | Accepted (revisit) | 2026-12-11 |
| [0703](0703-updates-applied-only-after-the-exit-flow.md) | Updates are applied only after the exit flow; never at startup, never a forced restart | Accepted (revisit) | 2026-12-11 |
| [0704](0704-unsigned-releases-and-how-signing-plugs-in.md) | Releases are unsigned for now; how code signing plugs in | Accepted (revisit) | 2026-12-11 |
| [0705](0705-release-workflow-manual-draft-and-versioning.md) | Releases: manual workflow, draft first, SemVer from the workflow input | Accepted (revisit) | 2026-12-11 |
| [0706](0706-updater-and-the-preview-handler.md) | The updater and the future preview handler | Accepted (revisit) | 2026-12-11 |
| [0710](0710-built-in-mcp-server.md) | Built-in MCP server: `folio mcp` on stdio, official C# SDK, logic in Core | Accepted (revisit) | 2026-12-10 |
| [0711](0711-display-commands-on-the-instance-pipe.md) | Display commands on the instance pipe: an additive "display" capability on protocol v1 | Accepted (revisit) | 2026-12-10 |
| [0712](0712-mcp-tool-schemas-and-error-shapes.md) | MCP tool schemas and error shapes | Accepted (revisit) | 2026-12-10 |
| [0713](0713-render-report-from-the-preview-dom.md) | Render report: a `render.report` bridge request read from the preview DOM | Accepted (revisit) | 2026-12-10 |
| [0714](0714-display-commands-never-take-the-foreground.md) | Display commands never take the foreground | Accepted (revisit) | 2026-12-10 |
| [0715](0715-screenshot-and-wait-for-close-deferred.md) | `screenshot` and `wait_for_close` tools deferred | Accepted (revisit) | 2026-12-10 |
| [0720](0720-per-user-file-associations-and-open-with-folio.md) | Per-user file associations and "Open with Folio": registered, never made the default | Accepted (revisit) | 2026-12-11 |
| [0721](0721-associations-point-at-current-folio-exe.md) | Associations and the PATH entry point into `current\`, Velopack's stable location | Accepted (revisit) | 2026-12-11 |
| [0722](0722-folio-command-native-launcher-on-the-user-path.md) | `folio` on PATH: a NativeAOT launcher alone in `current\bin`, added to the user's PATH | Accepted (revisit) | 2026-12-11 |
| [0723](0723-registry-seam-and-test-isolation.md) | Registry writes go through a seam; tests never reach the real hive | Accepted (revisit) | 2026-12-11 |
| [0724](0724-integration-in-the-velopack-hooks-and-the-settings-follower.md) | Integration runs in the Velopack hooks and, for the toggles, in an installed primary (amended: PATH is the opt-in setting `shell.folioOnPath`, folio-4x5.12) | Accepted (revisit) | 2026-12-11 |
| [0730](0730-icons-and-product-art.md) | Icons are hand-drawn SVGs rendered to multi-size .ico; generated art only for background plates | Accepted (revisit) | 2026-12-11 |
| [0731](0731-first-run-welcome-and-opt-in-integration.md) | A first-run Welcome says what was installed; PATH and associations are opt-in choices made there or in Settings (amended 2026-12-20: a notice and Getting Started replace the window) | Accepted (revisit) | 2026-12-11 |
| [0732](0732-pre-install-confirm-screen-bootstrapper.md) | Pre-install confirm screen: `Folio-Setup.exe`, a NativeAOT bootstrapper with Velopack's Setup inside | Accepted (revisit) | 2026-12-11 |
| [0733](0733-files-open-in-the-rendered-view-by-default.md) | Files open in the rendered view by default (`view.defaultMode`); a line reveal shows the editor | Accepted (revisit) | 2026-12-11 |
| [0734](0734-content-zoom-for-every-view-and-interface-size.md) | Content zoom for every view of a tab, interface size for the shell, Windows text size | Accepted (revisit) | 2026-12-11 |
| [0735](0735-make-folio-the-default-through-windows-own-ui.md) | "Make Folio the default": capable-app registration, Windows' Default apps page, a once-per-run offer | Accepted (revisit) | 2026-12-11 |
| [0736](0736-explorer-preview-handler-out-of-process-local-server.md) | Explorer preview pane for Markdown: out-of-process COM local server with WebView2, opt-in per user | Accepted (revisit) | 2026-12-11 |
| [0737](0737-open-with-folio-for-folders.md) | "Open with Folio" for folders: Directory verbs per user, opt-in, the folder opens as the workspace | Accepted (revisit) | 2026-12-16 |
| [0800](0800-crash-handler-preserving-unsaved-buffers.md) | Crash handler: unsaved buffers survive a crash (time-boxed flush, run marker, crash report), the next start says so | Accepted (revisit) | 2026-12-11 |
| [0801](0801-performance-budgets-and-measurement.md) | Performance budgets for v1 (startup, open, tab switch, typing, memory) and how they are measured | Accepted (revisit) | 2026-12-11 |
| [0802](0802-preview-inert-document-rotation-and-the-preview-threshold.md) | Preview blocks built in a fresh inert document every 64 blocks; preview threshold stays 5 MiB | Accepted (revisit) | 2026-12-11 |
| [0803](0803-host-bridge-payloads-without-pooled-buffers.md) | Host bridge payloads serialized without pooled buffers; long strings escaped by Folio | Accepted (revisit) | 2026-12-11 |
| [0804](0804-large-html-files-open-raw.md) | HTML files above the preview limit open in the raw view | Accepted (revisit) | 2026-12-11 |
| [0805](0805-html-live-reload-pauses-above-the-preview-limit.md) | The HTML view's live reload pauses above the preview limit; Reload or showing the view draws the current text | Accepted (revisit) | 2026-12-12 |
| [0806](0806-host-receive-path-reads-transfers-as-utf8.md) | The host reads chunked page payloads as UTF-8 without pooled buffers | Accepted (revisit) | 2026-12-12 |
| [0807](0807-time-sliced-preview-patches.md) | Large preview patches run in time slices; a first render shows its top while the rest is built | Accepted (revisit) | 2026-12-12 |
| [0808](0808-settings-window-redesign.md) | Settings window: pages, search, Changed filter and reset to default | Accepted (revisit) | 2026-12-12 |
| [0809](0809-read-only-files-in-batch-saves.md) | Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel | Accepted (revisit) | 2026-12-12 |
| [0810](0810-launch-failure-message.md) | A launch that cannot reach or become the primary says why when nobody can see stderr | Accepted (revisit) | 2026-12-12 |
| [0811](0811-dark-print-sheet-colour.md) | A dark document prints one colour edge to edge: `@page { background }` | Accepted (revisit) | 2026-12-12 |
| [0812](0812-clipboard-reads-through-win32-with-a-bounded-retry.md) | Clipboard reads go through Win32 with a bounded retry; a clipboard that cannot be read is reported | Accepted (revisit) | 2026-12-12 |
| [0813](0813-document-folder-images-read-into-memory.md) | Document-folder images are read into memory and closed before the response is set | Accepted (revisit) | 2026-12-12 |
| [0814](0814-every-read-of-a-user-file-is-shared.md) | Every read of a user file is shared with writers and deleters (amends 0813) | Accepted (revisit) | 2026-12-12 |
| [0815](0815-accessibility-rules-enforced.md) | Accessibility rules the tests enforce, and what may be exempted (amends 0264) | Accepted (revisit) | 2026-12-12 |
| [0816](0816-framework-images-paged-in-after-startup.md) | Framework images are paged in off the UI thread after startup | Accepted (revisit) | 2026-12-12 |
| [0817](0817-snap-runs-under-a-temporary-drive-letter.md) | Snap runs under a temporary drive letter | Accepted (revisit) | 2026-12-12 |
| [0818](0818-free-code-signing-through-signpath.md) | Free code signing through the SignPath Foundation | On hold (stay unsigned) | 2026-12-12 |
| [0819](0819-folio-on-winget.md) | Folio on winget | On hold (needs signed releases) | 2026-12-12 |
| [0820](0820-html-view-chromium-connects-nowhere.md) | HTML view: Chromium itself connects nowhere (browser arguments on the user-content environment) | Accepted (revisit) | 2026-12-12 |
| [0821](0821-f6-region-cycling-and-tab-order.md) | F6 region cycling and the Tab order | Accepted (revisit) | 2026-12-12 |
| [0822](0822-release-notes-in-the-update-flow.md) | Release notes in the update flow (before installing, after the update, in Settings) | Accepted (revisit) | 2026-12-13 |
| [0823](0823-tab-colors.md) | Tab colors: rules by path, the Tab Color dialog, two swatch sets, automatic repository colors | Accepted (revisit) | 2026-12-13 |
| [0824](0824-find-and-replace-in-the-open-document.md) | Find and Replace in the open document, in every view; the Edit menu | Accepted (revisit) | 2026-12-14 |
| [0825](0825-replace-in-files.md) | Replace in Files: preview first, byte-exact writes, stale refusal, undo until Folio closes | Accepted (revisit) | 2026-12-14 |
| [0827](0827-window-tests-and-sleeping-displays.md) | Window tests and screenshots stop clearly when the displays sleep | Accepted (revisit) | 2026-12-16 |
| [0828](0828-tex-file-association-toggle-returns.md) | The .tex file-association toggle returns (off by default, `.tex` only, own icon) | Accepted (revisit) | 2026-12-16 |
| [0829](0829-latex-build-folder-pruning.md) | Old LaTeX build folders are pruned at startup | Accepted (revisit) | 2026-12-16 |
| [0830](0830-latex-export-and-print-use-the-compiled-pdf.md) | LaTeX Export to PDF and Print use the compiled PDF; Print through the engine's PDF viewer in the hidden print view | Accepted (revisit) | 2026-12-16 |
| [0831](0831-ui-latency-probe-samples-foreground-continuously.md) | The UI latency probe keeps a foreground sample in flight at all times | Accepted (revisit) | 2026-12-16 |
| [0832](0832-shared-reads-open-read-close-on-one-thread.md) | SharedFile.ReadUpToAsync opens, reads and closes on one thread; atomic writes wait out a momentary hold | Accepted (revisit) | 2026-12-16 |
| [0833](0833-local-history.md) | Local history: a version of a document each time it changes, kept in Folio's data folder | Accepted (revisit) | 2026-12-16 |
| [0834](0834-change-highlights.md) | Lasting change marks: keep, navigate and count what an outside write changed (extends 0352/0353/0355/0370) | Accepted (revisit) | 2026-12-17 |
| [0835](0835-activity-feed-and-follow-mode.md) | Activity feed and follow mode: what changed in the open folder, and following the file being written | Accepted (revisit) | 2026-12-17 |
| [0837](0837-view-mode-icon-buttons-in-the-tab-row.md) | View-mode switcher: ghost icon buttons at the right end of the tab row | Accepted | 2026-12-18 |
| [0838](0838-per-tab-watch-mode.md) | Per-tab watch mode: Static, Monitored or Live | Accepted | 2026-12-18 |
| [0839](0839-text-and-config-file-associations.md) | Text and config file associations | Accepted (revisit) | 2026-12-18 |
| [0840](0840-claude-session-bridge-protocol.md) | Claude session bridge: protocol, `folio bridge` and the `inbox` pipe capability | Proposed (revisit) | 2026-12-18 |
| [0841](0841-extensions-are-out-of-process-connectors.md) | Extensions are out-of-process connectors, not in-process plugins | Accepted | 2026-12-18 |
| [0842](0842-platform-targets.md) | Platform targets: macOS desktop and an iOS companion; every feature states its platforms | Accepted | 2026-12-18 |
| [0843](0843-bounded-waits-and-hang-dumps-in-tests.md) | Every wait in the shell tests is bounded; CI dumps a test host that hangs | Accepted (revisit) | 2026-12-18 |
| [0844](0844-inbox-panel-notifications-history-and-connector-switch.md) | Inbox panel, notifications, answer history and the connector switch (amended: off by default, a connecting session asks) | Accepted (revisit) | 2026-12-18 |
| [0845](0845-link-checker-and-backlinks.md) | Link checker and backlinks across the workspace folder: C# scanners in Core with the preview's slug rules, checked against shared vectors | Accepted (revisit) | 2026-12-18 |
| [0846](0846-append-aware-reload-and-follow-end.md) | Append-aware reload of a growing file (exact prefix hash, tail decode, insert at the end), Follow end, history coalescing | Accepted (revisit) | 2026-12-19 |
| [0847](0847-project-identity-normalized-root.md) | Project identity: one normalized root path (worktrees map to the main repo), shared with CC-Docket, the docket server and Minuit | Accepted | 2026-12-18 |
| [0849](0849-print-scripted-html-pages-as-shown.md) | Print and PDF of scripted HTML pages: the isolated view prints its own page, after a bounded settle | Accepted | 2026-12-18 |
| [0850](0850-macos-and-ios-shell-technology.md) | macOS and iOS shell: .NET MAUI with Folio's own WKWebView handler, gated on an input-method check | Proposed | 2026-12-20 |
| [0851](0851-edit-menu-undo-redo-cut-copy-paste-select-all.md) | Edit menu: Undo, Redo, Cut, Copy, Paste and Select All routed to the focused surface | Accepted (revisit) | 2026-12-20 |
| [0853](0853-a-save-never-destroys-a-version-it-did-not-see.md) | A save never destroys a version Folio did not see: the check before every save, the guard in the write, late events, undo past an outside change | Accepted (revisit) | 2026-12-21 |
| [0854](0854-typing-the-page-has-not-handed-over.md) | Typing reaches Core also when the page fails to open, or the edit comes before the open is confirmed | Accepted (revisit) | 2026-12-21 |
| [0855](0855-unsaved-text-is-kept-until-it-is-safe.md) | A hot-exit buffer that cannot be read is kept and named; a failed backup is retried and shown | Accepted (revisit) | 2026-12-21 |
| [0856](0856-windows-sign-out-restart-and-shutdown.md) | Windows sign-out, restart and shutdown: write the unsaved text first, or hold with a reason and ask | Accepted (revisit) | 2026-12-21 |
| [0857](0857-links-in-html-documents-ask-before-the-browser-opens.md) | A link in an HTML document asks before it opens the browser or mail program | Accepted (owner decision q70, 2026-12-21: ask, with an "Always" option); the details below are Accepted (revisit) | 2026-12-21 |
| [0858](0858-watching-runs-per-place.md) | Files are watched per drive or share, so a place that does not answer holds up only its own files | Accepted (revisit) | 2026-12-21 |
| [0859](0859-side-panels-share-the-window-width-with-the-document.md) | The side panels share the window's width with the document | Accepted (revisit) | 2026-12-21 |
| [0860](0860-status-texts-are-announced-through-one-mechanism.md) | Status texts are announced through one mechanism | Accepted (revisit) | 2026-12-21 |
| [0861](0861-lists-are-updated-in-place.md) | Lists that follow an agent's writes are updated in place | Accepted (revisit) | 2026-12-21 |
| [0862](0862-a-markdown-render-has-a-time-limit.md) | A Markdown render has a time limit, and a document that hit it is tried again with care | Accepted (revisit) | 2026-12-21 |
| [0863](0863-the-table-view-limits-columns-and-cells.md) | The CSV/TSV table view limits columns and cells, not only rows | Accepted (revisit) | 2026-12-21 |
| [0864](0864-a-blocks-time-limit-counts-its-own-work.md) | The time limit of a diagram, chart or other async block counts its own work | Accepted (revisit) | 2026-12-21 |
| [0865](0865-a-crashed-page-is-loaded-again-a-few-times.md) | A crashed page is loaded again a few times, then only when asked | Accepted (revisit) | 2026-12-21 |
| [0866](0866-the-user-can-change-every-shortcut.md) | The user can change the shortcut of a command | Accepted (revisit) | 2026-12-22 |
| [0867](0867-folio-link-relays-the-docket-queue.md) | The folio-link mod relays the CC-Docket queue to the Inbox | Accepted (revisit) | 2026-12-22 |
| [0868](0868-revert-single-changes-from-history.md) | One change can be put back from an older version, at any time | Accepted (revisit) | 2026-12-22 |
| [0869](0869-review-comments-an-agent-can-read.md) | Review comments on a passage, which an agent can read and answer | Accepted (revisit) | 2026-12-23 |
| [0870](0870-saves-and-renames-on-macos.md) | Saves and renames on macOS use the system's exchange and exclusive rename | Accepted (revisit) | 2026-12-23 |
| [0871](0871-shortcuts-on-a-mac.md) | Shortcuts on a Mac: Command for Ctrl, and a table of what differs | Accepted | 2026-12-23 |
| [0872](0872-hold-updates-while-reading.md) | A tab can hold updates while you read | Accepted (revisit) | 2026-12-23 |
| [0873](0873-git-status-with-an-own-reader.md) | Git status and changes since the last commit, read by Folio itself | Accepted (revisit) | 2026-12-23 |
| [0874](0874-live-log-view.md) | Logs have a live view: rows, a filter, the end in sight | Accepted (revisit) | 2026-12-23 |
| [0875](0875-notebook-and-image-viewers.md) | Read-only viewers for Jupyter notebooks and images | Accepted (revisit) | 2026-12-23 |
| [0876](0876-maps-at-the-antimeridian.md) | Maps follow shapes across the antimeridian, and cut them only on a map of the whole world | Accepted (revisit) | 2026-12-23 |
| [0877](0877-a-divider-for-html-and-latex-split.md) | HTML and LaTeX tabs have a movable divider in Split, laid out by the shell | Accepted (revisit) | 2026-12-23 |
| [0878](0878-maps-show-the-land.md) | Maps show the land under the shapes, from data that ships with Folio | Accepted (revisit) | 2026-12-23 |
| [0879](0879-light-high-contrast-theme.md) | A light high contrast theme, and pages that hear of every change of Windows' look | Accepted (revisit) | 2026-12-23 |
| [0880](0880-issue-ids-in-documents.md) | Issue ids in documents, explained from a list the person chooses | Accepted (revisit) | 2026-12-23 |
| [0881](0881-connector-asks-to-open-a-project-file.md) | A connector may ask Folio to open a project file | Accepted (revisit) | 2026-12-23 |
| [0882](0882-issue-lists-from-eponine.md) | Issue lists from Eponine: Folio's own read-only connection | Accepted (revisit) | 2026-12-23 |
| [0883](0883-mermaid-13.md) | Mermaid 13: diagrams without a style element, and Folio's own rules for its variables | Accepted (revisit) | 2026-12-25 |
| [0884](0884-webkit-bridge-transport.md) | A WebKit bundle: its own bridge transport and app origin, fixed by the build | Accepted (revisit) | 2026-12-25 |
| [0885](0885-the-keyboard-follows-the-shown-tab.md) | The keyboard follows the shown tab | Accepted (revisit) | 2026-12-27 |
| [0886](0886-folder-sidebar-and-go-to-file-on-the-mac.md) | The folder sidebar and Go to File on the Mac | Accepted (revisit) | 2026-12-28 |
| [0887](0887-the-page-holds-typing-behind-a-shortcut.md) | The page holds what is typed behind a shortcut that takes the keyboard away | Accepted (revisit) | 2026-12-28 |
| [0888](0888-more-menus-on-the-mac.md) | Open Recent, Changes and conversions in the Mac's menus | Accepted (revisit) | 2026-12-28 |
| [0889](0889-a-compile-ends-with-folio.md) | A LaTeX compile ends with Folio | Accepted (revisit) | 2026-12-28 |
| [0890](0890-local-history-on-the-mac.md) | Local history on the Mac | Accepted (revisit) | 2026-12-28 |
| [0891](0891-settings-window-on-the-mac.md) | The Settings window on the Mac | Accepted (revisit) | 2026-12-28 |
| [0892](0892-print-and-pdf-on-the-mac.md) | Print and PDF on the Mac | Accepted (revisit) | 2026-12-28 |
| [0893](0893-command-palette-on-the-mac.md) | The command palette on the Mac | Accepted (revisit) | 2026-12-28 |
| [0894](0894-latex-pdf-view-on-the-mac.md) | The LaTeX PDF view on the Mac | Accepted (revisit) | 2026-12-28 |
| [0895](0895-user-guide-on-the-mac.md) | A user guide of its own for Folio for Mac | Accepted (revisit) | 2026-12-28 |
| [0896](0896-find-in-files-on-the-mac.md) | Find in Files and Replace in Files on the Mac | Accepted (revisit) | 2026-12-28 |
| [0897](0897-outline-on-the-mac.md) | The outline on the Mac: a menu item with a key of its own | Accepted (revisit) | 2026-12-28 |
| [0898](0898-focus-regions-on-the-mac.md) | From one part of the window to the next on the Mac (F6) | Accepted (revisit) | 2026-12-28 |
| [0899](0899-problems-panel-on-the-mac.md) | The Problems panel on the Mac, and panels that share the width | Accepted (revisit) | 2026-12-28 |
| [0900](0900-comments-panel-on-the-mac.md) | Review comments on the Mac | Accepted (revisit) | 2026-12-28 |
| [0904](0904-keys-windows-drops-come-back.md) | Keys that Windows drops while the UI thread waits for a lock come back | Accepted (revisit) | 2026-12-28 |
| [0901](0901-activity-panel-on-the-mac.md) | The Activity panel and Follow Changes on the Mac | Accepted (revisit) | 2026-12-28 |
| [0902](0902-inbox-connection-on-the-mac.md) | The inbox connection on the Mac: a mode of the app's own program | Accepted (revisit) | 2026-12-28 |
| [0903](0903-inbox-panel-on-the-mac.md) | The Inbox panel on the Mac | Accepted (revisit) | 2026-12-28 |
| [0905](0905-keys-while-a-page-closes-on-the-mac.md) | Keys typed while a tab's earlier page closes (Mac) | Accepted | 2026-12-28 |
| [0906](0906-git-status-on-the-mac.md) | Git status and changes since the last commit on the Mac | Accepted (revisit) | 2026-12-29 |
| [0907](0907-tab-colors-on-the-mac.md) | Tab colors on the Mac: a stripe below the tab, one panel with every color by name | Accepted | 2026-12-29 |
| [0908](0908-typing-in-the-rendered-view.md) | Typing in the rendered view: a short note with a button to Raw | Accepted | 2026-12-29 |
| [0910](0910-keys-on-their-way-when-the-page-takes-the-keyboard.md) | Keys on their way when the page takes the keyboard are kept | Accepted (revisit) | 2026-12-31 |

## ARCHITECTURE.md section 11 -> ADR

| Item | Topic | ADR |
|---|---|---|
| 1 | Buffer ownership | 0014 |
| [0135](0135-webview2-controllers-on-a-dedicated-thread.md) | WebView2 controllers on a dedicated thread; UI thread above normal priority | Accepted (revisit) | 2026-12-09 |
| [0136](0136-editor-keys-for-the-shell-and-focus-return.md) | Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor | Accepted (revisit) | 2026-12-10 |
| 2 | Line/column edit protocol, per-line terminators, hash check | 0015, 0049 |
| 3 | Non-round-trippable files read-only | 0016, 0034 |
| 4 | Virtual host names | 0017 |
| 5 | Per-tab WebView2 | 0018 |
| 6 | Tab tear-off | 0019 |
| 7 | Separate user data folder for user content | 0020 |
| 8 | Remote content in user HTML | 0021 |
| 9 | Vega relative data via the bridge (`content.readData`) | 0022, 0310 |
| 10 | Bridge codegen | 0023, 0046, 0048 |
| 11 | Message size cap and chunking | 0024, 0045 |
| 12 | Keyboard shortcuts | 0025 |
| 13 | Persistence split | 0026 |
| 14 | Velopack packId not `Folio` | 0010; built in 0700 (uninstall hook), packaging 0701, updates 0702, 0703 |
| 15 | Single-instance identity | 0027, refined by 0041, 0042 |
| 16 | Folio.Snap automation channel | 0028 |
| 17 | Architecture enforcement | 0029 |
| 18 | Markdown module isolation, WYSIWYG splice | 0030, 0210, 0211, 0212 |
| 19 | Save replace strategy | 0031 |
| 20 | Markdown parse thread | 0032, superseded by 0213 |
| 21 | Bridge, WebView2 hosting, Monaco in M1 | 0003 |

Other sources: repo hygiene (folio-53h.1) -> 0004, 0005, 0006, 0007;
stack choices -> 0008, 0009, 0012 (SPEC 2) and 0011 (pnpm, not in SPEC); Tectonic (SPEC 5.5) -> 0013;
owner's repo decision (q1) -> 0002.
