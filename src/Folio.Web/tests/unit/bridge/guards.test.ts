import { describe, expect, it, vi } from 'vitest';
import { APP_ORIGIN, createBridgeTransport, isAppTopWindow } from '../../../src/bridge/guards';
import { findWebView, WebView2Transport, type WebViewObject } from '../../../src/bridge/transport';

function fakeWindow(origin: string, options: { framed?: boolean; webview?: unknown; topThrows?: boolean } = {}): {
  location: { origin: string };
  top: unknown;
  chrome?: unknown;
} {
  const win: { location: { origin: string }; top: unknown; chrome?: unknown } = { location: { origin }, top: null };
  if (options.topThrows === true) {
    Object.defineProperty(win, 'top', {
      get() {
        throw new DOMException('Blocked a frame', 'SecurityError');
      },
    });
  } else {
    win.top = options.framed === true ? {} : win;
  }

  if (options.webview !== undefined) win.chrome = { webview: options.webview };
  return win;
}

function fakeWebView(): WebViewObject & { listeners: Set<(e: { data: unknown }) => void>; posted: unknown[] } {
  const listeners = new Set<(e: { data: unknown }) => void>();
  const posted: unknown[] = [];
  return {
    listeners,
    posted,
    postMessage: (m) => posted.push(m),
    addEventListener: (_t, l) => listeners.add(l),
    removeEventListener: (_t, l) => listeners.delete(l),
  };
}

describe('isAppTopWindow', () => {
  it('accepts the top window of the app origin', () => {
    expect(isAppTopWindow(fakeWindow(APP_ORIGIN))).toBe(true);
  });

  it.each([
    'https://app.folio.invalid.',
    'https://app.folio.invalid:8443',
    'http://app.folio.invalid',
    'https://doc-0123456789abcdef.folio.invalid',
    'https://0123456789abcdef.folio-user.invalid',
    'https://evil.example',
    'null',
    'file://',
  ])('rejects origin %s', (origin) => {
    expect(isAppTopWindow(fakeWindow(origin))).toBe(false);
  });

  it('rejects a frame, even of the app origin', () => {
    expect(isAppTopWindow(fakeWindow(APP_ORIGIN, { framed: true }))).toBe(false);
    expect(isAppTopWindow(fakeWindow(APP_ORIGIN, { topThrows: true }))).toBe(false);
  });

  it('rejects the Vitest DOM window, which is not the app origin', () => {
    expect(isAppTopWindow(window)).toBe(false);
    expect(createBridgeTransport(window)).toBeUndefined();
  });
});

describe('createBridgeTransport', () => {
  it('needs chrome.webview in the app top window', () => {
    expect(createBridgeTransport(fakeWindow(APP_ORIGIN))).toBeUndefined();
    expect(createBridgeTransport(fakeWindow(APP_ORIGIN, { webview: { postMessage: 1 } }))).toBeUndefined();
    expect(createBridgeTransport(fakeWindow(APP_ORIGIN, { webview: fakeWebView(), framed: true }))).toBeUndefined();
    expect(createBridgeTransport(fakeWindow('https://evil.example', { webview: fakeWebView() }))).toBeUndefined();
    expect(createBridgeTransport(fakeWindow(APP_ORIGIN, { webview: fakeWebView() }))).toBeInstanceOf(WebView2Transport);
  });
});

describe('WebView2Transport', () => {
  it('posts objects and relays message event data until unsubscribed', () => {
    const webview = fakeWebView();
    expect(findWebView({ chrome: { webview } })).toBe(webview);
    const transport = new WebView2Transport(webview);
    transport.send({ v: 1 });
    expect(webview.posted).toEqual([{ v: 1 }]);

    const listener = vi.fn();
    const unsubscribe = transport.subscribe(listener);
    for (const l of webview.listeners) l({ data: { hello: 'page' } });
    expect(listener).toHaveBeenCalledWith({ hello: 'page' });
    unsubscribe();
    expect(webview.listeners.size).toBe(0);
  });
});
