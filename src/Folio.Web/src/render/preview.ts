/**
 * The live Markdown preview in the preview pane (folio-7aq.14; ADR 0214 to 0217).
 *
 * - Renders only while the pane is shown (Rendered or Split). Edits are debounced by coalescing
 *   (ADR 0214): the edits of one task are batched (a zero-delay timer), at most one render is in
 *   flight, and every edit made while it runs is folded into a single follow-up render of the newest
 *   text. An idle preview therefore starts rendering at once (no fixed delay is added to the
 *   latency), and a busy one never queues stale work. Parsing runs in the render worker (ADR 0213).
 * - Results are applied in order. A result for a document that is no longer open is dropped; a
 *   result for an older version is applied (it is newer than what the pane shows) and the newest
 *   version is rendered right after it. Only the newest (seq, version) completes the render state
 *   and is reported with `render.completed`.
 * - A large patch is applied in time slices (folio-8gx.8, ADR 0807): a first render shows its top while the rest is
 *   built, a patch of shown content changes the DOM only in its last slice. The render stays in flight (edits fold into
 *   one later render) and pending until the last slice; another document, a close or dispose cancels it.
 * - A render that takes far too long is stopped by the backend (`RenderTimeoutError`, folio-927.6, ADR 0862): the pane says
 *   so and completes. A later change of the text is rendered again, but not at once: see {@link Stalled}.
 * - The DOM is patched per block (`patch.ts`), never rebuilt on a keystroke. Scroll position is kept
 *   across re-renders (anchored on the first visible block), and across a page reload or a reopen
 *   of the same document through `sessionStorage` (the source line at the top of the pane).
 * - Above `largeFile.previewThresholdBytes` (UTF-8 size of the text) the pane shows a notice and
 *   nothing is parsed (SPEC 5.10). Formats other than Markdown show a notice until their preview
 *   task lands (HTML). CSV and TSV render a sortable table through the table backend (folio-7aq.17,
 *   ADR 0250 to 0253) with the same scheduling, stale-result dropping and `render.completed` as Markdown.
 * - Links never navigate the page; in-document `#fragment` links scroll the pane, every other link is
 *   handed to the host (`link.open`, folio-7aq.5, ADR 0232), which decides what may open.
 * - Each document has a content policy (ADR 0233, 0234): its folder for relative images, and whether
 *   remote images load. When remote images or chart data were left out, a bar above the content offers
 *   "Load for this document" (`content.requestRemote`); the host answers with a new policy. A CSV/TSV
 *   table loads nothing, so it always hides the bar.
 */
import { toPageAddress } from '../bridge/documentAddress';
import type { CommentMark, CommentPassageNone, ContentPolicy, ImageShowPayload, IssuesMarksPayload, RenderCompletedPayload, RenderReportProblem, RenderReportResult, ViewMode } from '../bridge/protocol';
import { intersectsLines } from '../editor/changedRegions';
import { type BlockLines, EMPTY_MARKS, type MarksState, separatorSlots, stepMark } from '../editor/changeMarks';
import type { DocumentObserver } from '../editor/session';
import { type AsyncBlockHost, type BlockRunResult, PAGE_ERROR_ATTRIBUTE, type Patience } from './asyncBlockHost';
import { type DataUse, samePolicy } from './chartData';
import { CommentLayer } from './commentLayer';
import { IssueLayer } from './issueMarks';
import { type SourceLines, sourceLinesOf } from './previewPassage';
import type { TaskToggleOutcome, TaskToggleRequest } from '../editor/taskToggle';
import { MissingBlockError, type MountedBlock, type PatchResult, type PatchSlicing, type PatchStats, type PatchTask, SLICE_BUDGET_MS, startPatch, yieldToHost } from './patch';
import { whenImagesSettled } from './imageSettle';
import type { RenderRequest, RenderResponse } from './renderer';
import { RenderTimeoutError, RETRY_PENDING_MS, RETRY_QUIET_MAX_MS, RETRY_QUIET_MS, retryPauseMs } from './renderLimit';
import { TableView } from '../csv/tableView';
import { emptyResponse, type TableBackend, type TableResponse } from '../csv/table';
import { logKindOf, type LogKind } from '../log/logIndex';
import { LogView, type PreparedLog } from '../log/logView';
import { type ImageSource, ImageView, type ImageZoom } from '../image/imageView';
import { type Anchor, buildScrollMap, lineForY, type ScrollMap, yForLine } from './scrollMap';
import { ScrollSync, type ScrollSurface } from './scrollSync';
import { NO_CONTENT, resourceBaseOf } from './urlPolicy';
import { captureCellPlace, type CellPlace, openedParts, reopenParts, topOfPlace } from '../notebook/place';
import { type ImageFailed, MAX_PROBLEM_TEXT, MAX_PROBLEMS, scanRenderProblems } from './renderReport';

/** Core's default for `largeFile.previewThresholdBytes` (5 MiB), used until the host sends one. */
export const DEFAULT_PREVIEW_THRESHOLD_BYTES = 5 * 1024 * 1024;
/**
 * Delay between an edit and the start of its render when no render is running. Zero: measured in
 * Edge (ADR 0214), a 25 ms trailing delay only added 25 ms to every keystroke, because the in-flight
 * coalescing already keeps bursts from queueing work.
 */
export const DEBOUNCE_MS = 0;

/** The document the editor session has open, as the preview sees it. `getText` reads the live model. */
export interface PreviewDocument {
  readonly docId: string;
  /** The page's `doc.open` number (same seq as `view.ready`). */
  readonly seq: number;
  readonly version: number;
  readonly languageId: string;
  /** Read-only documents never toggle task checkboxes. Absent (tests): treated as read-only. */
  readonly readOnly?: boolean;
  /** Follow end is on (ADR 0846): a log view that shows the end keeps showing it. Absent: off. */
  readonly followEnd?: boolean;
  getText(): string;
}

/** Where renders are computed: the worker in the page, an in-process renderer in tests. */
export interface RenderBackend {
  /** Rejects with a `RenderTimeoutError` when the render was stopped because it took too long. */
  render(request: RenderRequest): Promise<RenderResponse>;
  /** Nothing waits for the requests made so far any more; the backend ends them soon. */
  abandon?(): void;
  dispose(): void;
}

export interface EditorScrollSurface extends ScrollSurface {
  onDidScroll(listener: () => void): { dispose(): void };
}

/** The text marked elements are described by, and the label of the deletion separator (ADR 0834). */
const CHANGED_LABEL = 'Changed outside Folio';
const REMOVED_LABEL = 'Content removed here';

/** How an element is drawn: the 1.8 s flash alone (`fade`), the steady mark playing the fade first (`new`), the steady mark. */
function markLook(state: MarksState, fresh: boolean): string {
  return state.mode === 'fade' ? 'fade' : fresh ? 'new' : 'steady';
}

export interface PreviewOptions {
  /** A comment mark was activated (ADR 0869): the ids of its comments. */
  readonly activateComments?: (ids: string[]) => void;
  /** Speaks `text` politely (a live region): the separator F8 stopped at (ADR 0834). */
  readonly announce?: (text: string) => void;
  /** The preview pane (`#folio-preview`, the scroll container). */
  readonly root: HTMLElement;
  readonly backend: RenderBackend;
  /** Builds the CSV/TSV table (parse, sort, cap); without it CSV and TSV show the "no preview" notice. */
  readonly tableBackend?: TableBackend;
  readonly emit: (payload: RenderCompletedPayload) => void;
  /** True while the shown preview lags the document (feeds the page render state, ARCHITECTURE 10.1). */
  readonly setPending: (pending: boolean) => void;
  /** The editor's scroll surface for Split-mode sync; absent in tests that do not need it. */
  readonly editorScroll?: EditorScrollSurface;
  /** Keeps the top line across page reloads; `undefined` keeps it in memory only. */
  readonly storage?: Pick<Storage, 'getItem' | 'setItem'> | undefined;
  readonly now?: () => number;
  /** requestAnimationFrame by default. */
  readonly schedule?: (fn: () => void) => void;
  /** Heading ids carry this prefix (Markdown module default, ADR 0212). */
  readonly idPrefix?: string;
  /** A link other than an in-document `#fragment` was clicked: ask the host (`link.open`). */
  readonly openLink?: (docId: string, href: string) => void;
  /**
   * The user asked to load remote content for the document (`content.requestRemote`). Resolves when the
   * host answered; the new policy arrives through {@link LivePreview.setContentPolicy}.
   */
  readonly requestRemote?: (docId: string) => Promise<boolean>;
  /**
   * Page renderers of async blocks (math fonts, code toolbars; later diagrams, ADR 0260). When given,
   * a render completes (`render.completed`, the page render state) only after its blocks settled.
   */
  readonly asyncBlocks?: AsyncBlockHost;
  /**
   * The data files the shown blocks use (`content.dataFiles`, ADR 0310 addendum), once they have settled: when the list changed, and
   * when a change named a file none of them uses. Absent: nothing is reported.
   */
  readonly reportDataFiles?: (docId: string, urls: string[]) => void;

  /**
   * A task checkbox was clicked (folio-7aq.12, ADR 0280-0283): write the toggle into the source buffer.
   * Without it every checkbox stays disabled. The preview then re-renders from the edited buffer; it never
   * flips a checkbox by itself.
   */
  readonly toggleTask?: (request: TaskToggleRequest) => TaskToggleOutcome;
  /**
   * A task checkbox click that did not become an edit, and why (folio-6e8): written to the Folio log so a lost toggle
   * says where it stopped. Absent: nothing is reported.
   */
  readonly reportTaskClick?: (message: string) => void;
  /**
   * The tab's zoom, for a picture's own size (ADR 0875). Without it a picture has a zoom of its own.
   */
  readonly zoom?: ImageZoom;
  /**
   * Time slicing of large patches (folio-8gx.8, ADR 0807). Defaults: {@link SLICE_BUDGET_MS} of work per slice,
   * `performance.now`, and {@link yieldToHost} (an ordinary-priority task) between slices. `false` patches in one task,
   * as before folio-8gx.8.
   */
  readonly slicing?: Partial<PatchSlicing> | false;
}

/** Statistics of the last applied render, for tests and diagnostics. */
export interface PreviewRenderInfo {
  readonly id: number;
  readonly version: number;
  readonly workMs: number;
  readonly durationMs: number;
  readonly stats: PatchStats;
}

interface Shown {
  readonly docId: string;
  readonly seq: number;
  readonly version: number;
}

interface InFlight extends Shown {
  readonly id: number;
  readonly startedAt: number;
  readonly policy: ContentPolicy;
  /** The render options this request was made with (`#optionsEpoch`). */
  readonly epoch: number;
}

/** A patch being applied in slices (folio-8gx.8): the render stays in flight until its last slice. */
interface Applying {
  readonly request: InFlight;
  readonly task: PatchTask;
}

