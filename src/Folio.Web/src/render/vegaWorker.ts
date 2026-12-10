/**
 * The chart worker (folio-7aq.8; ADR 0300): renders Vega and Vega-Lite specs to SVG strings off the page's
 * main thread. One request at a time; the page terminates the worker when a render exceeds its time budget.
 *
 * A worker has no `document`, so Vega would measure text with a character-count estimate. Vega only needs
 * `document.createElement('canvas')` for text metrics, and workers have `OffscreenCanvas`, so a two-line
 * stand-in gives it the real measurement (labels fit the way they do in a browser). The stand-in is
 * installed on this worker's global only, before the first render; nothing else of a DOM exists, and it
 * cannot reach the page.
 */
import { type ChartRequest, type ChartResponse, renderChartSvg } from './vegaRender';

const scope = globalThis as unknown as {
  document?: unknown;
  OffscreenCanvas?: new (w: number, h: number) => unknown;
  postMessage(message: ChartResponse): void;
  addEventListener(type: 'message', listener: (e: MessageEvent<ChartRequest>) => void): void;
};

if (scope.document === undefined && scope.OffscreenCanvas !== undefined) {
  const Offscreen = scope.OffscreenCanvas;
  scope.document = {
    createElement: (name: string): unknown => {
      if (name !== 'canvas') throw new Error(`The chart worker has no <${name}>.`);
      return new Offscreen(1, 1);
    },
  };
}

scope.addEventListener('message', (e) => {
  const { id, language, source, theme } = e.data;
  const started = performance.now();
  renderChartSvg({ language, source, theme }).then(
    (svg) => {
      scope.postMessage({ id, ok: true, svg, ms: Math.round(performance.now() - started) });
    },
    (error: unknown) => {
      scope.postMessage({ id, ok: false, error: error instanceof Error ? error.message : String(error) });
    },
  );
});
