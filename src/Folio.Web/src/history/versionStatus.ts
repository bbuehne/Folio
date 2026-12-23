/**
 * The pure parts of the read-only version views (folio-d64.1.3, ADR 0833): the polite status text and the choice between a
 * rendered view and plain text. No Monaco, no DOM, so Vitest covers them without a browser.
 */
import { hunkCaption } from '../editor/diffHunks';
import { logKindOf } from '../log/logIndex';

/**
 * The largest version (UTF-8 bytes) compared. Monaco's diff editor stops at 50 MB per side (`maxFileSize`, the same default the
 * existing diff view runs under, ADR 0351); above it the versions are shown without marking changes and the status says so.
 */
export const MAX_COMPARE_MEGABYTES = 50;
export const MAX_COMPARE_BYTES = MAX_COMPARE_MEGABYTES * 1024 * 1024;

/** Which version(s) are over the compare limit. */
export type TooLarge = 'left' | 'right' | 'both' | undefined;

export function tooLargeSide(leftTooLarge: boolean, rightTooLarge: boolean): TooLarge {
  if (leftTooLarge && rightTooLarge) return 'both';
  if (leftTooLarge) return 'left';
  if (rightTooLarge) return 'right';
  return undefined;
}

export interface DiffStatusInput {
  /** The diff editor has not answered for these two versions yet. */
  readonly computing: boolean;
  /** Number of changes, 0 when none. */
  readonly count: number;
  /** 0-based index of the current change, -1 when none is current. */
  readonly current: number;
  /** The host found the versions equal as text but different as bytes (line endings, BOM, encoding). */
  readonly differsOnlyInEncoding: boolean;
  readonly tooLarge: TooLarge;
}

/** The status line of a version diff: `Change 2 of 5`, `No differences`, `Differs only in line endings or encoding`, ... */
export function diffStatus(input: DiffStatusInput): string {
  if (input.tooLarge !== undefined) {
    const which = input.tooLarge === 'both' ? 'Both versions are' : `The ${input.tooLarge === 'left' ? 'left' : 'right'} version is`;
    return `${which} over ${String(MAX_COMPARE_MEGABYTES)} MB: shown without comparing`;
  }

  if (input.computing && input.count === 0) return 'Comparing...';
  if (input.count === 0 && input.differsOnlyInEncoding) return 'Differs only in line endings or encoding';
  return hunkCaption(input.current, input.count);
}

/** The status of a single version: `Read-only version`, or why it is shown as text and not rendered. */
export function singleStatus(kind: 'rendered' | 'text', languageId: string): string {
  if (kind === 'rendered') return 'Read-only rendered version';
  const language = languageId.trim().toLowerCase();
  if (language === 'html') return 'Read-only text (an HTML version is shown as source)';
  return 'Read-only text';
}

/** Formats that have a rendered view in the page (the preview's own: Markdown, notebooks, the CSV/TSV table and the log view). */
export function hasPageRenderedView(languageId: string): boolean {
  const language = languageId.trim().toLowerCase();
  return language === 'markdown' || language === 'csv' || language === 'tsv' || language === 'ipynb' || logKindOf(language) !== undefined;
}
