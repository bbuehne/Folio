# 0833. Local history: a version of a document each time it changes, kept in Folio's data folder

- **Status:** Accepted (2026-12-16; owner decisions q38 to q41, the rest the orchestrator's, revisit)
- **Date:** 2026-12-16
- **Tasks:** folio-d64.1 (epic folio-d64)
- **Amended by:** [ADR 0868](0868-revert-single-changes-from-history.md): Compare with current opens the editable diff, where single changes can be put back.
- **Builds on:** [ADR 0026](0026-persistence-locations.md) (data locations), [ADR 0351](0351-diff-view-in-the-page.md) (diff view),
  [ADR 0375](0375-reads-and-other-programs-replace-renames.md) and [ADR 0832](0832-shared-reads-open-read-close-on-one-thread.md)
  (reads never block an agent's write), SPEC 5.3 (a user file is changed only by an explicit save)

## Context

Folio's job is to be a live, safe window onto files that AI agents rewrite. Today it shows the newest version and, for an
external change to a tab with unsaved edits, a diff against the buffer (ADR 0351). Once an agent has rewritten a file twice,
the earlier text is gone unless the folder is in git and the agent committed. "What did the agent change in the last hour?"
and "put back the version from before it started" have no answer in Folio.

What already exists and shapes the design:

- `FileChangeMonitor` reports every external change to a watched file with the new content's SHA-256 and, up to
  `MaxContentBytes`, its bytes (`FileContentSnapshot.Bytes`). A snapshot of an external write therefore needs **no extra read of
  the user's file**: nothing new can hold a handle an agent's rename-over would trip on (ADR 0375, 0832).
- Folio's own saves go through `DocumentFile`/`AtomicWriter`, which have the exact bytes written.
- The page already hosts Monaco's diff editor (ADR 0351) with next/previous-change keys.
- `%LocalAppData%\FolioApp` survives updates and uninstall; only `Cache` is removed by uninstall and treated as regenerable
  (ADR 0026). History is not regenerable, so it is not in `Cache`.

## Decision

### Decided (orchestrator)

- **Storage.** `<LocalRoot>\History\`:
  - `blobs\<sha256>`: each distinct content once (content-addressed, exact bytes, written with `AtomicFile`). Identical
    versions of one file, or the same text in two files, are stored once.
  - `files\<sha256 of the normalized full path>.jsonl`: one line per version of that file: time (UTC), kind (`opened`,
    `external`, `saved`, `restored`, `deleted`, `renamed`), content hash, length, the path as written, and for `external` the
    previous hash. Appended under a per-file lock (`CacheFileLock` pattern) with Folio's shared-read rules; a torn last line is
    ignored on read.
  - Garbage collection removes blobs no index line refers to, after retention trims the indexes (startup, idle, off the UI
    thread, never while a write is in flight; same safety rules as ADR 0829).
- **Exact bytes.** A version is the file's bytes, not the decoded text: encoding, BOM, line endings and the final newline are
  part of the version. Diffs decode both sides with the document's detection rules (SPEC 5.3) and say so when two versions
  differ only in encoding or line endings.
- **Capture points.** From the monitor's event (external), from the save path after a successful write (saved), and once
  when a file is opened and its bytes were read anyway (opened) — never by an extra read of the user's file. Files above
  `MaxContentBytes` (no bytes in the event) are not kept; the history panel says so.
- **Viewing.** A History panel per tab: versions newest first (time, kind, size change, "agent" vs "you" where Folio
  knows: `external` vs `saved`), select one to see it rendered read-only, select two to diff them in a read-only diff mode of
  the existing diff view (two version models, no accept buttons). Keyboard and screen reader rules as ADR 0351.
- **Privacy.** History stays on this machine in Folio's data folder; nothing is sent anywhere. Settings get "Clear history"
  (all) and the panel "Clear this file's history". The indexes hold file paths; the README and Settings state where history
  lives and that uninstalling keeps it (like settings), with the folder to delete.
- **Failure behaviour.** A history write that fails (disk full, permission) is logged and the document keeps working; history
  is never a reason a save or a reload fails.

### Owner decisions (2026-12-16, q38 to q41)

1. **Which files:** open tabs only. No new reads of files Folio does not already watch; the workspace folder may follow later.
2. **Which versions:** the version at open, every external (agent) write, and every Folio save.
3. **Retention and default:** on by default; each file's versions are kept 30 days, at most 200 per file, at most 1 GiB in all;
   the oldest go first. Settings can turn it off and change the caps.
4. **Restore:** puts the chosen version into the tab as an unsaved change (one undo step); the file changes only when the
   user saves (SPEC 5.3). A version that is not in the tab's encoding (by detection, addendum 2026-12-21) is offered as text with a note, never
   written silently.

## Consequences

- Disk use grows with agent activity; the caps and dedupe bound it, and the panel and Settings show the space used.
- The capture path adds one blob write per change. It runs off the UI thread after the event; a burst of agent writes is
  coalesced only by the monitor's existing debounce, so every distinct version the monitor reports is kept.
- Versions the monitor never saw (written and overwritten inside its quiet period, or while Folio was closed) are not in
  history. The panel says history covers what Folio saw while running.
- A new read-only mode of the diff view and a new panel: accessibility and Snap screenshots in the build tasks.

## Alternatives considered

- **Git (a hidden repository).** Gives deltas and tooling, but adds a dependency or a git requirement, stores paths of every
  file in one repository, and makes exact-bytes guarantees depend on git settings (autocrlf). Rejected.
- **Deltas between versions.** Smaller on disk for large files with small edits, but restore then depends on every earlier
  delta; full blobs with dedupe are simpler and each version stands alone. Revisit if disk use is a problem in practice.
- **Snapshots next to the user's file** (`.folio-history\`). Visible to agents and version control, and changes the user's
  folder. Rejected (Folio never changes a user's folder except on explicit save).

## Addendum (2026-12-16, folio-d64.1.1): store locking, record/collect ordering, and details of the store

Status of this addendum: **Accepted (revisit)**, decided while building `Folio.Core.History.HistoryStore`.

**The problem.** A record is two steps: write the blob (when the content is new), then append the index line. Garbage
collection deletes blobs that no index line refers to. If a collection ran between the two steps it would delete the blob the
line is about to name. The same happens with dedupe: a record that finds the blob already there (so writes nothing) can race a
collection that has just found that blob unreferenced (its last line was trimmed). A grace period on the blob's age does not
cover the dedupe case (the blob is old), and touching the blob's time to refresh it is itself racy.

**Decision: a cross-process reader-writer lock, `History\store.lock`.** A file held by an open handle, so the OS releases it
when a holder exits or crashes (as `CacheFileLock`, ADR 0202), and it works between Folio processes:

- *Shared* (read access, sharing read): a record holds it from before the blob check until after the line is appended. Records
  never exclude each other.
- *Exclusive* (read-write access, no sharing): trim + collection (`MaintainAsync`), Clear this file's history, Clear all.
  Under it no record is in flight, so the set of referenced hashes read from the indexes is exact, and any `*.tmp` left by
  `AtomicFile` is a crash leftover and is removed.
- Lock order is store lock, then the per-file `files\<key>.lock`; every per-file lock holder holds the store lock, so an
  exclusive holder may delete lock files whose index is gone.
- Waits poll (25 ms store, 10 ms file) on real time, up to `HistoryOptions.LockTimeout` (30 s); a record that times out returns
  `Busy` (logged), a maintenance pass that times out returns `Busy` and is retried later. Collection runs off the UI thread
  and is short (directory listings plus small index files), so records seldom wait.

**Crash consistency.** The line is appended only after its blob exists (written with `AtomicFile`: temp, flush, rename). A
crash can leave an unreferenced blob (collected later), an `AtomicFile` temp (removed under the exclusive lock), or a torn last
index line: reads skip a line without its newline and the next append under the file's lock cuts it off first. A failing
append cuts its partial line back, best effort.

**Other choices made while building (revisit with the capture and panel tasks):**

- *File key:* SHA-256 of `RecentPath.Normalize(path).ToUpperInvariant()` (the identity of recent files and tab colours,
  ADR 0059, compared without case as Windows does). Two spellings of one path share one history.
- *Opened* versions equal to the file's newest version are not added again (`AlreadyCurrent`): reopening an unchanged file
  adds nothing. Saves, external changes and restores are always added, even with equal bytes.
- *Deleted* may be recorded without content (hash null, length 0); every other kind needs bytes or a hash already stored.
- *Existing blob:* not written again when its length matches (content addressed); a blob of the wrong length is rewritten.
  Reads always verify the SHA-256 and report `Corrupt`/`Missing`, never throw. *Superseded by the folio-d64.1.6 addendum:
  a blob of the right length is compared before it is trusted and repaired.*
- *Total cap* counts distinct blob bytes on disk, each once; index files are not counted (a few hundred bytes a version).
  Retention order: age, then versions per file, then the total, oldest first across all files (equal times by line order).
- *Disabled* stops recording only; existing history stays readable and is still trimmed by maintenance.
- *Rewrite drops unknown lines:* an index is rewritten only when retention removes lines; torn or unknown lines (for example a
  kind a later Folio adds) are dropped by that rewrite. A later version of the format should keep unknown lines verbatim.
  *Superseded by the folio-d64.1.6 addendum: unknown lines are kept verbatim.*
- *Deletion safety (ADR 0829):* only plain files directly in `blobs` (`<64 hex>`, `<64 hex>.<32 hex>.tmp`) and `files`
  (`<64 hex>.jsonl`, `.lock`, `.jsonl.<32 hex>.tmp`); links and other names are counted as ignored and never followed or
  deleted; a `History`, `blobs` or `files` that is a link (or a file) makes every operation refuse, and nothing is created
  through it.

## Addendum: read-only version views in the page (folio-d64.1.3)

Built to the "Viewing" decision above. The History panel (folio-d64.1.4) and capture (folio-d64.1.1/.2) are other tasks; this is the
page's two views, their bridge messages and the thin sending API in `Folio.ViewModels`.

- **Bridge (M9, additive, `protocolVersion` stays 1; `Milestone` gained `M9`).** Generated C# regenerated with `gen:bridge`.

  | Message | Direction | Payload | Result |
  |---|---|---|---|
  | `history.openDiff` | host to page, request, 60 s | `{docId, left, right, differsOnlyInEncoding?}` | `{kind}` or error `not_found` |
  | `history.openVersion` | host to page, request, 60 s | `{docId, version}` | `{kind}` or error `not_found` |
  | `history.close` | host to page, event | `{docId}` | none; ignored when none is open |
  | `history.state` | page to host, event | `{docId, open, kind?, changeCount?, currentChange?, closeReason?}` | none |

  A version is `{text, label, languageId}`: the text as Core decoded it (line terminators kept, chunked above 1 MiB like `doc.open`),
  a caption such as `14:02 · agent`, and the language of its format. `kind` is `diff`, `rendered` or `text`: what the page chose.
  `closeReason` reuses `DiffCloseReason` (`user`, `host`, `documentReplaced`). The page reports `history.state` when a view opens (a
  diff after it has compared), when the current change moves (F8) and when it closes. Separate from `diff.*` on purpose: that view's
  contract is "the live model on the right, accept into it" (ADR 0350, 0351), this one has no model of the document at all.
- **Read-only, three layers.** (1) The versions live in models of their own (`createModel`), made for the view and disposed with it;
  the Raw editor's model, `DiffView` and the session are never passed to it. (2) Every Monaco editor is created `readOnly: true`
  (diff: also `originalEditable: false`, `renderMarginRevertIcon: false`) and each sub-editor gets `readOnly` and `domReadOnly` again
  after creation, because the diff widget re-derives sub-editor options on layout changes. (3) There is no accept, revert or restore
  action, no key for one and no code path from the view to the session or to `doc.applyEdits`. Tests type, select-all, delete, cut,
  undo, redo and press Alt+Enter on both sides and compare both sides' text, the live document and the `doc.changed` events.
  Monaco's own "cannot edit in read-only editor" message appears when a user types; Escape dismisses it first, then clears a
  selection, then closes the view (the existing diff view has the same order).
- **Layout and focus restore.** `ViewLayout.setHistoryOpen` only toggles `hidden` on the editor, splitter, preview and diff panes (as
  `setDiffOpen` does), so modes, split ratio, scroll, an open disk diff and its state are untouched while the view is open. The
  view remembers `document.activeElement` when it first opens (a second open while it is open keeps the first) and, on close,
  focuses that element again; if it is gone or cannot take focus, the diff view or Raw editor does, as the diff view does. After
  `documentReplaced` it does not take focus. The e2e tests compare the host's data attributes, the panes' `hidden` flags and boxes
  and the tagged focused element before and after, in Raw, Rendered and Split, with and without a disk diff open.
- **Diff.** Monaco's diff editor in `renderSideBySide` with `ignoreTrimWhitespace: false` and `hideUnchangedRegions` as the existing
  view (3 lines of context). F8 and Shift+F8 (capture phase, wrapping), Escape closes, a polite `role="status"` line: `Change 2 of 5`,
  `No differences`, `Differs only in line endings or encoding` (when the host sets `differsOnlyInEncoding` and no change is shown:
  Monaco compares lines, not terminators, ADR 0350), `Comparing...`. Both sides are named for axe (`<label> (left, read-only)`).
  Themes use the same custom-property approach as `diff.css` (`history.css`) and the global Monaco theme.
- **Large text: same limits as the existing view.** Monaco's `maxFileSize` is 50 MB per side and its computation stops after 5 s
  (default `maxComputationTime`), exactly as for ADR 0351; the page also checks each side against 50 MB of UTF-8 and, if one is over,
  the status says `The right version is over 50 MB: shown without comparing` (or left, or both). Chunked transfer of a 60,000-line
  pair is tested; a version over 50 MB was not (see Not verified).
- **Rendered view.** A second `LivePreview` (the page's own preview class) draws into the history pane: same worker, sanitizer,
  DOMPurify hooks, URL policy, math, code and block renderers (a second `AsyncBlockHost` over the shared Mermaid, chart and map
  renderers and its own code toolbar). Nothing of the pipeline is copied. It is created on the first rendered version, so a page that
  never shows one has no second preview in its DOM. Each version is its own document (`<docId>#<n>`) with the open document's content
  policy; task checkboxes stay disabled (no `toggleTask`), a link never navigates the page and is not handed to the host (no
  `openLink`), remote content stays blocked (`requestRemote` answers no), nothing is reported to the host as a render
  (`render.completed` and the page's render state belong to the live document). The preview's size threshold applies (a large
  version shows its notice). The banner is the bar above it: "Viewing version", the label, "Read-only rendered version" and Close.
  The e2e test renders one hostile Markdown text in the live preview and as a version and requires identical HTML.
- **Which formats.** Rendered in the page: Markdown, CSV and TSV (the formats the page's preview renders). Everything else, **HTML
  included**, is read-only text in Monaco (`kind: text`). HTML's rendered view is the host's isolated WebView2 (ADR 0400, 0406), which the
  page cannot and must not host: a rendered HTML version needs a host-side view of a version, which the History panel task
  (folio-d64.1.4) has to decide; this task's bridge answers `text` for it, and the status says so.
- **Host API (ViewModels).** `BridgeSession.OpenVersionDiffAsync(older, newer, differOnlyInEncoding)`, `OpenVersionAsync(version)`,
  `CloseHistoryView()`, `HistoryView` (the kind or null), `HistoryChangeCount`, `HistoryCurrentChange` and the
  `HistoryViewStateChanged` event, in `BridgeSession.History.cs`. A new page load ends the state, as for the diff. Not added to
  `IEditorPageLink`: the panel task decides what its tab view model needs.
- **Not covered here.** Find acts on the version's Monaco editor (diff, text) through the existing router but not on the rendered
  version (the preview's find bar belongs to the live preview pane). Region cycling treats the view as the editor region. The outline,
  the "What changed" bar and the diff toolbar are hidden while a version view is open, as behind the diff.

### Retest when this contract changes

`src/Folio.Web/tests/unit/bridge/*` (goldens `tests/bridge-contract/valid/history.*.json`), `tests/Folio.Core.Tests/Bridge/*`,
`BridgeSessionHistoryViewTests`, `tests/e2e/history.spec.ts`, the history case of `a11y.spec.ts`, `viewLayout.test.ts`. `graphify affected
"ProtocolMap"` listed `catalogue.ts`, `client.ts`, `envelope.ts` and `contract.test.ts` on the page side.

## Addendum (2026-12-16, folio-d64.1.2): capture points, the queue and its backpressure, maintenance cadence

Status of this addendum: **Accepted (revisit)**, decided while wiring capture.

**Capture points (no extra read of a user file).** `DocumentLoadResult.Bytes` and `SaveResult.Bytes` now carry the bytes a load
read and a save wrote. `opened`: a file opened from disk, a session-restore load, Revert and Reopen with Encoding (each read
the file anyway; an unchanged file adds nothing, `AlreadyCurrent`). `external`: `ExternalChangeService.DeliverAsync`, only for
a path an open tab watches, with the monitor's bytes, hash and previous hash; the event as the monitor sent it, so bytes that
do not decode are still kept. `deleted`: without content, naming the previous hash. A rename away seen by the monitor is
recorded as `deleted` at the tab's path: the index line has no "renamed from" field and the new path is not an open tab.
`renamed`: Folio's own move of an open file (the tree's Rename), naming the stored hash. A change above the monitor's
`MaxContentBytes` arrives without bytes and is not kept (logged and counted). `saved`: Save, Save As and autosave (same path).
Replace in Files changes open tabs as unsaved edits, so their version is the next save.

**One queue, one worker (`HistoryRecorder`).** Captures are queued in the order the UI thread saw them and written by one
worker on the thread pool. One queue for all files keeps each file's versions in order (as required) and also keeps
cross-file order, keeps disk work single-file at a time (records are short: a blob write and a line), and lets maintenance run
on the same worker between records, so a pass never waits on Folio's own records and vice versa. A per-file queue would let a
slow file not hold up others, but the store's per-file lock already serialises each file and the cost is not worth the extra
moving parts now; revisit if one huge file's record measurably delays others.

**Backpressure: bounded, drop the oldest pending.** At most 256 captures and 64 MiB of pending content; a new capture that
would pass either drops the oldest pending captures (never the one in the store, never the new one; a single capture larger
than 64 MiB is kept when it is alone). Each drop is counted and logged with the hashed path. Rejected alternatives: blocking
the caller (the UI thread or the monitor's reader must never wait on disk), dropping the newest (the newest version is the one
a user most likely wants back), unbounded (an agent rewriting a large file in a loop on a slow disk would grow memory without
limit). The monitor's debounce already coalesces most bursts, so in practice the bound is reached only when the history disk is
much slower than the agent.

**Live switch.** `history.enabled`, `history.maxAgeDays`, `history.maxVersionsPerFile` and `history.maxTotalBytes` (additive
keys) map to `HistoryOptions` through `HistoryOptions.FromSettings` and are applied on every settings change. Off refuses new
captures, discards pending ones and the store refuses any record already started; existing history stays (and is trimmed).

**Maintenance cadence.** A pass is requested at startup idle (with the LaTeX build-folder pruner and the recent-list pruner),
after every 100 stored versions, and one hour after the previous timed request while Folio runs. Requests run on the
recorder's worker after the queued records, never on the UI thread. At exit the recorder stops accepting captures, cancels a
running pass at once, gives queued captures up to 3 s, then cancels and waits at most 2 s more; anything left is logged as
abandoned (it was not seen by the store, so nothing is half-written).

## Addendum (2026-12-16, folio-d64.1.4): the History panel, restore, settings

Status of this addendum: **Accepted (revisit)**, decided while building the panel.

**Panel.** One `HistoryPanelViewModel` per tab (`DocumentTabViewModel.HistoryPanel`, made on first use), shown by
`Controls/HistoryPanel` to the right of the tab's editor in the tab content template (a 300 px column after the editor, so Tab
reaches it after the editor, as it is drawn). Versions newest first: kind ("Opened", "Changed outside Folio" for `external`,
"Saved by you", "Restored", "Deleted", "Renamed"), relative time ("5 min ago", "yesterday 14:02") with the exact local time as the
tooltip, size and size change against the next older version with content. Notes above the list: history is off; a change too
large to keep ("A change at 14:02 (600 MB) was too large to keep", remembered by `HistoryCapture.LastNotKept` for at most 256
files while Folio runs, forgotten when a newer version of that file is stored or its history is cleared). The empty list says
what history covers. The list follows the store: `HistoryRecorder.Recorded` (after every record, on its worker) becomes
`HistoryCapture.Changed` on the UI thread; an open panel of that file reads its list again and updates its rows in place (same
row objects for the same index lines), so a selection survives a new version. `IHistoryStore` gained the browsing half
(`ListAsync`, `ReadAsync`, `ClearFileAsync`, `ClearAllAsync`, `GetSpaceUsedAsync`, `RootDirectory`) so the panel and Settings go
through the same seam as the recorder.

**Selection.** One selected version: `OpenVersionAsync` (rendered for Markdown, CSV, TSV; text otherwise). Two: `OpenVersionDiffAsync`
with the older on the left. More than two: a status line says to select one or two. An empty selection keeps what is shown. Captions sent to the page carry seconds ("23:15:40 · agent"): agents often write
twice in a minute, and the two sides of a diff must not read the same. Compare
with current (the buffer, labelled "Current, not saved" when dirty) and Compare with previous are buttons; Enter in the list compares
with current. Versions are decoded with the document's detection rules (`DocumentCodec.Decode`) off the UI thread; a newer selection
makes an older answer stale (generation counter). `differsOnlyInEncoding` is set when the bytes differ and the texts have the same
lines (equal after CR LF and CR become LF), because Monaco compares lines, not terminators. A deleted version without content, a
blob that is missing or damaged, or bytes that look binary say so in the status line and show nothing.

**HTML versions: source in the page (decided).** A version of an HTML file is shown as read-only text in the page, as folio-d64.1.3
built it, not rendered in the host's isolated HTML view. Rendering an old version would need a second isolated WebView2 (or reusing
the live one, which would swap the user's view and its script and remote-content state) fed from bytes Folio did not read from the
file, and it would run an old version's markup with the tab's current script setting; the source view has none of those risks and
the diff, which is what a user checking an agent's change needs, is a source diff anyway. Revisit if users ask to see an old HTML
version rendered. While a version view is open, an HTML or LaTeX tab shows its editor page alone (`TabEditor.Panes`,
`DocumentTabViewModel.IsHistoryViewOpen` from the page's `history.state`), because in Rendered mode the page has no width; closing
the view gives the mode back. Focus Next Region treats the page as shown meanwhile.

**Shortcut: Ctrl+Alt+H** for View > Local History (`view.history`, also in the Command Palette). Checked against the command
registry (no other command and no scoped gesture uses it; the test asserts exactly one), Monaco's default keybindings (none on
Ctrl+Alt+H) and the page's own keys (Alt+Shift+O outline, F8 changes, Ctrl+F find); the page forwards it like every registry gesture
(ADR 0123). Ctrl+Alt is AltGr on some layouts, as for the existing Ctrl+Alt+S and Ctrl+Alt+P; no layout in Windows' list maps
AltGr+H to a character we know of, but that was not tested on every layout.

**Restore (owner decision q41).** (How the bytes are decoded changed: see the addendum of 2026-12-21, folio-yzu.4.) The version's bytes are decoded with the tab's encoding (`ForcedEncoding` = the tab's kind). When
they are not valid in it (or not text), Folio asks: "Restore as text?" naming the tab's encoding and how the bytes read with the
detection rules (with the replacement character for unreadable bytes when that decode is lossy); declined, nothing changes; bytes that look binary
are refused with a message. The target is `TextDocument.Create(text, tab encoding, tab new-line ending, tab disk state)`: the
version's text with its own line terminators, the tab's encoding and BOM, so the next save writes the tab's encoding. The
replacement goes through `IEditorPageLink.ReplaceThroughPageAsync` exactly like Replace in Files: one `doc.applyEdits` batch (one
Monaco undo step, `pushStackElement` before and after), Core takes it from the echo, a keystroke that races it wins and the restore
reports "Not restored: the document changed meanwhile". The wire reason is `revert`: the page treats every host edit alike, and a new
`restore` value would be a bridge contract change with no difference in behaviour. The version view is closed first so the user
sees the restored text in the editor. A read-only tab cannot restore (button disabled, status says why).

**When `restored` is recorded (decided).** Not at restore time: the file has not changed then (SPEC 5.3), so there is no version to
record. The tab remembers the restored text; the next successful save whose text is exactly that text is recorded as `restored`
instead of `saved` (`HistoryCapture.Saved(result, kind)`), and any save clears the memory. A restore followed by edits and a save
is a `saved` version: what was written is no longer the restored version.

**Clear.** "Clear this file's history..." in the panel and "Clear history..." (all files) in Settings > Files > Local history, each
behind a confirmation that says the files themselves are not changed and that it cannot be undone. Both go through
`HistoryCapture`, which raises `Changed` so open panels empty themselves. Settings also shows the space used ("3 MB used, for 2
files", measured when the window opens and after a clear) and the history folder with "Open folder..." (a "Stored history" card,
present only when the app passes a history service). The existing cards were reworded: the switch says where to find the versions,
the caps say what happens at the limit, and the age error reads "History age must be from 1 to 3650 days".

**Focus.** A new last region, `FocusRegion.History`, right of everything (an HTML tab's isolated view included). F6 gives the
version list the keyboard (its selected row, else the first, else Close); Esc in the panel closes it (and the version view).
Everything has a UI Automation name; the list rows read "Changed outside Folio, 5 min ago, 8 B, +4 B"; the view status and the
action status are polite live regions.

**Not verified.** Keyboard focus in the panel was not checked with real input (the WPF test window is never activated; the UI test
drives UI Automation patterns). The panel with a real screen reader. A restore into a tab of several megabytes (the line diff runs on
the thread pool above 256 KB, as for Replace in Files, but was not timed). AltGr layouts for Ctrl+Alt+H.

## Addendum (2026-12-17, folio-d64.1.6): existing blobs are checked before they are trusted; unknown index lines are kept

Status of this addendum: **Accepted (revisit)**, decided while hardening `HistoryStore` and `HistoryIndex`.

### Existing blob trust

**The problem.** A record skipped the blob write when a blob of the same length existed. A blob damaged on disk (bit rot, a
partial or wrong copy the user put back) was then never repaired by a new copy of the same content; reads reported it `Corrupt`
for ever.

**Decision.**

- *Compare, not re-hash.* A record has the new content in memory and has already computed its SHA-256, which is the blob's name.
  So an existing blob of the right length is checked by comparing its bytes with the new content (streamed in 1 MB reads, file
  opened with `SharedFile.Sharing`): equal bytes mean the blob hashes to its name. This is the same check as a SHA-256 of the
  blob and cheaper (a memory compare instead of a second hash). A blob that differs is written again with `AtomicFile` (temp,
  flush, replace) and the repair is logged (warning, no path). A wrong length is rewritten as before.
- *Verified once per process while unchanged.* Each `HistoryStore` remembers the blobs it has verified as (length, last write time
  UTC): blobs it wrote, blobs a compare found correct, and blobs a read found correct (the read hashes them anyway). A record
  finding a remembered blob with the same length and last write time trusts it without reading it. A read that finds a blob
  damaged forgets it, so the next record of that content compares and repairs it. The memory holds at most 4096 blobs (about
  100 bytes each) and is emptied when full; the cost of emptying is one more compare per blob recorded again.
- *Cost bound.* At most one read of an existing blob per blob per process while its length and write time stay the same, plus one
  after each read that found it damaged, plus one after each emptying of the memory. Measured on the dev machine (Release, warm
  file cache, 50 MB of random bytes): the record's own SHA-256 of the content 23 ms; a duplicate record with the blob remembered
  26 to 29 ms (the hash only); a duplicate record in a new process (hash + compare of the 50 MB blob) 35 to 40 ms; reading and
  hashing the blob instead would cost 32 ms on top of the record's hash. A cold cache adds a sequential read of the blob (not
  measured). The per-version cap is `HistoryOptions.MaxVersionBytes` (512 MB by default), so the worst single compare is a read of
  512 MB, once per process.
- *Known gap, accepted.* Damage that keeps both the length and the last write time (true bit rot) is not seen by a record of a
  remembered blob; it is seen by the next read (which always verifies), and that read makes the following record repair it. A new
  process compares on its first duplicate record.
- *Concurrency.* The check and the repair run under the shared store lock, as the blob write always did: maintenance (trim,
  collection, clears) holds it exclusively, so a repair never races a collection. Within one process a striped lock (32 stripes by
  the hash's first byte) serialises check-and-repair of a blob, so two records of the same content do not read the blob while the
  other replaces it (a reader's open handle would make the replace fail). Between two Folio processes that can still happen: the
  replace is retried for about 0.15 s (`AtomicFile`) and a record that still fails returns `Failed` and is logged; the damaged blob
  is repaired by a later record. A record that names a stored hash without bytes (rename, restore of a stored version) cannot
  repair; it is unchanged.

### Unknown index lines and the format's forward-compatibility rule

**The problem.** A retention rewrite re-serialised the entries it understood and dropped every other line, so it would lose
entries a later Folio writes (a new kind, a new form of a member) and members it adds to known lines.

**Decision: no version field; "unknown lines are kept" is the rule.**

- A rewrite writes every kept line back *verbatim* (its exact bytes, including CR LF and members this Folio does not know) and in
  file order; it never re-serialises an entry.
- A line this Folio does not understand is kept when it is complete (ends with `\n`) and is a JSON object with a `time` string in
  round-trip format (`"O"`). Retention trims such a line by its time only (older than the age limit); it is not counted against,
  or trimmed by, the per-file count or the total, which it cannot be evaluated against. If it has a top-level `hash` that is a
  SHA-256, the blob it names is kept by collection while the line is kept (that blob is outside the total cap's accounting).
  Listing still skips and counts it (`SkippedLines`), as before.
- Dropped by a rewrite, as before: a torn last line (no `\n`), and complete lines that are not JSON objects with such a `time`
  (no Folio writes them). An index from which retention removes nothing is not rewritten and stays byte for byte.
- *The rule for later versions of the format:* add members and kinds freely; keep `time` (round-trip format, on every line) and
  the meaning of `time` and `hash`; never require an older Folio to understand a line to keep it. A change that cannot follow
  these rules uses a new index file name, so an older Folio does not trim it.
- While here: a `length` that is not a number made the parser throw `InvalidOperationException` (it only caught `JsonException`);
  such a line is now an unknown line.

**Tests.** `HistoryStoreRepairTests` (11): a damaged blob of the right length repaired by a new process's record and in the same
process after its write time changed; bit rot that keeps the write time repaired after a read finds it; the cost bound (no compare
for the writer, one compare per new process, one more after the write time changes, none after a verifying read); 8 concurrent
records of damaged content all `Stored`, one repair; unknown lines verbatim and in order through a per-file trim, their blob kept;
a known line with an extra member kept verbatim; torn and non-object lines still dropped; unknown lines trimmed by age with their
blob released; an index without removals left byte for byte. The existing `HistoryStoreTests` (43) pass unchanged.

## Addendum (2026-12-18, folio-a0n.2): files that usually hold secrets are never recorded

Status of this addendum: **Accepted (revisit)**, decided while building it (ADR 0839 decision 6).

**The problem.** History copies every open tab's versions into the data folder for 30 days. Opening a `.env` or a private key would
copy the secret there, outside the folder the user protects (and outside any `.gitignore` or secret scanner).

**Decision: a built-in list of file-name patterns history never records** (`Folio.Core.History.HistoryExclusions`).

- *What is skipped:* everything. No blob, no index line, no `opened` version, no `deleted` or `renamed` line, no "too large to keep"
  note. The recorder refuses the capture before it is queued (its bytes are not kept even in memory; counted as
  `HistoryRecorderCounts.Excluded`) and the store refuses it again (`HistoryRecordStatus.Excluded`), so a caller that goes around the
  recorder cannot record one either. The tab itself is unaffected: it opens, saves and follows outside writes as usual.
- *Matching:* the file name only (folders do not matter), the whole name, case-insensitive, with Windows' rules: trailing dots and
  spaces dropped (`.env.` opens `.env`), an alternate data stream suffix ignored (`secrets.json:x`), `\` and `/` both separators, a
  drive-relative `C:.env` understood. Globs: `*` any run, `?` one character. No file system access.
- *The list* (`HistoryExclusions.BuiltIn`, shown in Settings in four groups):
  - Environment files: `.env`, `.env.*`, `*.env`.
  - Keys and certificates: `*.pem`, `*.key`, `*.p12`, `*.pfx`, `*.ppk`, `*.jks`, `*.keystore`, `id_rsa`, `id_dsa`, `id_ecdsa`,
    `id_ecdsa_sk`, `id_ed25519`, `id_ed25519_sk`. Public keys (`*.pub`) are not excluded: they are meant to be shared. `*.pem` also
    covers public certificates; that false positive is accepted.
  - Passwords and tokens: `.npmrc`, `.pypirc`, `.netrc`, `_netrc`, `.pgpass`, `.git-credentials`, `.htpasswd`, `credentials` (the AWS
    file), `credentials.json`, `secrets.json`, `*.kdbx`. Binary files are recorded like any other (the store keeps bytes, not text), so
    `*.kdbx`, `*.p12`, `*.pfx`, `*.jks` are listed even though Folio rarely opens them.
  - Infrastructure: `*.tfvars`, `*.tfvars.json`, `*.tfstate`, `*.tfstate.backup` (Terraform state holds resource secrets in plain text).
  - *Leaning:* a false positive only means a file has no history; a false negative keeps a secret for weeks. So the list errs towards
    excluding (`*.env`, `.npmrc` without a token, a public `*.pem`). Not listed because too generic to name a secret: `config.json`
    (also Docker's credential file), `secrets.yaml`, `*.asc`, `settings.json`.
- *Templates are kept:* `.env.example`, `.env.sample`, `.env.template`, `.env.dist` (`HistoryExclusions.EnvironmentTemplates`). They are
  committed to version control for everyone to read, by convention hold placeholders only, and agents edit them often; their history
  is worth having. A user who puts real values in one gets history for it (the cost of the exception, accepted).
- *User patterns:* not in this task. The settings schema has no list-of-strings setting kind yet (only bool, int, long, double and
  enums); adding one is its own change. Follow-up folio-a0n.4 (`history.exclude`); the built-in list stays non-removable.
- *History already recorded for a now-excluded name is left alone* (not purged at startup). The rules above say history is removed
  only by retention or by the user's explicit clear ("Disabled stops recording only"; Clear this file's history and Clear history ask
  first), and an automatic purge would be a new kind of silent deletion. Such history can only predate this change (M9 builds), ages
  out with `history.maxAgeDays` (30 days by default), and the panel says so: for an excluded file the History panel's note reads
  "History is off for this file: files named like .env usually hold secrets, so Folio does not keep their versions." and, when older
  versions are listed, adds that they are removed as they age or now with Clear this file's history. With nothing listed the empty
  line says "No versions are kept for this file." Revisit (a purge in maintenance, under the exclusive lock, by the index's `path`) if
  the owner prefers.
- *Settings:* Files > Local history gets a read-only card "Files history never keeps" with the reason and the patterns by group
  (`SettingsViewModel.HistoryExcludedPatternsText`, automation id `Settings_HistoryExcluded`); searchable by "secrets", "env",
  "credentials" and similar.
- *Known gaps:* the test is on the name as Folio was given it; an 8.3 short name (`CREDEN~1.JSO`) or a hard link or symbolic link with an
  ordinary name to a secret file is not recognised (resolving them would need file system calls on every capture). A secret in a file
  with an ordinary name (`notes.md`) is recorded; the list is about names, not content.

## Addendum (folio-a0n.4): user exclusion patterns, `history.exclude`

Status: Accepted (revisit). Completes the "user patterns" item of the secret files addendum above.

- *Setting:* `history.exclude`, a list of file-name globs, default empty, besides the non-removable built-in list. It is the first
  list-of-strings setting, so the schema gained a **string-list kind**: value type `StringListSetting` (immutable, value equality so
  the settings records still compare by value, collection expressions work), `Parsers.StringList(maxCount, maxLength, validateItem,
  duplicates)`, `Writers.StringList` (a JSON array). Limits: at most 100 patterns (`HistorySettings.MaxExcludePatterns`), at most 260
  characters each. Rules (`HistoryExclusions.ValidatePattern`, one function for the file, the Settings window and the matcher): not
  empty or blank, no `\` or `/` (the test is on the file name only), none of `: " < > |` or a control character, no leading or
  trailing space and no trailing dot (Windows drops them from a name, so such a pattern could never match). `*` and `?` are the only
  wildcards, case-insensitive, same matcher as the built-in list.
- *Invalid values:* as for every other setting, a bad value is ignored as a whole (the default, empty list, applies) and one warning
  names the key and the first bad entry. A file edited by hand with one bad pattern therefore loses all user patterns until fixed; the
  Settings window never writes such a list (an invalid edit is shown with the reason and not saved), and `SettingsStore.Update` refuses
  one. Repeats (without case) are kept once, silently. A file without the key needs no migration.
- *Matching:* `HistoryExclusions.Match(path, userPatterns)` tries the built-in list first (its environment templates stay exempt), then
  the user's patterns; a user match has group `HistoryExclusionGroup.User`. A user pattern may name an environment template
  (`.env.example`): the user asked. `HistoryOptions.ExcludedPatterns` carries the list from settings; `HistoryRecorder.Capture`,
  `HistoryStore.RecordAsync` (status `Excluded`, reason says it was excluded in Settings) and `HistoryCapture.External` check it, and
  a change applies at once like the other history settings.
- *Existing history:* the same rule as the secret files: not purged automatically. The History panel lists the earlier versions and says
  they go with retention or with "Clear this file's history".
- *Panel note:* "History is off for this file: its name matches *.secret, a name you excluded in Settings, so Folio does not keep its
  versions." for a user pattern; the secrets wording for a built-in match (also when both match). The note follows the setting while the
  panel is open.
- *Settings UI:* Files > Local history, below the read-only "Files history never keeps" card, a card "Your own excluded names": one text
  box per pattern (saved when the box loses focus; an invalid entry shows the reason and is not saved) with a Remove button, and an
  add box with Add (Enter adds). Plain WPF bindings to `SettingsViewModel.UserHistoryExclusions` and `HistoryExclusionRowViewModel`; every
  control has an automation name. The row `history.exclude` in `SettingsCatalog` gives search, the changed marker and reset to default.

### Platforms

- **Logic:** Core: `StringListSetting`, the schema kind, `HistoryExclusions` (matching and validation), `HistoryOptions`. ViewModels:
  the list model and the panel note. The shell only binds them (one XAML card), so a WinUI 3 port rewrites no logic.
- **Semantics:** the glob rules are OS-neutral (`*`, `?`, whole file name, no separators). Case-insensitivity and the rejection of
  trailing dots and spaces and of `: " < > |` follow Windows file names. For a Linux or macOS port: case-sensitive names (macOS usually
  is not) need a per-platform comparison in `GlobMatches`, and `ValidatePattern` should then allow the characters those systems allow
  (`:`, trailing dot or space) while still refusing a separator. Not built now (no port is planned in M9); the settings file format
  needs no change for it.

## Addendum 2026-12-21 (folio-yzu.4): Restore reads a version as the preview does

Status: Accepted (revisit). Replaces how the restore section above decodes a version.

"Valid in the tab's encoding" was taken as "is in the tab's encoding". It is not: Windows-1252 accepts almost any bytes and UTF-16 almost any even
number of them. A UTF-8 version restored into a tab that had become Windows-1252 turned "café" into "cafÃ©" and was reported as a success, while the
preview above it showed it correctly.

- **Reading** (`VersionReading`, Core): the bytes are decoded by the detection rules, which the preview uses, and in the tab's encoding.
  - Both give the same text (plain ASCII, the usual case): that text, nothing to say.
  - The bytes say what they are (byte order mark, valid UTF-8, UTF-16 by its NUL bytes) and it is not the tab's encoding: the detected text. The
    status line says how it was read and what saving writes.
  - Not valid in the tab's encoding: asked first, as before.
  - Detection had to guess (Windows-1252 against a tab without a byte order mark), read damaged text, or saw binary data, while the bytes are
    valid in the tab's encoding: the user picks between the two readings. This is the file the user reopened with another encoding because
    detection is wrong for it.
- **Writing:** when the tab's encoding cannot hold the text, Restore says which characters and where (the report of Save with Encoding,
  ADR 0220) and offers to change the tab's encoding with it, to the version's own one (UTF-8 when even that cannot hold it). Declined,
  nothing changes. Ctrl+Z brings the text back; the encoding stays changed until the user changes it, as after Save with Encoding.
- **The same mistake elsewhere:** not found. Compare with current, Compare with previous and the activity feed's Show changes decode with
  detection. Revert reads the file with detection and takes the detected encoding with the text. Reopen with Encoding is the user's explicit choice.
  The append path (ADR 0846) continues only UTF-8 and encodings with a byte order mark, which the old bytes settle.
- Tests: `VersionReadingTests` (Core), `HistoryPanelViewModelTests.Restore_*`.

### Platforms

- **Logic:** Core and ViewModels; the dialogs are the existing seam (`IDialogService`). Nothing changes for a macOS shell.
- **Data and protocol:** none. The iOS companion does not restore.

## Addendum 2026-12-21 (folio-yzu.4): history limits are written when the field is left

Every other number in Settings is written as it is typed. For the three history limits that was dangerous: typing 150 stored 1, then 15, then
150, and a clean-up in between deletes versions for good. They are checked while typing (the error shows at once) and written when the user is
done: leaving the field, Enter, the + and - buttons, a value set through UI Automation, or closing the window
(`SettingsViewModel.CommitHistoryLimitsCommand`, `NumberField.CommitCommand`). The recorder and the store only ever see written settings, so no
clean-up can run on a value being edited. Switching to another window does not write a half-typed value.

**Platforms:** the rule is in ViewModels; a macOS shell calls the same command from its field's end-editing event. Nothing stored differs.

## Addendum 2026-12-21 (folio-yzu.4): the size cap is also enforced by bytes stored

A pass every 100 versions or every hour let an agent that rewrites a large file store many times the cap in between (100 versions of 100 MB
against 1 GiB). The recorder now also counts the bytes of new content since the last pass: at an eighth of the cap it asks for a pass (after the
queued records, as before), and at a quarter the pass runs before the next record, because a queue that is never empty would put it off for ever.
History can therefore exceed the cap by about a quarter plus one version for a moment. Content that was already stored counts nothing.

**Platforms:** Core only; no platform service, nothing stored differs.
