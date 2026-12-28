import { describe, expect, it, vi } from 'vitest';
import { hostChannel, needsOwnWorker, WEBKIT_HANDLER, WEBKIT_RECEIVE } from '../../../src/pdfview/host';

describe('the PDF view channel to the host (ADR 0203, 0894)', () => {
  it('is null where no Folio shows the page', () => {
    expect(hostChannel({})).toBeNull();
    expect(hostChannel({ webkit: { messageHandlers: {} } })).toBeNull();
  });

  it('uses the web messages of WebView2', () => {
    const postMessage = vi.fn();
    let listener: ((e: { data: unknown }) => void) | undefined;
    const channel = hostChannel({ chrome: { webview: { postMessage, addEventListener: (_: string, l: typeof listener) => (listener = l) } } });
    const heard = vi.fn();
    channel?.listen(heard);
    channel?.post({ v: 1, type: 'ready' });
    listener?.({ data: { v: 1 } });
    expect(postMessage).toHaveBeenCalledWith({ v: 1, type: 'ready' });
    expect(heard).toHaveBeenCalledWith({ v: 1 });
  });

  it('speaks JSON text with WebKit, both ways', () => {
    const postMessage = vi.fn();
    const win: Record<string, unknown> = { webkit: { messageHandlers: { [WEBKIT_HANDLER]: { postMessage } } } };
    const channel = hostChannel(win);
    const heard = vi.fn();
    channel?.listen(heard);
    channel?.post({ v: 1, type: 'ready' });
    (win[WEBKIT_RECEIVE] as (json: string) => void)('{"v":1,"type":"zoom","zoom":2}');
    expect(postMessage).toHaveBeenCalledWith('{"v":1,"type":"ready"}');
    expect(heard).toHaveBeenCalledWith({ v: 1, type: 'zoom', zoom: 2 });
  });

  it('makes its own worker only where the address has a scheme of Folio', () => {
    expect(needsOwnWorker('https://pdf.folio.invalid/pdf-viewer.html')).toBe(false);
    expect(needsOwnWorker('folio-pdf://pdf.folio.invalid/pdf-viewer.html')).toBe(true);
  });
});
