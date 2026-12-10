// Task-list markers and their write-back (folio-7aq.12, ADR 0280-0283).
//
// A GFM task item is `- [ ] text` / `* [x] text` / `1. [X] text`, also inside blockquotes and nested
// lists. The renderer carries the UTF-16 offset of the marker's `[` on each task checkbox
// (`data-task-marker`), and a click turns it into a one-character edit of the source: the space or
// `x`/`X` between the brackets. Everything here is pure string work (no DOM, no Monaco), so the same
// code serves the worker (finding markers), the page (verifying them against the live buffer) and the
// tests.

import type { Element, ElementContent, Root as HastRoot } from 'hast';
import { visit } from 'unist-util-visit';

/**
 * The text between a line start and a marker's `[`: one or more of (blockquote `>` | bullet | ordered
 * number), each after optional blanks, then at least one blank. Allows `- [ ]`, `> - [ ]`, `  1. [ ]`
 * and `- - [ ]` (a list that starts inside a list item).
 */
const LINE_PREFIX = /^(?:[ \t]*(?:>|[-+*]|\d{1,9}[.)]))+[ \t]+$/;

/** A list item's own start: its bullet or number, blanks, then the marker. Captures the blanks' end. */
const ITEM_START = /^(?:[-+*]|\d{1,9}[.)])[ \t]+\[([ xX])\](?=[ \t\r\n]|$)/;

export type TaskRefusal =
  /** The offset is outside the text. */
  | 'out-of-range'
  /** The three characters at the offset are not `[ ]`, `[x]` or `[X]` followed by a blank or the end. */
  | 'no-marker'
  /** The marker is not at the start of a list item (the line before it is not a list prefix). */
  | 'not-a-list-item'
  /** The marker's state differs from the state the preview showed (the buffer changed under it). */
  | 'state-mismatch';

/** One character replaced: `text.slice(offset, offset + 1)` becomes `insert`. */
export interface TaskToggleEdit {
  /** Offset of the character between the brackets. */
  readonly offset: number;
  /** The character to write: `x` when the item becomes checked, a space when it becomes unchecked. */
  readonly insert: 'x' | ' ';
  /** True when the item is checked after the edit. */
  readonly checked: boolean;
}

export type TaskTogglePlan = { readonly ok: true; readonly edit: TaskToggleEdit } | { readonly ok: false; readonly reason: TaskRefusal };

/**
 * The offset of the `[` of the task marker of the list item that starts at `itemStart` (its bullet or
 * number), or null when the item's start is not a task marker or its state is not `checked`.
 */
export function taskMarkerOffset(source: string, itemStart: number, checked: boolean): number | null {
  if (!Number.isInteger(itemStart) || itemStart < 0 || itemStart >= source.length) return null;
  const head = source.slice(itemStart, itemStart + 64);
  const match = ITEM_START.exec(head);
  const mark = match?.[1];
  if (match === null || mark === undefined) return null;
  if ((mark !== ' ') !== checked) return null;
  return itemStart + match[0].indexOf('[');
}

/**
 * Plans the toggle of the task marker whose `[` is at `markerOffset` in `text` (the text exactly as the
 * editor holds it now). `shownChecked` is the state the preview showed; when it differs from the buffer
 * the plan is refused, so a stale preview never flips the wrong way. Never edits anything but the one
 * character between the brackets.
 */
export function planTaskToggle(text: string, markerOffset: number, shownChecked?: boolean): TaskTogglePlan {
  if (!Number.isInteger(markerOffset) || markerOffset < 0 || markerOffset + 3 > text.length) return { ok: false, reason: 'out-of-range' };
  if (text.charCodeAt(markerOffset) !== 0x5b /* [ */ || text.charCodeAt(markerOffset + 2) !== 0x5d /* ] */) return { ok: false, reason: 'no-marker' };
  const mark = text.charAt(markerOffset + 1);
  if (mark !== ' ' && mark !== 'x' && mark !== 'X') return { ok: false, reason: 'no-marker' };
  const after = text.charAt(markerOffset + 3);
  if (after !== '' && after !== ' ' && after !== '\t' && after !== '\n' && after !== '\r') return { ok: false, reason: 'no-marker' };

  let lineStart = markerOffset;
  while (lineStart > 0) {
    const c = text.charCodeAt(lineStart - 1);
    if (c === 10 || c === 13) break;
    lineStart--;
  }

  if (!LINE_PREFIX.test(text.slice(lineStart, markerOffset))) return { ok: false, reason: 'not-a-list-item' };
  const checked = mark !== ' ';
  if (shownChecked !== undefined && shownChecked !== checked) return { ok: false, reason: 'state-mismatch' };
  return { ok: true, edit: { offset: markerOffset + 1, insert: checked ? ' ' : 'x', checked: !checked } };
}

function checkboxOf(node: ElementContent | undefined): Element | undefined {
  return node?.type === 'element' && node.tagName === 'input' && node.properties['type'] === 'checkbox' ? node : undefined;
}

/** The checkbox a task item starts with: its first child, or the first child of its first paragraph. */
function taskCheckbox(item: Element): Element | undefined {
  const first = item.children.find((c) => c.type !== 'text' || c.value.trim() !== '');
  if (first === undefined) return undefined;
  const direct = checkboxOf(first);
  if (direct !== undefined) return direct;
  return first.type === 'element' && first.tagName === 'p' ? checkboxOf(first.children[0]) : undefined;
}

/**
 * Writes `data-task-marker` (the marker's offset in `source`) on the checkbox of every task item whose
 * source really starts with a task marker. Run after the sanitizer, like the `data-source-*` stage,
 * so a document's own HTML can never carry the attribute. A checkbox without it stays a plain,
 * permanently disabled box.
 */
export function addTaskMarkers(tree: HastRoot, source: string): void {
  visit(tree, 'element', (node: Element) => {
    if (node.tagName !== 'li') return;
    const start = node.position?.start.offset;
    if (start === undefined) return;
    const box = taskCheckbox(node);
    if (box === undefined) return;
    const marker = taskMarkerOffset(source, start, box.properties['checked'] === true);
    if (marker !== null) box.properties['dataTaskMarker'] = marker;
  });
}
