import { describe, expect, it, vi } from 'vitest';
import { APP_ORIGIN, createBridgeTransport, isAppTopWindow } from '../../../src/bridge/guards';
import { findWebKitHandler, findWebView, WEBKIT_RECEIVE, WebKitTransport, WebView2Transport, type WebViewObject } from '../../../src/bridge/transport';
import { WEB_HOST, WEBKIT, WEBVIEW2 } from '../../../src/bridge/webHost';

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

/** A window as WKWebView shows it to the page, on the WebKit origin unless told otherwise. */
function webKitWindow(postMessage: unknown, origin: string = WEBKIT.appOrigin): ReturnType<typeof fakeWindow> & { webkit: unknown } {
  const win = fakeWindow(origin);
  return Object.assign(win, { webkit: { messageHandlers: { folio: { postMessage } } } });
}

describe('the WebKit bundle', () => {
  it('is not what a build without FOLIO_WEB_HOST makes', () => {
    expect(WEB_HOST).toBe(WEBVIEW2);
    expect(APP_ORIGIN).toBe('https://app.folio.invalid');
  });

  it('gets its transport only in the top window of its own origin', () => {
    const post = vi.fn();
    expect(createBridgeTransport(webKitWindow(post), WEBKIT)).toBeInstanceOf(WebKitTransport);
    expect(createBridgeTransport(fakeWindow(WEBKIT.appOrigin), WEBKIT)).toBeUndefined();
    expect(createBridgeTransport(webKitWindow('no function'), WEBKIT)).toBeUndefined();
    for (const origin of ['folio-user://doc', 'folio-app://app.', 'folio-app://app:80', 'folio-app://other', 'https://app.folio.invalid', 'null']) {
      expect(createBridgeTransport(webKitWindow(post, origin), WEBKIT), origin).toBeUndefined();
    }

    expect(createBridgeTransport(Object.assign(webKitWindow(post), { top: {} }), WEBKIT)).toBeUndefined();
  });

  it('never uses the other web view\'s channel or origin', () => {
    const post = vi.fn();
    // A Windows bundle with a WebKit channel, a WebKit bundle with a WebView2 channel.
    expect(createBridgeTransport(webKitWindow(post, WEBVIEW2.appOrigin), WEBVIEW2)).toBeUndefined();
    expect(createBridgeTransport(webKitWindow(post), WEBVIEW2)).toBeUndefined();
    expect(createBridgeTransport(fakeWindow(WEBKIT.appOrigin, { webview: fakeWebView() }), WEBKIT)).toBeUndefined();
  });

  it('finds only a handler named folio', () => {
    const folio = { postMessage: vi.fn() };
    expect(findWebKitHandler({ webkit: { messageHandlers: { folio } } })).toBe(folio);
    expect(findWebKitHandler({ webkit: { messageHandlers: { other: folio } } })).toBeUndefined();
    expect(findWebKitHandler({ webkit: {} })).toBeUndefined();
    expect(findWebKitHandler({})).toBeUndefined();
  });
});

describe('WebKitTransport', () => {
  it('posts JSON text, so numbers and booleans stay what they are', () => {
    const post = vi.fn();
    new WebKitTransport({ postMessage: post }, {}).send({ v: 1, payload: { on: true, count: 1, none: null, text: 'a\u2028"b' } });
    expect(post).toHaveBeenCalledTimes(1);
    const text: unknown = post.mock.calls[0]?.[0];
    expect(typeof text).toBe('string');
    expect(JSON.parse(text as string)).toEqual({ v: 1, payload: { on: true, count: 1, none: null, text: 'a\u2028"b' } });
  });

  it('gives the shell a function to call while someone listens, and no longer', () => {
    const win: Record<string, unknown> = {};
    const receive = (json: string): void => { (win[WEBKIT_RECEIVE] as (text: string) => void)(json); };
    const transport = new WebKitTransport({ postMessage: vi.fn() }, win);
    expect(win).not.toHaveProperty(WEBKIT_RECEIVE);

    const first = vi.fn();
    const second = vi.fn();
    const stopFirst = transport.subscribe(first);
    const stopSecond = transport.subscribe(second);
    receive('{"v":1,"on":true}');
    expect(first).toHaveBeenCalledWith({ v: 1, on: true });
    expect(second).toHaveBeenCalledWith({ v: 1, on: true });

    stopFirst();
    stopFirst();
    receive('{"v":2}');
    expect(first).toHaveBeenCalledTimes(1);
    expect(second).toHaveBeenCalledTimes(2);
    stopSecond();
    expect(win).not.toHaveProperty(WEBKIT_RECEIVE);
    transport.subscribe(first)();
    expect(win).not.toHaveProperty(WEBKIT_RECEIVE);
  });

  it('throws on text that is not JSON, so the shell notices', () => {
    const win: Record<string, unknown> = {};
    const listener = vi.fn();
    new WebKitTransport({ postMessage: vi.fn() }, win).subscribe(listener);
    expect(() => { (win[WEBKIT_RECEIVE] as (text: string) => void)('{'); }).toThrow(SyntaxError);
    expect(listener).not.toHaveBeenCalled();
  });
});
