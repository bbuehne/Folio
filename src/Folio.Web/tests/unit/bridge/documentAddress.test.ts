import { describe, expect, it } from 'vitest';
import { toBridgeAddress, toPageAddress } from '../../../src/bridge/documentAddress';
import type { ContentPolicy } from '../../../src/bridge/protocol';
import { WEBKIT, WEBVIEW2 } from '../../../src/bridge/webHost';
import { allowedUri } from '../../../src/render/purify';
import { decideImage, isLoadableImageSrc, resourceBaseOf } from '../../../src/render/urlPolicy';

const BRIDGE = 'https://doc-0123456789abcdef.folio.invalid/';
const PAGE = 'folio-doc://doc-0123456789abcdef.folio.invalid/';
const policy: ContentPolicy = { remoteAllowed: false, resourceBase: BRIDGE };

describe('the address of a file in the document folder', () => {
  it('is the same on both sides in WebView2', () => {
    expect(toPageAddress(`${BRIDGE}a.png`, WEBVIEW2)).toBe(`${BRIDGE}a.png`);
    expect(toBridgeAddress(`${BRIDGE}a.png`, WEBVIEW2)).toBe(`${BRIDGE}a.png`);
  });

  it('has a scheme of its own in WebKit, and comes back unchanged', () => {
    expect(toPageAddress(`${BRIDGE}a%20b.png?v=1`, WEBKIT)).toBe(`${PAGE}a%20b.png?v=1`);
    expect(toBridgeAddress(`${PAGE}a%20b.png?v=1`, WEBKIT)).toBe(`${BRIDGE}a%20b.png?v=1`);
  });

  it.each(['https://example.com/a.png', 'https://doc-0123456789abcdef.folio.invalid.example.com/a.png', 'https://app.folio.invalid/a.png', 'data:image/png;base64,AA=='])(
    'leaves %s alone in WebKit',
    (url) => {
      expect(toPageAddress(url, WEBKIT)).toBe(url);
      expect(toBridgeAddress(url, WEBKIT)).toBe(url);
    },
  );
});

describe('the image rules in WebKit', () => {
  it('load a relative image under the page scheme', () => {
    expect(resourceBaseOf(policy, WEBKIT)).toBe(PAGE);
    expect(decideImage('img/a.png', policy, WEBKIT)).toEqual({ kind: 'load', src: `${PAGE}img/a.png`, remote: false });
    expect(isLoadableImageSrc(`${PAGE}img/a.png`, policy, WEBKIT)).toBe(true);
  });

  it('still refuse what leaves the folder', () => {
    expect(decideImage('../a.png', policy, WEBKIT)).toEqual({ kind: 'blocked', reason: 'outside' });
    expect(decideImage('..%2fa.png', policy, WEBKIT)).toEqual({ kind: 'blocked', reason: 'outside' });
  });

  it('refuse the page scheme written in a document, another folder and a host with credentials', () => {
    expect(decideImage(`${PAGE}a.png`, policy, WEBKIT)).toEqual({ kind: 'blocked', reason: 'scheme' });
    for (const src of [`${PAGE.replace('0123', 'ffff')}a.png`, `${PAGE.replace('//', '//user@')}a.png`, `${BRIDGE}a.png`]) {
      expect(isLoadableImageSrc(src, policy, WEBKIT)).toBe(false);
      expect(isLoadableImageSrc(src, { ...policy, remoteAllowed: true }, WEBKIT)).toBe(false);
    }
  });

  it('do not know the page scheme in WebView2', () => {
    expect(isLoadableImageSrc(`${PAGE}a.png`, { ...policy, remoteAllowed: true }, WEBVIEW2)).toBe(false);
  });
});

describe('the address pattern of the HTML cleaner', () => {
  it('knows the page scheme only in WebKit', () => {
    expect(allowedUri(WEBKIT).test(`${PAGE}a.png`)).toBe(true);
    expect(allowedUri(WEBVIEW2).test(`${PAGE}a.png`)).toBe(false);
  });

  it.each([WEBKIT, WEBVIEW2])('keeps web, mail and relative addresses and refuses the rest ($documentScheme)', (host) => {
    for (const good of ['https://example.com/', 'http://example.com/', 'mailto:a@example.com', 'a/b.png', '#part', '/x']) expect(allowedUri(host).test(good)).toBe(true);
    for (const bad of ['javascript:alert(1)', 'vbscript:x', 'file:///etc/hosts', 'folio-app://app/editor.html', 'folio-docs://x/']) expect(allowedUri(host).test(bad)).toBe(false);
  });
});
