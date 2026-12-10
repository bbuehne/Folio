/**
 * The built-in stylesheets of an exported file, as text (folio-u6y.2, ADR 0602). Vite's `?inline` returns each processed
 * stylesheet as a string without applying it to the page. This module is only reached through the dynamic import in
 * `exporter.ts`, so the strings are a chunk of their own, loaded on the first export.
 *
 * The list must name every stylesheet the rendered Markdown uses; `tests/unit/export/css.test.ts` fails when a render
 * module imports a stylesheet that is missing here. The exported file's look is not compared pixel by pixel with the
 * preview (checked by eye; `tests/e2e/export.spec.ts` checks fonts, highlighting colours and drawn sizes).
 */
import katex from 'katex/dist/katex.min.css?inline';
import code from '../render/code.css?inline';
import map from '../render/map.css?inline';
import math from '../render/math.css?inline';
import mermaid from '../render/mermaid.css?inline';
import preview from '../render/preview.css?inline';
import vega from '../render/vega.css?inline';
import exportPage from './export.css?inline';
import type { ExportStyles } from './css';

export const EXPORT_STYLES: ExportStyles = {
  base: [preview, code, math, mermaid, vega, map, exportPage],
  katex,
};
