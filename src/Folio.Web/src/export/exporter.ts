/**
 * `export.html` on the page (folio-u6y.2, ADR 0600 to 0602): renders the open Markdown document again, off screen, and
 * returns one self-contained HTML file.
 *
 * Why a separate render and not a copy of the live preview: the preview only renders while it is shown (Raw mode has
 * nothing to copy), it may lag the text by one render, and its DOM carries scroll and highlight state. The export uses
 * the same pipeline with its own instances: a fresh render worker (the Markdown worker's sanitizer, ADR 0230), `patchBlocks`
 * (DOM built with `createElement` and DOMPurify, ADR 0230), and an `AsyncBlockHost` over the page's own Mermaid, Vega,
 * map and math renderers (their scoped sanitizers, ADR 0290, 0300, 0330), on a hidden stage with the preview's classes,
 * so diagrams lay out and take the theme's colours exactly as in the preview. The stage is removed afterwards and the
 * live preview is never touched.
 *
 * The result is the file text plus the images whose bytes the host embeds (ADR 0601).
 */
import { BridgeRequestError } from '../bridge/client';
import type { ContentPolicy, ExportHtmlResult } from '../bridge/protocol';
import { AsyncBlockHost, type PageBlockRenderer } from '../render/asyncBlockHost';
import { patchBlocks } from '../render/patch';
import { exceedsUtf8Bytes, type RenderBackend } from '../render/preview';
import { RenderTimeoutError } from '../render/renderLimit';
import { prepareContent, newNonce } from './assemble';
import { buildStylesheet, type ExportStyles } from './css';
import { buildExportDocument, type ExportTheme } from './document';

/**
 * The longest the render of an export may take, whatever the document's size (ADR 0862). The host waits 120 s for
 * `export.html`: the page answers before that, so the reader is told what went wrong.
 */
export const EXPORT_RENDER_LIMIT_MS = 90_000;

/**
 * A diagram or chart whose turn has not come this long after the export was asked for is an error box in the file, so the
 * file still reaches the host in time (ADR 0864). At least {@link EXPORT_MIN_BLOCK_WAIT_MS}.
 */
export const EXPORT_BLOCKS_BY_MS = 100_000;
export const EXPORT_MIN_BLOCK_WAIT_MS = 5_000;

/** What is exported: the open document as the page holds it. */
export interface ExportSource {
  readonly docId: string;
  readonly displayName: string;
  readonly languageId: string;
  readonly version: number;
  readonly text: string;
  /** The policy the preview renders this document with (`doc.open`, `content.policy`). */
  readonly policy: ContentPolicy;
  /**
   * The theme to write the file in (`export.html` `theme`, folio-pq3, ADR 0614); absent: the theme the page shows now. The
   * stage carries it, so diagrams and charts are drawn in it, and the file's root declares it; the live preview is untouched.
   */
  readonly theme?: ExportTheme | undefined;
}

export interface HtmlExporterOptions {
  readonly document: Document;
  /** A render backend for one export (a fresh worker in the page; an in-process renderer in tests). Disposed after use. */
  readonly createBackend: () => RenderBackend;
  /** The page renderers of diagram, chart, map and math blocks (the code toolbar is app UI and is not wanted). */
  readonly renderers: readonly PageBlockRenderer[];
  /** The built-in stylesheets (a lazily loaded chunk in the page). */
  readonly styles: () => Promise<ExportStyles>;
  /** Turns a font URL of KaTeX's stylesheet into a `data:font/woff2;base64,...` URL. */
  readonly loadFont: (url: string) => Promise<string>;
  /** The user's `preview.css` now (empty when none). */
  readonly userCss: () => string;
  /** The preview size threshold now (`largeFile.previewThresholdBytes`). */
  readonly thresholdBytes: () => number;
  /** A block that works longer than this is an error box in the file (default: `AsyncBlockHost`'s 10 s). */
  readonly blockTimeoutMs?: number;
  /** The export's random nonce (tests pass a fixed one). */
  readonly nonce?: () => string;
}

/** The theme the page shows now (`data-folio-theme` on `<html>`). */
export function currentTheme(doc: Document): ExportTheme {
  const value = doc.documentElement.getAttribute('data-folio-theme');
  return value === 'dark' || value === 'highContrast' ? value : 'light';
}