/**
 * The open document's last render was stopped because it took too long (ADR 0862). The next render waits until the text was
 * left alone for a moment and, from the second stopped render in a row, for a growing pause (`renderLimit.ts`). A render that
 * ends, another document or closing it forgets this.
 */
interface Stalled {
  readonly docId: string;
  /** Renders stopped in a row. */
  readonly count: number;
  readonly retryAt: number;
  /** When the text changed first since the last render started; undefined while it has not. */
  waitingSince: number | undefined;
  /** The user came back to the rendered view: try without waiting. */
  now: boolean;
}

const STOPPED_NOTICE = 'This document takes too long to show, so its preview was stopped.';
const STOPPED_EDITABLE = `${STOPPED_NOTICE} Nothing is lost: switch to Raw to read and edit the text. The preview tries again when the text changes.`;
const STOPPED_READ_ONLY = `${STOPPED_NOTICE} The document itself was not changed.`;
const PAUSED_NOTICE =
  'The preview of this document is paused, because it took too long to show several times. Nothing is lost. The text changed since then, and the preview tries again after a while. To try now, switch to Raw and back.';

interface ScrollAnchor {
  readonly node: Node | undefined;
  readonly offsetWithin: number;
  readonly line: number;
  readonly atTop: boolean;
  /** For a notebook: the part of the cell at the top, to find it again when the cell itself is drawn anew. */
  readonly cell?: CellPlace;
}

/** A block whose data file changed is drawn again after these waits when that fails: the file may be half written, or being replaced. */
const RETRY_DATA_MS: Patience = [1000, 2000];

function usesAny(use: DataUse, files: ReadonlySet<string>): boolean {
  for (const file of use.files) if (files.has(file)) return true;
  return false;
}

const STORAGE_PREFIX = 'folio.preview.topLine.';

/** True when `text` takes more than `limit` bytes as UTF-8. Exact, and O(1) when the answer is obvious. */
export function exceedsUtf8Bytes(text: string, limit: number): boolean {
  if (text.length > limit) return true; // at least one byte per UTF-16 unit
  if (text.length * 3 <= limit) return false; // at most three bytes per unit (a pair is 4 for 2)
  let bytes = 0;
  for (let i = 0; i < text.length; i++) {
    const c = text.charCodeAt(i);
    if (c < 0x80) bytes += 1;
    else if (c < 0x800) bytes += 2;
    else if (c >= 0xd800 && c <= 0xdbff && i + 1 < text.length) {
      const d = text.charCodeAt(i + 1);
      if (d >= 0xdc00 && d <= 0xdfff) {
        bytes += 4;
        i++;
      } else bytes += 3;
    } else bytes += 3;
    if (bytes > limit) return true;
  }

  return false;
}

function formatBytes(bytes: number): string {
  if (bytes >= 1024 * 1024) return `${String(Math.round((bytes / (1024 * 1024)) * 10) / 10)} MB`;
  return `${String(Math.round(bytes / 1024))} KB`;
}

/** What the pane shows its document as. */
type PaneKind = 'markdown' | 'table' | 'log' | 'image';

/** What the blocks of the pane are drawn from: Markdown, or a notebook (ADR 0875). They are blocks of the same kind, patched the same way. */
type BlockSource = 'markdown' | 'ipynb';

function blockSourceOf(languageId: string): BlockSource | undefined {
  const id = languageId.trim().toLowerCase();
  return id === 'markdown' || id === 'ipynb' ? id : undefined;
}

/** The async blocks' result, held back until the images still loading have settled too (ARCHITECTURE 10.1). */
function withImages(blocks: BlockRunResult | Promise<BlockRunResult> | undefined, images: Promise<void> | undefined): BlockRunResult | Promise<BlockRunResult> | undefined {
  if (images === undefined) return blocks;
  return Promise.all([blocks, images]).then(([result]) => result ?? { blocks: 0, errors: 0 });
}

export class LivePreview {
  readonly #root: HTMLElement;
  readonly #content: HTMLElement;
  readonly #notice: HTMLElement;
  readonly #bar: HTMLElement;
  readonly #barText: HTMLElement;
  readonly #barButton: HTMLButtonElement;
  readonly #openLink: ((docId: string, href: string) => void) | undefined;
  readonly #requestRemote: ((docId: string) => Promise<boolean>) | undefined;
  readonly #toggleTask: ((request: TaskToggleRequest) => TaskToggleOutcome) | undefined;
  readonly #reportTaskClick: ((message: string) => void) | undefined;
  readonly #policies = new Map<string, ContentPolicy>();
  #shownPolicy: ContentPolicy | undefined;
  #remoteBlocked = 0;
  /** Charts of the shown render whose data was left out because remote content is blocked; known once the blocks settled. */
  #remoteCharts = 0;
  #requesting = false;
  readonly #backend: RenderBackend;
  readonly #tableBackend: TableBackend | undefined;
  readonly #table: TableView | undefined;
  readonly #log: LogView;
  readonly #emit: (payload: RenderCompletedPayload) => void;
  readonly #announce: ((text: string) => void) | undefined;
  readonly #setPending: (pending: boolean) => void;
  readonly #storage: Pick<Storage, 'getItem' | 'setItem'> | undefined;
  readonly #now: () => number;
  readonly #schedule: (fn: () => void) => void;
  readonly #idPrefix: string;
  readonly #sync: ScrollSync | undefined;
  readonly #disposers: (() => void)[] = [];
  readonly #topLines = new Map<string, number>();

  #doc: PreviewDocument | undefined;
  #mode: ViewMode = 'raw';
  #threshold = DEFAULT_PREVIEW_THRESHOLD_BYTES;
  #shown: Shown | undefined;
  #mounted: MountedBlock[] = [];
  #mountedId: number | null = null;
  #mountedDocId: string | undefined;
  /**
   * The text (document, open and version) the mounted Markdown blocks were rendered from, and so the text their task
   * markers' offsets belong to. Unlike `#shown` it stays set while a render of the same text runs again (another
   * threshold or language, a refused toggle), because the DOM, and every offset in it, is unchanged until that render
   * is patched in (folio-6e8).
   */
  #mountedText: Shown | undefined;
  /** What the pane shows: Markdown (or notebook) blocks, the CSV/TSV table or the rows of a log (ADR 0874). */
  #kind: PaneKind | undefined;
  readonly #image: ImageView;
  /** The image file of the open document, as the host said last (`image.show`). */
  #imageFile: ImageShowPayload | undefined;
  /** What the mounted blocks were drawn from; undefined while there are none. */
  #blockSource: BlockSource | undefined;
  /**
   * Bumped by every change that alters what a render of the same text shows: the table view options, the document's
   * language, the preview threshold, a refused task toggle (folio-8gx.13). A render that started under an older epoch
   * is shown but never reported complete: `#finish` renders again.
   */
  #optionsEpoch = 0;
  #lineCount = 1;
  #map: ScrollMap | undefined;
  #inFlight: InFlight | undefined;
  readonly #slicing: PatchSlicing | undefined;
  /** The sliced patch running now; `#inFlight` is its request meanwhile, so edits fold into one later render. */
  #applying: Applying | undefined;
  /** A heading the outline asked for that the sliced patch had not inserted yet; revealed when it finished. */
  #pendingReveal: number | undefined;
  #dirtySince: number | undefined;
  #timer: ReturnType<typeof setTimeout> | undefined;
  /** `#timer` waits to try a stalled document again. */
  #timerIsRetry = false;
  #stalled: Stalled | undefined;
  #nextId = 0;
  #pending = false;
  #restoreTop = false;
  /** The change marks to draw (ADR 0834); drawn once the render of the document's current version is in the DOM. */
  #marks: MarksState = EMPTY_MARKS;
  /** The elements that carry a mark now, with how they were drawn (`markLook`). */
  readonly #marked = new Map<Element, string>();
  /** The "Content removed here" separators in the DOM, and the blocks they stand in front of. */
  #separators: HTMLElement[] = [];
  /** The version of the text the DOM shows (set when a render is patched in); undefined for none. */
  #renderedVersion: number | undefined;
  /** The mark F8 went to last, so the next F8 continues from it. */
  #navCurrent: Element | undefined;
  /** Hidden text that marked elements point to with `aria-describedby`; created with the first mark. */
  #markDescription: HTMLElement | undefined;
  /** The comment marks of the document's current text (ADR 0869) and the layer that draws them. */
  #comments: readonly CommentMark[] = [];
  readonly #commentLayer: CommentLayer;
  /** The marks on issue ids (ADR 0880): they follow the article by themselves. */
  readonly #issueLayer: IssueLayer;
  #saveScheduled = false;
  #last: PreviewRenderInfo | undefined;
  #disposed = false;
  readonly #asyncBlocks: AsyncBlockHost | undefined;
  /** The request whose async blocks are still settling (the preview stays pending meanwhile). */
  #settling: number | undefined;
  readonly #reportDataFiles: ((docId: string, urls: string[]) => void) | undefined;
  /** Data files that changed and whose blocks were not drawn again yet: the pane was hidden, or a patch was running. */
  readonly #changedFiles = new Set<string>();
  /** The list the host was told last, with its document; empty: it must be told again; undefined: it was told nothing yet. */
  #reportedFiles: string | undefined;
  /** Themed re-renders of async blocks, and blocks drawn again from changed data, still running (ADR 0293, 0310). */
  #refreshing = 0;
  /** `blockErrors` of the shown render (re-sent when the pane is shown again). */
  #shownErrors = 0;
  /** The worker's error when the shown render failed as a whole (a notice is shown instead), for `render.report`. */
  #renderFailure: string | undefined;

