/**
 * Dedicated Web Worker of the CSV/TSV table view (folio-7aq.17, ADR 0252): parse, sort and cap off the page's
 * main thread, like the Markdown render worker (ADR 0213). No DOM, no Monaco.
 */
import { emptyResponse, TableBuilder, type TableRequest } from './table';

const builder = new TableBuilder();

self.addEventListener('message', (e: MessageEvent<TableRequest>) => {
  try {
    self.postMessage(builder.build(e.data));
  } catch (error) {
    self.postMessage(emptyResponse(e.data.id, error instanceof Error ? error.message : String(error)));
  }
});