function refuse(code: 'forbidden' | 'internal', message: string): BridgeRequestError {
  return new BridgeRequestError({ code, message });
}

export class HtmlExporter {
  readonly #options: HtmlExporterOptions;
  /** Exports run one at a time (Mermaid's configuration is global; two stages would only compete). */
  #queue: Promise<unknown> = Promise.resolve();

  constructor(options: HtmlExporterOptions) {
    this.#options = options;
  }

  export(source: ExportSource): Promise<ExportHtmlResult> {
    const asked = performance.now();
    const run = this.#queue.then(() => this.#export(source, asked));
    this.#queue = run.catch(() => undefined);
    return run;
  }

  async #export(source: ExportSource, asked: number): Promise<ExportHtmlResult> {
    if (source.languageId.trim().toLowerCase() !== 'markdown') throw refuse('forbidden', 'Only Markdown documents can be exported to HTML.');
    const threshold = this.#options.thresholdBytes();
    if (exceedsUtf8Bytes(source.text, threshold)) {
      throw refuse('forbidden', 'This document is larger than the preview size limit (largeFile.previewThresholdBytes), so it has no rendered view to export.');
    }

    const backend = this.#options.createBackend();
    let response;
    try {
      response = await backend.render({ id: 1, text: source.text, baseId: null, policy: source.policy });
    } catch (e) {
      if (e instanceof RenderTimeoutError) {
        throw refuse('internal', `The document takes too long to render, so it was stopped after ${String(Math.round(e.limitMs / 1000))} s.`);
      }

      throw e;
    } finally {
      backend.dispose();
    }

    if (response.error !== undefined) throw refuse('internal', `The document could not be rendered: ${response.error}`);

    const doc = this.#options.document;
    const theme = source.theme ?? currentTheme(doc);
    // The stage has the preview pane's class (theme variables) and the article its class (layout and block styles). It
    // is laid out (diagrams measure text) but not painted or reachable: hidden, off screen, outside the accessibility tree.
    // It carries the export's theme, so its variables and the diagrams and charts drawn in it are that theme's even when
    // the page shows another (a light print of a dark document, ADR 0614).
    const stage = doc.createElement('div');
    stage.className = 'folio-pane-preview folio-export-stage';
    stage.setAttribute('data-folio-theme', theme);
    stage.setAttribute('aria-hidden', 'true');
    stage.setAttribute('inert', '');
    stage.style.cssText = 'position:fixed;left:-20000px;top:0;width:980px;visibility:hidden;overflow:visible;pointer-events:none;contain:layout style;';
    const article = doc.createElement('article');
    article.className = 'folio-markdown';
    stage.append(article);
    doc.body.append(stage);
    let html: string;
    let images;
    let blockErrors = response.blockErrors ?? 0;
    try {
      patchBlocks(article, [], response.blocks, source.policy);
      const { renderers, blockTimeoutMs } = this.#options;
      const waitMs = Math.max(EXPORT_MIN_BLOCK_WAIT_MS, EXPORT_BLOCKS_BY_MS - (performance.now() - asked));
      const blocks = new AsyncBlockHost(blockTimeoutMs === undefined ? { renderers, waitMs } : { renderers, waitMs, timeoutMs: blockTimeoutMs });
      const result = await blocks.run(article);
      blockErrors += result.errors;
      // The copy lives in an inert document (no browsing context): setting an image's src to its token there fetches
      // nothing, where a copy in the page's own document would request the token as a relative URL.
      const copy = doc.implementation.createHTMLDocument('').importNode(article, true);
      const prepared = prepareContent(copy, source.policy, this.#options.nonce?.() ?? newNonce());
      images = prepared.images;
      const styles = await this.#options.styles();
      const css = await buildStylesheet({ styles, userCss: this.#options.userCss(), includeMath: prepared.hasMath, loadFont: this.#options.loadFont });
      html = buildExportDocument({ title: source.displayName, theme, css, content: copy.outerHTML, embedsKatexFonts: prepared.hasMath });
    } finally {
      stage.remove();
    }

    return { html, images, version: source.version, blockErrors };
  }
}
