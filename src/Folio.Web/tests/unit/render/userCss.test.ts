import { beforeEach, describe, expect, it } from 'vitest';
import { UserCssLayer } from '../../../src/render/userCss';

/** A constructable stylesheet as the engine has it: `replaceSync` keeps the text. */
class FakeSheet {
  public text = '';
  public replaced = 0;
  public replaceSync(css: string): void {
    this.text = css;
    this.replaced += 1;
  }
}

class ThrowingSheet {
  public replaceSync(): void {
    throw new Error('nope');
  }
}

function fakeDocument(sheetCtor: unknown): Document {
  return {
    adoptedStyleSheets: [] as unknown[],
    defaultView: { CSSStyleSheet: sheetCtor },
    head: document.head,
    createElement: (tag: string) => document.createElement(tag),
  } as unknown as Document;
}

const styleElements = (): HTMLStyleElement[] => [...document.head.querySelectorAll<HTMLStyleElement>('style[data-folio-user-css]')];

beforeEach(() => {
  for (const el of styleElements()) el.remove();
});

describe('UserCssLayer with constructable stylesheets', () => {
  it('adopts one sheet after the others and replaces its text in place', () => {
    const doc = fakeDocument(FakeSheet);
    const other = new FakeSheet();
    (doc.adoptedStyleSheets as unknown[]).push(other);
    const layer = new UserCssLayer(doc);

    layer.set('h1 { color: red }');
    const sheets = doc.adoptedStyleSheets as unknown as FakeSheet[];
    expect(sheets).toHaveLength(2);
    expect(sheets[0]).toBe(other);
    expect(sheets[1]?.text).toBe('h1 { color: red }');
    expect(layer.active).toBe(true);
    expect(layer.css).toBe('h1 { color: red }');

    const mine = sheets[1];
    layer.set('h1 { color: blue }');
    expect(doc.adoptedStyleSheets as unknown[]).toHaveLength(2);
    expect((doc.adoptedStyleSheets as unknown[])[1]).toBe(mine);
    expect(mine?.text).toBe('h1 { color: blue }');
  });

  it('removes only its own sheet, and an empty string or undefined removes it', () => {
    const doc = fakeDocument(FakeSheet);
    const other = new FakeSheet();
    (doc.adoptedStyleSheets as unknown[]).push(other);
    const layer = new UserCssLayer(doc);

    layer.set('p { margin: 0 }');
    layer.set('');
    expect(doc.adoptedStyleSheets as unknown[]).toEqual([other]);
    expect(layer.active).toBe(false);

    layer.set('p { margin: 0 }');
    layer.set(undefined);
    expect(doc.adoptedStyleSheets as unknown[]).toEqual([other]);
  });

  it('does nothing for the same text twice', () => {
    const doc = fakeDocument(FakeSheet);
    const layer = new UserCssLayer(doc);
    layer.set('a {}');
    const sheet = (doc.adoptedStyleSheets as unknown as FakeSheet[])[0];
    layer.set('a {}');
    expect(sheet?.replaced).toBe(1);
  });

  it('removing when nothing was applied is a no-op', () => {
    const doc = fakeDocument(FakeSheet);
    const layer = new UserCssLayer(doc);
    layer.set('');
    layer.set(undefined);
    expect(doc.adoptedStyleSheets as unknown[]).toEqual([]);
    expect(styleElements()).toHaveLength(0);
  });

  it('falls back to a style element when the sheet cannot be used, and leaves no sheet behind', () => {
    const doc = fakeDocument(ThrowingSheet);
    const layer = new UserCssLayer(doc);
    layer.set('a { color: red }');
    expect(doc.adoptedStyleSheets as unknown[]).toEqual([]);
    expect(styleElements().map((e) => e.textContent)).toEqual(['a { color: red }']);
    layer.set('');
    expect(styleElements()).toHaveLength(0);
  });
});

describe('UserCssLayer without constructable stylesheets', () => {
  const noSheets = (): Document => ({ adoptedStyleSheets: [], defaultView: {}, head: document.head, createElement: (t: string) => document.createElement(t) }) as unknown as Document;

  it('keeps one style element, last in head, and replaces its text', () => {
    const layer = new UserCssLayer(noSheets());
    layer.set('h1 { color: red }');
    const first = styleElements();
    expect(first).toHaveLength(1);
    expect(document.head.lastElementChild).toBe(first[0]);

    layer.set('h1 { color: blue }');
    const second = styleElements();
    expect(second).toHaveLength(1);
    expect(second[0]).toBe(first[0]);
    expect(second[0]?.textContent).toBe('h1 { color: blue }');
  });

  it('removes the element when set to empty and creates a new one after', () => {
    const layer = new UserCssLayer(noSheets());
    layer.set('a {}');
    layer.set('');
    expect(styleElements()).toHaveLength(0);
    layer.set('b {}');
    expect(styleElements().map((e) => e.textContent)).toEqual(['b {}']);
  });

  it('ignores a non-string', () => {
    const layer = new UserCssLayer(noSheets());
    layer.set(42 as unknown as string);
    expect(layer.active).toBe(false);
    expect(styleElements()).toHaveLength(0);
  });

  it('lands after a stylesheet appended earlier, so equal specificity resolves to the user', () => {
    const builtIn = document.createElement('style');
    builtIn.textContent = 'h1 { color: black }';
    document.head.append(builtIn);
    const layer = new UserCssLayer(noSheets());
    layer.set('h1 { color: red }');
    const order = [...document.head.querySelectorAll('style')];
    expect(order.indexOf(styleElements()[0] as HTMLStyleElement)).toBeGreaterThan(order.indexOf(builtIn));
    builtIn.remove();
  });
});