  constructor(options: PreviewOptions) {
    this.#root = options.root;
    this.#backend = options.backend;
    this.#tableBackend = options.tableBackend;
    this.#emit = options.emit;
    this.#announce = options.announce;
    this.#setPending = options.setPending;
    this.#storage = options.storage;
    this.#now = options.now ?? ((): number => performance.now());
    this.#schedule = options.schedule ?? ((fn): void => void requestAnimationFrame(fn));
    this.#idPrefix = options.idPrefix ?? 'user-content-';
    this.#openLink = options.openLink;
    this.#requestRemote = options.requestRemote;
    this.#asyncBlocks = options.asyncBlocks;
    this.#reportDataFiles = options.reportDataFiles;
    this.#toggleTask = options.toggleTask;
    this.#reportTaskClick = options.reportTaskClick;
    const slicing = options.slicing;
    this.#slicing =
      slicing === false
        ? undefined
        : {
            budgetMs: slicing?.budgetMs ?? SLICE_BUDGET_MS,
            now: slicing?.now ?? ((): number => performance.now()),
            yieldToHost: slicing?.yieldToHost ?? yieldToHost,
          };

    const doc = this.#root.ownerDocument;
    // The remote-content bar (ADR 0234): app UI, outside the document's content and painted above it
    // (preview.css isolates the content's stacking context), so the document cannot cover or fake it.
    this.#bar = doc.createElement('div');
    this.#bar.className = 'folio-remote-bar';
    this.#bar.setAttribute('role', 'region');
    this.#bar.setAttribute('aria-label', 'Remote content');
    this.#bar.hidden = true;
    this.#barText = doc.createElement('span');
    this.#barText.className = 'folio-remote-bar-text';
    this.#barButton = doc.createElement('button');
    this.#barButton.type = 'button';
    this.#barButton.className = 'folio-remote-bar-load';
    this.#barButton.textContent = 'Load for this document';
    this.#bar.append(this.#barText, this.#barButton);
    this.#notice = doc.createElement('div');
    this.#notice.className = 'folio-preview-notice';
    this.#notice.setAttribute('role', 'status');
    this.#notice.hidden = true;
    this.#content = doc.createElement('article');
    this.#content.className = 'folio-markdown';
    this.#root.append(this.#bar, this.#notice, this.#content);
    this.#commentLayer = new CommentLayer({
      root: this.#root,
      content: this.#content,
      activate: (ids) => options.activateComments?.(ids),
    });
    this.#issueLayer = new IssueLayer({
      root: this.#root,
      content: this.#content,
      slicing: this.#slicing ?? { budgetMs: Number.POSITIVE_INFINITY, now: this.#now, yieldToHost },
    });
    this.#disposers.push(() => {
      this.#issueLayer.dispose();
    });
    if (this.#tableBackend !== undefined) {
      this.#table = new TableView(doc, {
        changed: () => {
          this.#tableOptionsChanged();
        },
      });
      this.#root.append(this.#table.element);
    }

    this.#log = new LogView(doc, {
      root: this.#root,
      changed: () => {
        this.#tableOptionsChanged();
      },
      scrollTo: (top) => {
        this.#scrollTo(top);
      },
      rendered: () => {
        this.#syncMarks(true);
      },
      announce: (text) => this.#announce?.(text),
      slicing: this.#slicing ?? { budgetMs: Number.POSITIVE_INFINITY, now: this.#now, yieldToHost },
    });
    this.#disposers.push(() => {
      this.#log.dispose();
    });

    this.#image = new ImageView(doc, options.zoom);
    this.#root.append(this.#image.element);

    const previewSurface: ScrollSurface = {
      scrollTop: () => this.#root.scrollTop,
      maxScrollTop: () => Math.max(0, this.#root.scrollHeight - this.#root.clientHeight),
      setScrollTop: (top) => {
        this.#root.scrollTop = top;
        return this.#root.scrollTop;
      },
      lineAt: (top) => this.#lineAtTop(top),
      topForLine: (line) => this.#topOfLine(line),
    };
    const editor = options.editorScroll;
    if (editor !== undefined) {
      this.#sync = new ScrollSync(editor, previewSurface, { now: this.#now, schedule: this.#schedule });
      const sub = editor.onDidScroll(() => {
        this.#sync?.scrolled('editor');
      });
      this.#disposers.push(() => {
        sub.dispose();
      });
    }

    const onScroll = (): void => {
      if (this.#kind === 'log') this.#log.scrolled();
      this.#sync?.scrolled('preview');
      this.#scheduleSaveTopLine();
    };
    const onClick = (e: MouseEvent): void => {
      if (this.#onTaskClick(e)) return;
      this.#onLinkClick(e);
    };
    const onAuxClick = (e: MouseEvent): void => {
      if (e.target instanceof Element && e.target.closest('a') !== null) e.preventDefault();
    };
    const onLoadRemote = (e: MouseEvent): void => {
      e.preventDefault();
      e.stopPropagation();
      this.#loadRemote();
    };
    this.#root.addEventListener('scroll', onScroll, { passive: true });
    this.#root.addEventListener('click', onClick);
    this.#root.addEventListener('auxclick', onAuxClick);
    this.#barButton.addEventListener('click', onLoadRemote);
    this.#disposers.push(() => {
      this.#root.removeEventListener('scroll', onScroll);
      this.#root.removeEventListener('click', onClick);
      this.#root.removeEventListener('auxclick', onAuxClick);
      this.#barButton.removeEventListener('click', onLoadRemote);
    });

    if (typeof ResizeObserver !== 'undefined') {
      const observer = new ResizeObserver(() => {
        this.#map = undefined;
        if (this.#kind === 'log') this.#log.relayout();
        if (this.#kind === 'image') this.#image.layout();
        this.#issueLayer.layout();
        this.#commentLayer.layout(); // the pane, the zoom, a picture or a diagram changed where the blocks are
      });
      observer.observe(this.#root);
      observer.observe(this.#content);
      if (this.#table !== undefined) observer.observe(this.#table.element);
      observer.observe(this.#log.element);
      this.#disposers.push(() => {
        observer.disconnect();
      });
    }
  }

  /** What the pane shows, for tests and diagnostics. */
  get shown(): Shown | undefined {
    return this.#shown;
  }

  /** The log view, while the pane shows one: it has its own find (the filter), selection and Select All. */
  get log(): LogView | undefined {
    return this.#kind === 'log' ? this.#log : undefined;
  }

  /** The picture view, while the pane shows one: it scrolls by itself, so it takes the focus. */
  get image(): ImageView | undefined {
    return this.#kind === 'image' ? this.#image : undefined;
  }

  get lastRender(): PreviewRenderInfo | undefined {
    return this.#last;
  }

  get scrollSync(): ScrollSync | undefined {
    return this.#sync;
  }

  /** The editor session's document observer, bound to this preview. */
  get observer(): DocumentObserver {
    return {
      opened: (doc) => {
        this.open(doc);
      },
      changed: (doc) => {
        this.changed(doc);
      },
      readOnlyChanged: (doc) => {
        this.readOnlyChanged(doc);
      },
      languageChanged: (doc) => {
        this.languageChanged(doc);
      },
      marksChanged: (doc, state) => {
        this.setMarks(doc, state);
      },
      commentMarksChanged: (doc, marks) => {
        this.setCommentMarks(doc, marks);
      },
      closed: () => {
        this.closed();
      },
    };
  }

  // ---- Inputs from the editor session and the host -------------------------------------------

  /** `doc.open` (a new seq). The DOM of the same document is kept and patched. */
  open(doc: PreviewDocument): void {
    if (doc.docId !== this.#doc?.docId) this.#issueLayer.set(undefined);
    if (doc.docId !== this.#mountedDocId) {
      this.#clearContent();
      this.#changedFiles.clear(); // the new blocks read their files now
      this.#restoreTop = true;
    }

    if (this.#inFlight !== undefined && this.#inFlight.docId !== doc.docId) this.#abandonRender();
    if (this.#stalled?.docId !== doc.docId) this.#stalled = undefined;

    this.#doc = doc;
    this.#syncTasks();
    this.#dirtySince = this.#now();
    this.#refresh(0);
  }

  /** `doc.setOptions` changed the read-only state: the task checkboxes follow without a render. */
  readOnlyChanged(doc: PreviewDocument): void {
    if (this.#doc?.docId !== doc.docId) return;
    this.#doc = doc;
    this.#syncTasks();
  }

  /** A content change the session forwarded (user, undo, redo or host). */
  changed(doc: PreviewDocument): void {
    if (this.#doc?.docId !== doc.docId) return;
    this.#doc = doc;
    this.#dirtySince ??= this.#now();
    this.#refresh(DEBOUNCE_MS);
  }

  /**
   * The change marks of the document (folio-e33.7, folio-d64.2.1, ADR 0355, 0834): the blocks (or table rows) whose source
   * lines share a line with a run are marked, and a run between two blocks puts a separator between them. The marks are
   * drawn from `state` whenever the DOM shows the document's current text: at once when it does, otherwise when the render of
   * that version is patched in (the line numbers of `state` describe the text as it is now, not an older render). No runs
   * remove the marks at once.
   */
  setMarks(doc: PreviewDocument, state: MarksState): void {
    if (this.#doc?.docId !== doc.docId) return;
    this.#marks = state;
    this.#syncMarks();
  }

  /**
   * The comment marks of the document (ADR 0869), drawn beside the blocks that hold their passages. Like {@link setMarks} they
   * wait for the render of the text they belong to; no marks remove them at once.
   */
  setCommentMarks(doc: PreviewDocument, marks: readonly CommentMark[]): void {
    if (this.#doc?.docId !== doc.docId) return;
    this.#comments = marks;
    this.#syncComments();
  }

  /** `issues.marks` (ADR 0880): the issues whose ids are marked in the rendered text, whatever version of it the pane shows. */
  setIssues(payload: IssuesMarksPayload): void {
    if (this.#doc?.docId === payload.docId) this.#issueLayer.set(payload);
  }

  /**
   * The source lines of the blocks `range` touches (`comments.passage`), or why there are none. The lines are those of the
   * document's current text: while the pane shows an older one the answer is `pending`.
   */
  passageLines(range: Range | undefined): SourceLines | { readonly none: CommentPassageNone } {
    const doc = this.#doc;
    if (doc === undefined || !this.#visible()) return { none: 'notSupported' };
    if (this.#applying !== undefined || !this.#isCurrent()) return { none: 'pending' };
    if (this.#kind !== 'markdown' || this.#blockSource !== 'markdown') return { none: 'notSupported' };
    if (range === undefined || range.collapsed || !range.intersectsNode(this.#content)) return { none: 'noSelection' };
    return sourceLinesOf(this.#content, range) ?? { none: range.toString().trim() === '' ? 'noSelection' : 'noSource' };
  }

  /**
   * F8 (`dir` 1) / Shift+F8 (-1) in the rendered view: goes to the next / previous mark in document order, wrapping, and
   * scrolls only as needed. A marked block takes the focus (so a screen reader reads it and its description); a separator is
   * announced. False when nothing is marked. `first` goes to the first mark of the document, whatever was visited before (follow
   * mode, ADR 0835).
   */
  goToMark(dir: 1 | -1, first = false): boolean {
    if (this.#kind === 'log') return this.#renderedVersion === this.#doc?.version && this.#log.goToRun(this.#marks.runs, dir, first); // most rows are not elements
    const marks = [...this.#root.querySelectorAll<HTMLElement>('[data-folio-changed], [data-folio-removed]')];
    if (marks.length === 0) return false;
    const top = this.#root.getBoundingClientRect().top;
    const current = this.#navCurrent === undefined ? undefined : marks.indexOf(this.#navCurrent as HTMLElement);
    const index = first
      ? 0
      : stepMark(
          marks.map((m) => m.getBoundingClientRect().top - top),
          current === -1 ? undefined : current,
          dir,
        );
    const target = index === undefined ? undefined : marks[index];
    if (target === undefined) return false;
    this.#navCurrent = target;
    target.scrollIntoView({ block: 'nearest', inline: 'nearest' });
    if (target.hasAttribute('data-folio-removed')) {
      this.#announce?.(REMOVED_LABEL);
    } else {
      if (!target.hasAttribute('tabindex')) {
        target.setAttribute('tabindex', '-1');
        target.setAttribute('data-folio-nav-tabindex', 'true');
      }

      target.focus({ preventScroll: true });
    }

    return true;
  }

  /** `image.show`: what to show of the document's image file. A file that did not change costs nothing: its address is the same. */
  setImage(file: ImageShowPayload): void {
    this.#imageFile = file.url === undefined ? file : { ...file, url: toPageAddress(file.url) };
    if (this.#doc?.docId !== file.docId) return;
    this.#renderOptionsChanged();
    this.#dirtySince ??= this.#now();
    this.#refresh(0);
  }

  /** The content zoom changed. Everything else follows it by CSS. */
  zoomChanged(): void {
    if (this.#kind === 'image') this.#image.layout();
  }

  /** The document's language changed (`doc.setOptions`, Save As). */
  languageChanged(doc: PreviewDocument): void {
    if (this.#doc?.docId !== doc.docId) return;
    this.#doc = doc;
    this.#renderOptionsChanged(); // markdown <-> notice: render again, also after a render in flight
    this.#dirtySince ??= this.#now();
    this.#refresh(0);
  }

  /** The session closed its document. */
  closed(): void {
    this.#marks = EMPTY_MARKS;
    this.#syncMarks();
    this.#comments = [];
    this.#syncComments();
    this.#issueLayer.set(undefined);
    this.#doc = undefined;
    this.#cancelApplying();
    this.#abandonRender();
    this.#stalled = undefined;
    this.#cancelTimer();
    this.#update();
  }

  setMode(mode: ViewMode): void {
    if (mode === this.#mode) return;
    const wasVisible = this.#visible();
    const enteringSplit = mode === 'split';
    this.#mode = mode;
    this.#map = undefined;
    this.#syncTasks();
    this.#updateSyncEnabled();
    if (!this.#visible()) {
      this.#cancelTimer();
      this.#update();
      return;
    }

    const stalled = this.#stalled;
    if (!wasVisible && stalled !== undefined) {
      // Coming back to the rendered view asks for the text as it is now, also while a stalled document is paused (ADR 0862).
      if (stalled.waitingSince !== undefined) this.#shown = undefined;
      stalled.now = !this.#isCurrent();
    }

    this.#redrawChangedData(); // what changed while the pane was hidden
    if (this.#isCurrent()) {
      this.#update();
      if (!wasVisible && this.#settling === undefined) this.#complete(this.#shown, 0, this.#shownErrors);
      if (enteringSplit) this.#schedule(() => this.#sync?.sync(this.#sync.lastSource));
      return;
    }

    this.#dirtySince ??= this.#now();
    this.#refresh(0);
  }

  /**
   * Scrolls the Markdown preview so source line `line` (a heading's, from the outline, folio-y2u.2, ADR 0531) is at the
   * top. The element is the heading whose `data-source-start` is that line; when the shown render has none (the text
   * changed since, or a table is shown) the scroll map places the line. Returns false when nothing is shown to scroll.
   * The scroll counts as programmatic, so Split-mode sync does not treat it as the user's. While a sliced first render is
   * still inserting blocks (folio-8gx.8) a heading not inserted yet is revealed when the render finished.
   */
  revealLine(line: number): boolean {
    const applying = this.#applying !== undefined;
    if (!this.#visible() || this.#kind !== 'markdown' || (this.#mounted.length === 0 && !applying)) return false;
    const rootBox = this.#root.getBoundingClientRect();
    const base = rootBox.top - this.#root.scrollTop;
    let target: number | undefined;
    for (const el of this.#content.querySelectorAll('h1, h2, h3, h4, h5, h6')) {
      if (Number(el.getAttribute('data-source-start')) !== line) continue;
      target = el.getBoundingClientRect().top - base;
      break;
    }

    this.#pendingReveal = target === undefined && applying ? line : undefined;
    if (this.#pendingReveal !== undefined) return true;
    target ??= yForLine(this.#scrollMap(), line);
    if (this.#sync !== undefined) this.#sync.setProgrammatic('preview', target);
    else this.#root.scrollTop = target;
    return true;
  }

  /** The size above which the preview shows a notice instead of rendering (the HTML export follows it too). */
  get thresholdBytes(): number {
    return this.#threshold;
  }

  /** `largeFile.previewThresholdBytes` from `bridge.hello` / `settings.changed`. */
  setThresholdBytes(bytes: number | undefined): void {
    const next = bytes !== undefined && Number.isFinite(bytes) && bytes > 0 ? bytes : DEFAULT_PREVIEW_THRESHOLD_BYTES;
    if (next === this.#threshold) return;
    this.#threshold = next;
    this.#renderOptionsChanged(); // a notice may become a rendering or the other way round, also after a render in flight
    if (this.#doc !== undefined) {
      this.#dirtySince ??= this.#now();
      this.#refresh(0);
    }
  }

  /**
   * The content policy of `docId` (from `doc.open` and `content.policy`). Absent fields mean nothing is
   * allowed. A change for the shown document renders it again.
   */
  setContentPolicy(docId: string, policy: ContentPolicy | undefined): void {
    const next: ContentPolicy = policy ?? NO_CONTENT;
    const previous = this.#policies.get(docId);
    if (previous !== undefined && previous.remoteAllowed === next.remoteAllowed && previous.resourceBase === next.resourceBase) return;
    this.#policies.set(docId, next);
    if (this.#doc?.docId !== docId) return;
    this.#dirtySince ??= this.#now();
    this.#refresh(0);
  }

  /**
   * The app theme or the preview's colours changed (ADR 0293): async blocks that bake colours into their output
   * (Mermaid) are drawn again. The preview stays pending until they are; `render.completed` is not sent again (the
   * document's version did not change).
   */
  refreshThemedBlocks(): void {
    if (this.#disposed || this.#kind !== 'markdown') return;
    const result = this.#asyncBlocks?.rerenderThemed(this.#content);
    if (!(result instanceof Promise)) return;
    this.#refreshing++;
    this.#update();
    const done = (): void => {
      this.#refreshing--;
      this.#update();
    };
    result.then(done, done);
  }

  /**
   * Data files of the document changed on disk (`content.dataChanged`, ADR 0310 addendum): the blocks that used one are drawn
   * again, and only those. The reader's place is kept, and what a block shows stays until its new drawing is ready. The
   * preview is pending meanwhile; `render.completed` is not sent again.
   */
  dataFilesChanged(docId: string, urls: readonly string[]): void {
    if (this.#disposed || this.#doc?.docId !== docId) return;
    for (const url of urls) this.#changedFiles.add(url);
    this.#redrawChangedData();
  }

  /** Draws the blocks again that used a file of `#changedFiles`; later, when the pane is hidden or a patch is running. */
  #redrawChangedData(): void {
    const host = this.#asyncBlocks;
    if (this.#changedFiles.size === 0 || host === undefined || !this.#visible() || this.#applying !== undefined) return;
    const files = new Set(this.#changedFiles);
    this.#changedFiles.clear();
    const uses = this.#kind === 'markdown' ? host.dataUses(this.#content) : [];
    if ([...files].some((f) => !uses.some((u) => u.files.has(f)))) this.#reportedFiles = ''; // the host follows one too many
    const errorsBefore = this.#pageErrors();
    const render = this.#mountedId;
    const result = host.redraw(this.#content, (use) => (usesAny(use, files) ? RETRY_DATA_MS : undefined), this.#keepingPlace);
    if (!(result instanceof Promise)) {
      this.#tellDataFiles();
      return;
    }

    this.#refreshing++;
    this.#update();
    const done = (): void => {
      this.#refreshing--;
      // A render patched in meanwhile waited for these blocks and counted them.
      if (this.#mountedId === render) this.#shownErrors = Math.max(0, this.#shownErrors + this.#pageErrors() - errorsBefore);
      this.#countRemoteCharts();
      this.#update();
      this.#tellDataFiles();
    };
    result.then(done, done);
  }

  /** Error boxes the page made in what is shown. */
  #pageErrors(): number {
    return this.#content.querySelectorAll(`[${PAGE_ERROR_ATTRIBUTE}]`).length;
  }

  /** Runs a change of a shown block's content without moving what the reader looks at. */
  readonly #keepingPlace = (draw: () => void): void => {
    const doc = this.#shown?.docId;
    if (doc === undefined || !this.#visible() || this.#applying !== undefined) {
      draw(); // nothing is shown, or a patch keeps the place itself
      return;
    }

    const anchor = this.#captureAnchor();
    draw();
    this.#map = undefined;
    this.#restoreScroll(anchor, doc);
  };

  /** Tells the host which data files the shown blocks use, when they have settled and it does not know. */
  #tellDataFiles(): void {
    const report = this.#reportDataFiles;
    const docId = this.#shown?.docId;
    if (report === undefined || docId === undefined || this.#disposed || this.#settling !== undefined || this.#refreshing > 0) return;
    if (this.#mode === 'raw' || this.#applying !== undefined) return;
    const uses = this.#kind === 'markdown' ? (this.#asyncBlocks?.dataUses(this.#content) ?? []) : [];
    const files = [...new Set(uses.flatMap((u) => [...u.files]))].sort();
    const list = JSON.stringify([docId, files]);
    if (list === this.#reportedFiles || (files.length === 0 && this.#reportedFiles === undefined)) return;
    this.#reportedFiles = list;
    report(docId, files);
  }

  /**
   * `render.report` (folio-8mi, ADR 0713): what the pane shows for `docId` now and the problems in it, read from the DOM.
   * The caller checks that `docId` is the open document. `imageFailed` is a test seam for images that did not load.
   */
  report(docId: string, imageFailed?: ImageFailed): RenderReportResult {
    const shown = this.#shown?.docId === docId ? this.#shown : undefined;
    const base = { blockErrors: shown === undefined ? 0 : this.#shownErrors, remoteBlocked: shown === undefined ? 0 : this.#remoteBlocked };
    const version = shown === undefined ? {} : { version: shown.version };
    if (!this.#visible()) return { state: 'hidden', ...version, ...base, problems: [], problemsOmitted: 0 };
    const pending = this.#doc?.docId !== docId || !this.#isCurrent() || this.#settling !== undefined || this.#refreshing > 0;
    const failure = this.#renderFailure;
    if (this.#kind === 'image' && failure !== undefined) {
      const notice = failure.slice(0, MAX_PROBLEM_TEXT);
      return { state: pending ? 'pending' : 'notice', ...version, ...base, notice, problems: [{ kind: 'render', message: notice }], problemsOmitted: 0 };
    }

    if (!this.#notice.hidden) {
      const notice = this.#notice.textContent.slice(0, MAX_PROBLEM_TEXT);
      const problems: RenderReportProblem[] = failure === undefined ? [] : [{ kind: 'render', message: notice }];
      return { state: pending ? 'pending' : 'notice', ...version, ...base, notice, problems, problemsOmitted: 0 };
    }

    // A table (CSV/TSV) has no error boxes, images or links: scanning it is harmless and finds nothing.
    const scanned = scanRenderProblems(this.#content, imageFailed);
    return {
      state: pending ? 'pending' : 'complete',
      ...version,
      ...base,
      problems: scanned.problems.slice(0, MAX_PROBLEMS),
      problemsOmitted: scanned.omitted,
    };
  }

  /** The policy the preview uses for `docId`. */
  contentPolicy(docId: string): ContentPolicy {
    return this.#policies.get(docId) ?? NO_CONTENT;
  }

  dispose(): void {
    this.#disposed = true;
    this.#cancelApplying();
    this.#marks = EMPTY_MARKS;
    this.#syncMarks();
    this.#cancelTimer();
    for (const d of this.#disposers) d();
    this.#backend.dispose();
    this.#tableBackend?.dispose();
  }

  // ---- Scheduling ------------------------------------------------------------------------------

  #hasContent(): boolean {
    return this.#kind === 'table' || this.#kind === 'log' || this.#kind === 'image' || this.#mounted.length > 0;
  }

  #visible(): boolean {
    return this.#mode !== 'raw';
  }

  #isCurrent(): boolean {
    const doc = this.#doc;
    const shown = this.#shown;
    return (
      doc !== undefined &&
      shown !== undefined &&
      shown.docId === doc.docId &&
      shown.seq === doc.seq &&
      shown.version === doc.version &&
      this.#shownPolicy === this.contentPolicy(doc.docId)
    );
  }

  /** Pending when the pane is shown and lags the document. */
  #update(): void {
    const pending = this.#visible() && this.#doc !== undefined && (!this.#isCurrent() || this.#settling !== undefined || this.#refreshing > 0);
    if (pending !== this.#pending) {
      this.#pending = pending;
      this.#setPending(pending);
    }
  }

  #refresh(delayMs: number): void {
    this.#update();
    // A render in flight picks the newest text up when it returns; a scheduled one reads it when it starts.
    if (!this.#pending || this.#inFlight !== undefined || this.#disposed) return;
    const wait = this.#retryWait();
    if (wait === undefined) {
      if (this.#timer !== undefined && !this.#timerIsRetry) return;
      this.#cancelTimer();
      this.#timer = setTimeout(() => {
        this.#timer = undefined;
        this.#start();
      }, delayMs);
      return;
    }

    this.#cancelTimer();
    this.#timerIsRetry = true;
    this.#timer = setTimeout(() => {
      this.#cancelTimer();
      this.#shown = undefined; // the paused notice was shown for this version
      this.#update();
      this.#start();
    }, wait);
    if (wait > RETRY_PENDING_MS) this.#showPaused();
  }

  #cancelTimer(): void {
    if (this.#timer !== undefined) clearTimeout(this.#timer);
    this.#timer = undefined;
    this.#timerIsRetry = false;
  }

  /** How long the next render of a stalled document waits; undefined when the document is not stalled. */
  #retryWait(): number | undefined {
    const stalled = this.#stalled;
    const doc = this.#doc;
    if (stalled === undefined || stalled.docId !== doc?.docId || blockSourceOf(doc.languageId) === undefined) return undefined;
    if (stalled.now) return 0;
    const now = this.#now();
    stalled.waitingSince ??= now;
    const quiet = Math.min(now + RETRY_QUIET_MS, stalled.waitingSince + RETRY_QUIET_MAX_MS);
    return Math.max(0, quiet - now, stalled.retryAt - now);
  }

  /** Stops waiting for the render in flight: its answer is dropped, and the backend ends it soon. */
  #abandonRender(): void {
    if (this.#inFlight === undefined) return;
    this.#inFlight = undefined;
    this.#backend.abandon?.();
  }

  #start(): void {
    const doc = this.#doc;
    if (doc === undefined || !this.#visible() || this.#inFlight !== undefined || this.#disposed) return;
    if (this.#isCurrent()) {
      this.#update();
      return;
    }

    const language = doc.languageId.trim().toLowerCase();
    const tabular = (language === 'csv' || language === 'tsv') && this.#table !== undefined && this.#tableBackend !== undefined;
    const log = logKindOf(language);
    const source = blockSourceOf(language);
    if (language === 'image') {
      // The host says what to show right after the document opened; until then the pane is pending.
      // The same after the document moved to another folder: only addresses in the folder the policy names are loaded.
      const file = this.#imageFile;
      const base = resourceBaseOf(this.contentPolicy(doc.docId));
      if (file?.docId === doc.docId && (file.url === undefined || (base !== undefined && file.url.startsWith(base)))) this.#startImage(doc, { docId: doc.docId, file });
      return;
    }

    if (source === undefined && !tabular && log === undefined && language !== 'svg') {
      this.#showNotice(doc, 'There is no preview for this file type yet. Switch to Raw to see the text.');
      return;
    }

    const text = doc.getText();
    if (exceedsUtf8Bytes(text, this.#threshold)) {
      this.#showNotice(
        doc,
        `Live preview is off: this document is larger than ${formatBytes(this.#threshold)} (setting largeFile.previewThresholdBytes). The editor works as usual.`,
      );
      return;
    }

    if (language === 'svg') {
      this.#startImage(doc, { docId: doc.docId, svg: text });
      return;
    }

    const request = this.#newRequest(doc);
    const policy = request.policy;
    if (tabular) {
      this.#startTable(request, text, language === 'tsv' ? 'tsv' : 'csv');
      return;
    }

    if (log !== undefined) {
      this.#startLog(request, text, log);
      return;
    }

    if (this.#stalled !== undefined) {
      this.#stalled.waitingSince = undefined;
      this.#stalled.now = false;
    }

    const baseId = this.#mountedDocId === doc.docId ? this.#mountedId : null;
    this.#backend.render({ id: request.id, text, baseId, policy, ...(source === 'ipynb' ? { format: 'notebook' as const } : {}) }).then(
      (response) => {
        this.#onResult(request, response);
      },
      (e: unknown) => {
        const message = e instanceof Error ? e.message : String(e);
        this.#onResult(request, { id: request.id, blocks: [], lineCount: 1, parseMs: 0, hastMs: 0, blocksMs: 0, remoteBlocked: 0, error: message }, e instanceof RenderTimeoutError ? e : undefined);
      },
    );
  }

  #newRequest(doc: PreviewDocument): InFlight {
    const policy = this.contentPolicy(doc.docId);
    const request: InFlight = { id: ++this.#nextId, docId: doc.docId, seq: doc.seq, version: doc.version, startedAt: this.#now(), policy, epoch: this.#optionsEpoch };
    this.#inFlight = request;
    return request;
  }

  // ---- Applying results ------------------------------------------------------------------------

  /** `stopped`: the render was stopped because it took too long (`response.error` is set too). */
  #onResult(request: InFlight, response: RenderResponse, stopped?: RenderTimeoutError): void {
    if (this.#inFlight?.id !== request.id || response.id !== request.id || this.#disposed) return; // dropped
    this.#inFlight = undefined;
    const doc = this.#doc;
    if (doc?.docId !== request.docId) {
      this.#refresh(0);
      return;
    }

    if (response.error !== undefined) {
      if (stopped === undefined) {
        this.#stalled = undefined;
        this.#failed(request, response.error);
        return;
      }

      const count = (this.#stalled?.count ?? 0) + 1;
      this.#stalled = { docId: doc.docId, count, retryAt: this.#now() + retryPauseMs(count, stopped.limitMs), waitingSince: undefined, now: false };
      this.#failed(request, response.error, doc.readOnly === false ? STOPPED_EDITABLE : STOPPED_READ_ONLY);
      return;
    }

    this.#stalled = undefined;
    if (response.unreadable !== undefined) {
      this.#unreadable(request, response.unreadable);
      return;
    }

    this.#renderFailure = undefined;
    const source = blockSourceOf(doc.languageId);
    // CSV -> Markdown, Markdown -> notebook (a language change): start from nothing
    if (this.#kind !== undefined && (this.#kind !== 'markdown' || (source !== undefined && this.#blockSource !== source))) this.#clearContent();
    this.#blockSource = source ?? 'markdown';
    let opened: ReadonlySet<string> = new Set();
    let anchor: ScrollAnchor | undefined;
    let focusedTask: string | undefined;
    const capture = (): void => {
      this.#removeSeparators(); // the patch walks the siblings of the blocks: nothing else may stand between them
      anchor = this.#captureAnchor();
      if (this.#blockSource === 'ipynb') opened = openedParts(this.#content);
      focusedTask = this.#focusedTaskMarker();
    };
    // Read before the patch inserts anything: reading it after would force a layout of what the first slice inserted.
    const scrollTop = this.#root.scrollTop;
    let task: PatchTask;
    try {
      // A first render mounts each batch's async blocks (code toolbars, diagrams) as it inserts the batch: mounted all at
      // the end, the toolbars of a long document made one long task and frame there (folio-kwn). `#patched`'s run counts
      // them and mounts the rest.
      const asyncBlocks = this.#asyncBlocks;
      const onInsert =
        asyncBlocks === undefined
          ? undefined
          : (nodes: readonly Node[]): void => {
              asyncBlocks.mountWithin(nodes);
            };
      task = startPatch(this.#content, this.#mounted, response.blocks, request.policy, this.#slicing, capture, onInsert);
    } catch (e) {
      if (!(e instanceof MissingBlockError)) throw e;
      // The worker assumed blocks this page no longer has: render everything again.
      this.#clearContent();
      this.#mountedDocId = request.docId;
      this.#refresh(0);
      return;
    }

    if (task.result !== undefined) {
      reopenParts(this.#content, opened);
      this.#patched(request, response, task.result, anchor, focusedTask, () => false);
      return;
    }

    // Sliced (folio-8gx.8, ADR 0807): the render stays in flight until the last slice, so an edit made meanwhile is
    // folded into one render after this one (ADR 0214) and the page stays pending; nothing else patches the content.
    this.#inFlight = request;
    this.#applying = { request, task };
    if (task.progressive) {
      // The top of a first render shows while the rest is built.
      this.#setNotice(undefined);
      this.#showKind('markdown');
    }

    const settled = (): boolean => {
      if (this.#applying?.task !== task) return false; // cancelled
      this.#applying = undefined;
      this.#inFlight = undefined;
      return !this.#disposed;
    };
    task.done.then(
      (result) => {
        if (!settled() || result === undefined) return;
        // Asked only when a saved position would be restored (folio-3h5): read here unconditionally, `scrollTop` forced a
        // layout of everything the last slice inserted, inside that slice's task, for every sliced render.
        reopenParts(this.#content, opened);
        this.#patched(request, response, result, anchor, focusedTask, () => this.#root.scrollTop !== scrollTop);
      },
      (e: unknown) => {
        if (!settled()) return;
        this.#failed(request, e instanceof Error ? e.message : String(e));
      },
    );
  }

  /** A notebook that cannot be read now, most often because it is being written (ADR 0875): the last good view stays, with a notice. */
  #unreadable(request: InFlight, reason: string): void {
    const kept = this.#mountedDocId === request.docId && this.#kind === 'markdown' && this.#blockSource === 'ipynb' && this.#mounted.length > 0;
    if (!kept) {
      this.#failed(request, reason, `${reason} Switch to Raw to see its text. The view comes back when the file can be read.`);
      return;
    }

    this.#renderFailure = reason;
    this.#keepingPlace(() => {
      this.#setNotice(`${reason} Below is the last version that could be read.`, true);
    });
    this.#finish(request, { created: 0, reused: this.#mounted.length, cloned: 0, removed: 0, shifted: 0 }, 1);
  }

  /** A render that failed as a whole: a notice instead of content. */
  #failed(request: InFlight, error: string, notice = `The preview could not be rendered: ${error}`): void {
    this.#clearContent();
    this.#renderFailure = error;
    this.#setNotice(notice);
    this.#setRemoteBlocked(0, request.policy);
    this.#finish(request, { created: 0, reused: 0, cloned: 0, removed: 0, shifted: 0 }, 1);
  }

  /**
   * The patch of `response` is in the DOM. `userScrolled` (called only when needed, since it reads layout): the pane was
   * scrolled while a sliced patch ran, so the
   * position saved for a reopened document is not restored over the user's scrolling.
   */
  #patched(request: InFlight, response: RenderResponse, result: PatchResult, anchor: ScrollAnchor | undefined, focusedTask: string | undefined, userScrolled: () => boolean): void {
    this.#mounted = result.mounted;
    this.#setNotice(undefined);
    this.#setRemoteBlocked(response.remoteBlocked, request.policy);
    this.#showKind('markdown');
    this.#syncTasks();
    this.#refocusTask(focusedTask);
    this.#mountedId = response.id;
    this.#mountedDocId = request.docId;
    this.#mountedText = { docId: request.docId, seq: request.seq, version: request.version };
    this.#lineCount = response.lineCount;
    this.#map = undefined;
    this.#restoreScroll(anchor, request.docId, userScrolled);
    const reveal = this.#pendingReveal;
    this.#pendingReveal = undefined;
    if (reveal !== undefined) this.revealLine(reveal);
    this.#renderedVersion = request.version;
    this.#syncMarks();
    this.#syncComments();
    // Blocks this patch kept that read a file which changed meanwhile, or read under another content policy (Save As, "Load
    // remote content"): drawn again, error boxes too (ADR 0310 addendum). `run` then waits for them and counts them.
    const changed = new Set(this.#changedFiles);
    this.#changedFiles.clear();
    void this.#asyncBlocks?.redraw(
      this.#content,
      (use) => (usesAny(use, changed) ? RETRY_DATA_MS : samePolicy(use.policy, request.policy) ? undefined : []),
      this.#keepingPlace,
    );
    const blocks = withImages(this.#asyncBlocks?.run(this.#content), whenImagesSettled(this.#content));
    this.#finish(request, result.stats, response.blockErrors ?? 0, blocks);
  }

  /** Stops a sliced patch (another document, close, dispose); the DOM keeps what it inserted so far. */
  #cancelApplying(): void {
    const applying = this.#applying;
    if (applying === undefined) return;
    this.#applying = undefined;
    this.#pendingReveal = undefined;
    this.#mounted = applying.task.cancel();
    this.#mountedId = null; // the worker cannot know which of its blocks the page holds now
    if (this.#inFlight?.id === applying.request.id) this.#inFlight = undefined;
  }

  // ---- CSV / TSV -------------------------------------------------------------------------------

  #startTable(request: InFlight, text: string, format: 'csv' | 'tsv'): void {
    const backend = this.#tableBackend;
    const view = this.#table;
    if (backend === undefined || view === undefined) return;
    const options = view.optionsFor(request.docId);
    backend
      .render({ id: request.id, text, format, headerRow: options.headerRow, sort: options.sort, limits: options.limits })
      .then(
        (response) => {
          this.#onTableResult(request, response);
        },
        (e: unknown) => {
          const message = e instanceof Error ? e.message : String(e);
          this.#onTableResult(request, emptyResponse(request.id, message));
        },
      );
  }

  #onTableResult(request: InFlight, response: TableResponse): void {
    const view = this.#table;
    if (view === undefined || this.#inFlight?.id !== request.id || response.id !== request.id || this.#disposed) return; // dropped
    this.#inFlight = undefined;
    const doc = this.#doc;
    if (doc?.docId !== request.docId) {
      this.#refresh(0);
      return;
    }

    let blockErrors = 0;
    if (response.error !== undefined) {
      blockErrors = 1;
      this.#clearContent();
      this.#renderFailure = response.error;
      this.#setNotice(`The preview could not be rendered: ${response.error}`);
      this.#setRemoteBlocked(0, request.policy);
    } else {
      this.#renderFailure = undefined;
      if (this.#kind !== undefined && this.#kind !== 'table') this.#clearContent(); // Markdown -> CSV (a language change)
      this.#setRemoteBlocked(0, request.policy); // a table loads nothing remote: never leave a Markdown bar over it
      view.apply(request.docId, response);
      this.#setNotice(undefined);
      this.#showKind('table');
      this.#mountedDocId = request.docId;
      this.#lineCount = response.lineCount;
      this.#map = undefined;
      this.#restoreScroll(undefined, request.docId);
      this.#renderedVersion = request.version;
      this.#syncMarks();
    }

    this.#finish(request, { created: 0, reused: 0, cloned: 0, removed: 0, shifted: 0 }, blockErrors);
  }

  // ---- Logs (ADR 0874) -------------------------------------------------------------------------

  #startLog(request: InFlight, text: string, kind: LogKind): void {
    this.#log.prepare(request.docId, kind, text.includes('\r') ? text.replace(/\r\n?/g, '\n') : text).then(
      (prepared) => {
        this.#onLogResult(request, prepared);
      },
      (e: unknown) => {
        if (this.#inFlight?.id !== request.id || this.#disposed) return;
        this.#inFlight = undefined;
        this.#failed(request, e instanceof Error ? e.message : String(e));
      },
    );
  }

  /** `prepared` is undefined when the filter changed meanwhile: the lines are filtered again. */
  #onLogResult(request: InFlight, prepared: PreparedLog | undefined): void {
    if (this.#inFlight?.id !== request.id || this.#disposed) return; // dropped
    this.#inFlight = undefined;
    const doc = this.#doc;
    if (prepared === undefined || doc?.docId !== request.docId || !this.#visible()) {
      this.#refresh(0);
      return;
    }

    this.#renderFailure = undefined;
    if (this.#kind !== undefined && this.#kind !== 'log') this.#clearContent(); // a language change
    this.#setRemoteBlocked(0, request.policy); // a log loads nothing
    this.#setNotice(undefined);
    this.#showKind('log');
    this.#mountedDocId = request.docId;
    this.#renderedVersion = request.version;
    this.#map = undefined;
    const follow = doc.followEnd === true;
    this.#log.commit(prepared, follow);
    // The view keeps the reader's place itself; only a document that was not shown before gets the saved one.
    if (this.#restoreTop && !follow) this.#restoreScroll(undefined, request.docId);
    this.#restoreTop = false;
    this.#syncMarks();
    this.#finish(request, { created: 0, reused: 0, cloned: 0, removed: 0, shifted: 0 }, 0);
  }

  // ---- Pictures (ADR 0875) ---------------------------------------------------------------------

  #startImage(doc: PreviewDocument, source: ImageSource): void {
    const request = this.#newRequest(doc);
    void this.#image.prepare(source).then((prepared) => {
      if (this.#inFlight?.id !== request.id || this.#disposed) return; // dropped
      this.#inFlight = undefined;
      if (this.#doc?.docId !== request.docId) {
        this.#refresh(0);
        return;
      }

      this.#renderFailure = prepared.failure;
      if (this.#kind !== undefined && this.#kind !== 'image') this.#clearContent(); // a language change
      this.#setRemoteBlocked(0, request.policy); // a picture loads nothing but itself
      this.#setNotice(undefined);
      this.#showKind('image');
      this.#mountedDocId = request.docId;
      this.#renderedVersion = request.version;
      this.#map = undefined;
      this.#image.commit(prepared);
      this.#syncMarks();
      this.#syncComments();
      this.#finish(request, { created: 0, reused: 0, cloned: 0, removed: 0, shifted: 0 }, prepared.failure === undefined ? 0 : 1);
    });
  }

  /** The table's header toggle, a header click or "Show more", or the filter of a log: render the same text again with the new options. */
  #tableOptionsChanged(): void {
    this.#renderOptionsChanged(); // sorting or paging moves rows: the marks are drawn again on the rows of the next render
    this.#dirtySince ??= this.#now();
    this.#refresh(0);
  }

  /** A render-affecting option changed: show nothing as current, also for a render in flight (`#optionsEpoch`). */
  #renderOptionsChanged(): void {
    this.#optionsEpoch++;
    this.#shown = undefined;
  }

  #showKind(kind: PaneKind): void {
    this.#kind = kind;
    this.#content.hidden = kind !== 'markdown';
    if (this.#table !== undefined && kind !== 'table') this.#table.element.hidden = true;
  }

  #finish(request: InFlight, stats: PatchStats, blockErrors: number, blocks?: BlockRunResult | Promise<BlockRunResult>): void {
    this.#shown = { docId: request.docId, seq: request.seq, version: request.version };
    this.#shownPolicy = request.policy;
    this.#settling = undefined;
    let errors = blockErrors;
    if (blocks instanceof Promise) {
      // Async blocks still settling (ADR 0260): stay pending; complete when they are done, if still current.
      this.#settling = request.id;
      blocks.then(
        (result) => {
          this.#settled(request, stats, blockErrors + result.errors);
        },
        () => {
          this.#settled(request, stats, blockErrors + 1);
        },
      );
    } else if (blocks !== undefined) {
      errors += blocks.errors;
    }

    if (request.epoch !== this.#optionsEpoch) {
      // A render option changed while this render ran: it shows the old options, so render again.
      this.#shown = undefined;
      this.#refresh(0);
      return;
    }

    const workMs = this.#now() - request.startedAt;
    const durationMs = this.#now() - (this.#dirtySince ?? request.startedAt);
    this.#last = { id: request.id, version: request.version, workMs, durationMs, stats };
    this.#root.dataset['folioPreviewVersion'] = String(request.version);
    this.#updateSyncEnabled();
    if (!this.#isCurrent()) {
      this.#refresh(0); // a newer version arrived meanwhile
    } else if (this.#settling === undefined) {
      this.#complete(this.#shown, durationMs, errors);
    } else {
      this.#update();
    }
  }

  /** The async blocks of `request` settled. Completes it if it is still what the pane shows and current. */
  #settled(request: InFlight, stats: PatchStats, blockErrors: number): void {
    if (this.#settling !== request.id || this.#disposed) return; // superseded
    this.#settling = undefined;
    const durationMs = this.#now() - (this.#dirtySince ?? request.startedAt);
    this.#last = { id: request.id, version: request.version, workMs: this.#now() - request.startedAt, durationMs, stats };
    if (this.#isCurrent()) this.#complete(this.#shown, durationMs, blockErrors);
    else this.#refresh(0);
  }

  #complete(shown: Shown | undefined, durationMs: number, blockErrors: number): void {
    if (shown === undefined) return;
    this.#shownErrors = blockErrors;
    this.#dirtySince = undefined;
    this.#countRemoteCharts();
    this.#update();
    this.#tellDataFiles();
    this.#emit({ docId: shown.docId, seq: shown.seq, version: shown.version, durationMs: Math.round(durationMs * 10) / 10, blockErrors });
  }

  /** A stalled document changed, and its next render is a long pause away: say so and complete, so nothing waits for it. */
  #showPaused(): void {
    if (this.#doc !== undefined) this.#showNotice(this.#doc, PAUSED_NOTICE, 'The preview is paused.');
  }

  /** A notice instead of a render. `failure`: the notice stands for a render that did not work, which is reported as one. */
  #showNotice(doc: PreviewDocument, message: string, failure?: string): void {
    this.#renderFailure = failure;
    this.#clearContent();
    this.#setNotice(message);
    this.#shown = { docId: doc.docId, seq: doc.seq, version: doc.version };
    this.#shownPolicy = this.contentPolicy(doc.docId);
    this.#setRemoteBlocked(0, this.#shownPolicy);
    this.#root.dataset['folioPreviewVersion'] = String(doc.version);
    this.#updateSyncEnabled();
    this.#complete(this.#shown, this.#now() - (this.#dirtySince ?? this.#now()), failure === undefined ? 0 : 1);
  }

  /** The blocks settled: how many charts wait for remote data. Until then the bar keeps the last count, so typing does not make it blink. */
  #countRemoteCharts(): void {
    if (this.#settling !== undefined || this.#shownPolicy === undefined) return;
    const uses = this.#kind === 'markdown' ? (this.#asyncBlocks?.dataUses(this.#content) ?? []) : [];
    const count = uses.filter((u) => u.remoteBlocked).length;
    if (count === this.#remoteCharts) return;
    this.#remoteCharts = count;
    this.#showRemoteBar(this.#shownPolicy);
  }

  /** `count`: the remote images the shown render left out. */
  #setRemoteBlocked(count: number, policy: ContentPolicy): void {
    this.#remoteBlocked = policy.remoteAllowed ? 0 : count;
    this.#showRemoteBar(policy);
  }

  /** Shows the remote-content bar when remote images or the data of charts were left out. */
  #showRemoteBar(policy: ContentPolicy): void {
    const images = this.#remoteBlocked;
    const charts = policy.remoteAllowed ? 0 : this.#remoteCharts;
    const show = images + charts > 0;
    if (show) {
      const what: string[] = [];
      if (images > 0) what.push(images === 1 ? '1 remote image' : `${String(images)} remote images`);
      if (charts > 0) what.push(charts === 1 ? 'data of 1 chart' : `data of ${String(charts)} charts`);
      this.#barText.textContent = `Remote content is blocked (${what.join(', ')}).`;
      this.#barButton.disabled = this.#requesting;
      this.#root.dataset['folioRemoteBlocked'] = String(images + charts);
    } else {
      delete this.#root.dataset['folioRemoteBlocked'];
    }

    this.#bar.hidden = !show;
  }

  #loadRemote(): void {
    const docId = this.#shown?.docId;
    const request = this.#requestRemote;
    if (docId === undefined || request === undefined || this.#requesting) return;
    this.#requesting = true;
    this.#barButton.disabled = true;
    const done = (): void => {
      this.#requesting = false;
      this.#barButton.disabled = false;
    };
    request(docId).then(
      (allowed) => {
        done();
        if (!allowed) this.#barText.textContent = 'Remote content stays blocked for this document.';
      },
      (e: unknown) => {
        done();
        this.#barText.textContent = `Remote content could not be loaded: ${e instanceof Error ? e.message : String(e)}`;
      },
    );
  }

  /** `kept`: the notice is about content that stays below it. */
  #setNotice(message: string | undefined, kept = false): void {
    this.#notice.toggleAttribute('data-folio-kept', kept);
    // The same text again would be read out again (it is a status).
    if (this.#notice.textContent !== (message ?? '')) this.#notice.textContent = message ?? '';
    this.#notice.hidden = message === undefined;
    if (message === undefined) delete this.#root.dataset['folioPreviewNotice'];
    else this.#root.dataset['folioPreviewNotice'] = '';
  }

  /**
   * Draws `#marks` on what the DOM shows (ADR 0355, 0370, 0834). Marks are a function of the runs and the shown render: the
   * elements that should carry one get it, the ones that no longer should lose it, so a patch that kept or moved a block or
   * a table that reuses its rows never leaves a mark behind. Waits (draws nothing new) while the DOM shows an older
   * version of the text than the runs describe. `scrolling`: a log's rows came into view, which is no reason to play the fade again.
   */
  #syncMarks(scrolling = false): void {
    const state = this.#marks;
    const doc = this.#doc;
    const target = new Map<Element, string>();
    let slotsBefore: Element[] = [];
    if (state.runs.length > 0) {
      const current = doc !== undefined && this.#renderedVersion === doc.version && this.#mountedDocId === doc.docId;
      if (!current) return;
      if (this.#kind === 'table') {
        const view = this.#table;
        if (view !== undefined) {
          const fresh = new Set<Element>(view.rowsChangedBy(state.fresh));
          for (const row of view.rowsChangedBy(state.runs)) target.set(row, markLook(state, fresh.has(row)));
        }
      } else if (this.#kind === 'log') {
        const fresh = new Set<Element>(this.#log.rowsChangedBy(state.fresh));
        for (const row of this.#log.rowsChangedBy(state.runs)) {
          const look = this.#marked.get(row);
          if (!scrolling) target.set(row, markLook(state, fresh.has(row)));
          else if (look !== undefined) target.set(row, look);
          else if (state.mode !== 'fade') target.set(row, 'steady');
        }
      } else if (this.#kind === 'markdown') {
        const blocks: BlockLines[] = [];
        const elements: Element[] = [];
        for (const block of this.#mounted) {
          const el = block.node;
          if (!(el instanceof Element)) continue;
          const start = Number(el.getAttribute('data-source-start') ?? block.line ?? Number.NaN);
          if (!Number.isFinite(start)) continue;
          const rawEnd = Number(el.getAttribute('data-source-end') ?? start);
          const end = Number.isFinite(rawEnd) ? rawEnd : start;
          blocks.push({ start, end });
          elements.push(el);
          if (intersectsLines(state.runs, start, end)) target.set(el, markLook(state, intersectsLines(state.fresh, start, end)));
        }

        slotsBefore = separatorSlots(state.runs, blocks)
          .map((i) => elements[i])
          .filter((el): el is Element => el !== undefined);
      }
    }

    for (const [el, look] of [...this.#marked]) {
      if (target.get(el) === look) continue;
      this.#unmark(el);
      this.#marked.delete(el);
    }

    for (const [el, look] of target) {
      if (this.#marked.get(el) === look) continue;
      this.#mark(el, look);
      this.#marked.set(el, look);
    }

    this.#placeSeparators(slotsBefore);
    if (this.#navCurrent !== undefined && !this.#navCurrent.isConnected) this.#navCurrent = undefined;
  }

  #mark(el: Element, look: string): void {
    el.classList.toggle('folio-changed-steady', look !== 'fade');
    el.classList.toggle('folio-changed-new', look === 'new');
    el.classList.add('folio-changed');
    el.setAttribute('data-folio-changed', 'true');
    if (!el.hasAttribute('aria-describedby')) {
      el.setAttribute('aria-describedby', this.#description().id);
      el.setAttribute('data-folio-described', 'true');
    }
  }

  #unmark(el: Element): void {
    el.classList.remove('folio-changed', 'folio-changed-steady', 'folio-changed-new');
    el.removeAttribute('data-folio-changed');
    if (el.hasAttribute('data-folio-described')) {
      el.removeAttribute('aria-describedby');
      el.removeAttribute('data-folio-described');
    }

    if (el.hasAttribute('data-folio-nav-tabindex')) {
      el.removeAttribute('tabindex');
      el.removeAttribute('data-folio-nav-tabindex');
    }
  }

  /** Draws `#comments` when the DOM shows the text they belong to; an older render keeps the marks it has. */
  #syncComments(): void {
    const doc = this.#doc;
    if (this.#comments.length === 0 || this.#kind === 'table' || this.#kind === 'log' || this.#kind === 'image') {
      this.#commentLayer.clear();
    } else if (doc !== undefined && this.#kind === 'markdown' && this.#renderedVersion === doc.version && this.#mountedDocId === doc.docId) {
      this.#commentLayer.show(this.#comments);
    }
  }

  /** The hidden text "Changed outside Folio" the marked elements are described by. */
  #description(): HTMLElement {
    let el = this.#markDescription;
    if (el === undefined) {
      el = this.#root.ownerDocument.createElement('span');
      el.id = 'folio-changed-description';
      el.hidden = true;
      el.textContent = CHANGED_LABEL;
      this.#root.append(el);
      this.#markDescription = el;
    }

    return el;
  }

  /** Puts a separator in front of each of `before`, unless exactly those are in place already. */
  #placeSeparators(before: readonly Element[]): void {
    const same = before.length === this.#separators.length && before.every((el, i) => this.#separators[i]?.nextElementSibling === el);
    if (same) return;
    this.#removeSeparators();
    for (const el of before) {
      const sep = el.ownerDocument.createElement('div');
      sep.className = 'folio-removed-marker';
      sep.setAttribute('role', 'separator');
      sep.setAttribute('aria-label', REMOVED_LABEL);
      sep.setAttribute('data-folio-removed', 'true');
      el.before(sep);
      this.#separators.push(sep);
    }
  }

  #removeSeparators(): void {
    for (const sep of this.#separators) {
      if (this.#navCurrent === sep) this.#navCurrent = undefined;
      sep.remove();
    }

    this.#separators = [];
  }

  #clearContent(): void {
    this.#cancelApplying();
    for (const el of this.#marked.keys()) this.#unmark(el);
    this.#marked.clear();
    this.#separators = [];
    this.#navCurrent = undefined;
    this.#renderedVersion = undefined;
    this.#settling = undefined;
    this.#asyncBlocks?.reset();
    this.#commentLayer.clear();
    this.#content.replaceChildren();
    this.#content.hidden = false;
    this.#table?.clear();
    this.#log.clear();
    this.#image.clear();
    this.#kind = undefined;
    this.#blockSource = undefined;
    this.#mounted = [];
    this.#mountedId = null;
    this.#mountedDocId = undefined;
    this.#mountedText = undefined;
    this.#map = undefined;
    this.#remoteCharts = 0;
  }

  #updateSyncEnabled(): void {
    if (this.#sync !== undefined) this.#sync.enabled = this.#mode === 'split' && this.#hasContent() && this.#kind !== 'image' && !this.#rowsMoved();
  }

  /** The rows are not the lines of the source one after the other: a sorted table, a filtered log. */
  #rowsMoved(): boolean {
    return this.#kind === 'log' ? this.#log.filtering : this.#table?.sorted === true;
  }

  // ---- Scroll ----------------------------------------------------------------------------------

  /** Scrolls the pane; Split-mode sync does not take it for the reader's own scrolling. */
  #scrollTo(top: number): void {
    if (this.#sync !== undefined) this.#sync.setProgrammatic('preview', top);
    else this.#root.scrollTop = top;
  }

  /** The fractional source line at scroll position `top`. */
  #lineAtTop(top: number): number {
    return this.#kind === 'log' ? this.#log.sourceLineAt(top) : lineForY(this.#scrollMap(), top);
  }

  #topOfLine(line: number): number {
    return this.#kind === 'log' ? this.#log.topForSourceLine(line) : yForLine(this.#scrollMap(), line);
  }

  #scrollMap(): ScrollMap {
    if (this.#map !== undefined) return this.#map;
    const rootBox = this.#root.getBoundingClientRect();
    const base = rootBox.top - this.#root.scrollTop;
    const anchors: Anchor[] = [];
    for (const el of this.#root.querySelectorAll('[data-source-start]')) {
      const start = Number(el.getAttribute('data-source-start'));
      const end = Number(el.getAttribute('data-source-end') ?? start);
      const box = el.getBoundingClientRect();
      anchors.push({ start, end, top: box.top - base, bottom: box.bottom - base });
    }

    this.#map = buildScrollMap(anchors, this.#lineCount, this.#root.scrollHeight);
    return this.#map;
  }

  #captureAnchor(): ScrollAnchor | undefined {
    if (this.#mounted.length === 0) return undefined;
    const top = this.#root.scrollTop;
    if (top <= 0) return { node: undefined, offsetWithin: 0, line: 1, atTop: true };
    const base = this.#root.getBoundingClientRect().top - top;
    for (const block of this.#mounted) {
      if (!(block.node instanceof Element)) continue;
      const box = block.node.getBoundingClientRect();
      if (box.bottom - base > top) {
        const cell = this.#blockSource === 'ipynb' ? captureCellPlace(block.node, this.#root.getBoundingClientRect().top) : undefined;
        return { node: block.node, offsetWithin: top - (box.top - base), line: lineForY(this.#scrollMap(), top), atTop: false, ...(cell === undefined ? {} : { cell }) };
      }
    }

    return { node: undefined, offsetWithin: 0, line: lineForY(this.#scrollMap(), top), atTop: false };
  }

  #restoreScroll(anchor: ScrollAnchor | undefined, docId: string, userScrolled: () => boolean = () => false): void {
    const set = (top: number): void => {
      this.#scrollTo(top);
    };

    if (this.#restoreTop) {
      this.#restoreTop = false;
      if (this.#mode === 'split' && this.#sync !== undefined) {
        this.#sync.enabled = true;
        this.#sync.sync('editor');
        return;
      }

      const line = this.#topLines.get(docId) ?? Number(this.#storage?.getItem(STORAGE_PREFIX + docId) ?? 'NaN');
      if (!Number.isFinite(line) || line <= 1) return; // nothing saved: no layout read at all (folio-3h5)
      if (userScrolled()) return; // scrolled (or an outline pick) while a sliced first render ran: keep that place
      set(this.#topOfLine(line)); // one layout, shared by the check above and the scroll map
      return;
    }

    if (this.#mode === 'split' && this.#sync !== undefined && this.#sync.lastSource === 'editor') {
      this.#sync.enabled = true;
      this.#sync.sync('editor');
      return;
    }

    if (anchor === undefined) return;
    if (anchor.atTop) set(0);
    else if (anchor.node?.isConnected === true && anchor.node instanceof Element) {
      const base = this.#root.getBoundingClientRect().top - this.#root.scrollTop;
      set(anchor.node.getBoundingClientRect().top - base + anchor.offsetWithin);
    } else if (anchor.cell !== undefined) {
      const top = topOfPlace(this.#content, anchor.cell);
      set(top === undefined ? yForLine(this.#scrollMap(), anchor.line) : top - this.#root.getBoundingClientRect().top + this.#root.scrollTop);
    } else set(yForLine(this.#scrollMap(), anchor.line));
  }

  #scheduleSaveTopLine(): void {
    if (this.#saveScheduled) return;
    this.#saveScheduled = true;
    this.#schedule(() => {
      this.#saveScheduled = false;
      const docId = this.#mountedDocId;
      if (docId === undefined || !this.#hasContent() || this.#rowsMoved() || this.#disposed) return;
      const line = Math.round(this.#lineAtTop(this.#root.scrollTop) * 100) / 100;
      this.#topLines.set(docId, line);
      try {
        this.#storage?.setItem(STORAGE_PREFIX + docId, String(line));
      } catch {
        // Storage full or unavailable: the in-memory copy still covers a reopen.
      }
    });
  }

  // ---- Task lists (folio-7aq.12, ADR 0280-0283) -------------------------------------------------

  /**
   * Task checkboxes are clickable only while the pane is shown, the document is writable and a toggle
   * handler exists. Only a checkbox the worker marked (`data-task-marker`) is ever enabled; every other
   * input, whatever the document's HTML says, stays disabled.
   */
  #tasksEnabled(): boolean {
    return this.#toggleTask !== undefined && this.#visible() && this.#doc?.readOnly === false && this.#kind === 'markdown';
  }

  #syncTasks(): void {
    const enabled = this.#tasksEnabled();
    // Boxes without a marker (raw HTML, the cells of a notebook) stay disabled, but need a name all the same.
    for (const box of this.#content.querySelectorAll<HTMLInputElement>('input[type="checkbox"]')) {
      if (box.hasAttribute('data-task-marker')) box.disabled = !enabled;
      if (!box.hasAttribute('aria-label')) {
        const text = (box.parentElement?.textContent ?? '').replace(/\s+/g, ' ').trim().slice(0, 120);
        box.setAttribute('aria-label', text === '' ? 'Task' : text);
      }
    }
  }

  /** The marker of the task checkbox that has focus, so focus survives the re-render a toggle causes. */
  #focusedTaskMarker(): string | undefined {
    const active = this.#root.ownerDocument.activeElement;
    return active instanceof HTMLInputElement && this.#content.contains(active) ? (active.getAttribute('data-task-marker') ?? undefined) : undefined;
  }

  #refocusTask(marker: string | undefined): void {
    if (marker === undefined) return;
    const active = this.#root.ownerDocument.activeElement;
    if (active instanceof HTMLInputElement && active.isConnected && this.#content.contains(active)) return;
    for (const box of this.#content.querySelectorAll<HTMLInputElement>('input[type="checkbox"][data-task-marker]')) {
      if (box.getAttribute('data-task-marker') === marker) {
        box.focus({ preventScroll: true });
        return;
      }
    }
  }

  /**
   * A click (or Space) on a task checkbox. Always cancelled: the box is never flipped locally, the
   * preview shows whatever the source says after the edit. Returns true when the click was on a task
   * checkbox. A stale preview (the source moved on) is refused and re-rendered.
   */
  #onTaskClick(e: MouseEvent): boolean {
    const box = e.target;
    if (!(box instanceof HTMLInputElement) || box.type !== 'checkbox' || !this.#content.contains(box)) return false;
    e.preventDefault();
    const doc = this.#doc;
    const marker = box.getAttribute('data-task-marker');
    if (marker === null) {
      this.#reportTaskClick?.('Checkbox click ignored: not a task checkbox of the document');
      return true;
    }

    if (box.disabled || !this.#tasksEnabled() || doc === undefined || this.#toggleTask === undefined) {
      this.#reportTaskClick?.(`Task checkbox click ignored: task toggling is off (disabled=${String(box.disabled)}, mode=${this.#mode}, readOnly=${String(doc?.readOnly)})`);
      return true;
    }

    // The marker offsets belong to the text the mounted blocks were rendered from: the same document, open
    // and version is enough. A pending re-render for another reason (a new content policy or threshold,
    // async blocks settling) does not move them, so the click is not lost then (folio-7aq.12 merge,
    // folio-6e8). The toggler checks the buffer again.
    const mounted = this.#mountedText;
    if (mounted?.docId !== doc.docId || mounted.seq !== doc.seq || mounted.version !== doc.version || doc.languageId.trim().toLowerCase() !== 'markdown') {
      this.#reportTaskClick?.(
        `Task checkbox click refused: the preview shows ${mounted === undefined ? 'nothing' : `open ${String(mounted.seq)} version ${String(mounted.version)}`}, the document is at open ${String(doc.seq)} version ${String(doc.version)} (${doc.languageId})`,
      );
      this.#refresh(0);
      return true;
    }

    const outcome = this.#toggleTask({ docId: doc.docId, version: doc.version, offset: Number(marker), checked: box.hasAttribute('checked') });
    if (!outcome.toggled) this.#reportTaskClick?.(`Task checkbox click refused by the editor: ${outcome.reason} (version ${String(doc.version)}, offset ${marker})`);
    if (!outcome.toggled && outcome.reason !== 'read-only') {
      // The buffer and the preview disagree: draw the preview again from the buffer.
      this.#renderOptionsChanged();
      this.#dirtySince ??= this.#now();
      this.#refresh(0);
    }

    return true;
  }

  // ---- Links -----------------------------------------------------------------------------------

  #onLinkClick(e: MouseEvent): void {
    const target = e.target;
    if (!(target instanceof Element)) return;
    const link = target.closest('a');
    if (link === null || !this.#content.contains(link)) return;
    // Never navigate the page (ADR 0232): fragments scroll here, everything else goes to the host.
    e.preventDefault();
    const href = link.getAttribute('href');
    if (href === null) return; // no target, or a refused one (data-folio-blocked-href)
    if (!href.startsWith('#')) {
      const docId = this.#shown?.docId;
      if (docId !== undefined && href.trim().length > 0) this.#openLink?.(docId, href);
      return;
    }

    let id: string;
    try {
      id = decodeURIComponent(href.slice(1));
    } catch {
      id = href.slice(1);
    }

    const doc = this.#root.ownerDocument;
    const el = doc.getElementById(id.startsWith(this.#idPrefix) ? id : this.#idPrefix + id) ?? doc.getElementById(id) ?? doc.getElementById(this.#idPrefix + id.toLowerCase()); // Jupyter's own links keep the capitals of a heading
    if (el !== null && this.#content.contains(el)) {
      const base = this.#root.getBoundingClientRect().top - this.#root.scrollTop;
      this.#root.scrollTop = el.getBoundingClientRect().top - base;
    }
  }
}
