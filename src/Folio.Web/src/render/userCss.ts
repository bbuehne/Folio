/**
 * The user's preview stylesheet (folio-7aq.11, ADR 0271): one replaceable layer applied after every built-in
 * stylesheet, so a rule of equal specificity in it wins.
 *
 * The CSS arrives from the host over the bridge (`bridge.hello` `customCss`, then `theme.customCss`); the host
 * reads it from `<settings folder>\styles\preview.css` and enforces the size limit. The layer is a constructable
 * stylesheet in `document.adoptedStyleSheets` where the engine has it (WebView2 does): it needs no `<style>`
 * element, and an `@import` in it is ignored instead of fetched. A `<style>` element is the fallback for engines
 * without constructable stylesheets (and for the jsdom unit tests). Either way the page CSP is the boundary
 * (ADR 0272): `@import` and fonts from anywhere but the app, and `http:` images, are refused by the engine; an
 * `https:` `url()` is an image request the host filter refuses unless the document may load remote content.
 */
export class UserCssLayer {
  private readonly doc: Document;
  private sheet: CSSStyleSheet | undefined;
  private element: HTMLStyleElement | undefined;
  private text = '';

  public constructor(doc: Document = document) {
    this.doc = doc;
  }

  /** The CSS in effect; the empty string when there is none. */
  public get css(): string {
    return this.text;
  }

  /** True while a stylesheet is applied. */
  public get active(): boolean {
    return this.text.length > 0;
  }

  /** Replaces the user's stylesheet; an empty or absent `css` removes it. Idempotent. */
  public set(css: string | undefined): void {
    const next = typeof css === 'string' ? css : '';
    if (next === this.text) return;
    this.text = next;
    if (next.length === 0) {
      this.remove();
      return;
    }
    if (this.applyConstructed(next)) return;
    this.applyElement(next);
  }

  private applyConstructed(css: string): boolean {
    const adopted = this.doc.adoptedStyleSheets as CSSStyleSheet[] | undefined;
    const view = this.doc.defaultView;
    if (adopted === undefined || view === null || typeof view.CSSStyleSheet !== 'function') return false;
    try {
      this.sheet ??= new view.CSSStyleSheet();
      this.sheet.replaceSync(css);
    } catch {
      this.sheet = undefined;
      return false;
    }
    if (!adopted.includes(this.sheet)) this.doc.adoptedStyleSheets = [...adopted, this.sheet];
    this.element?.remove();
    this.element = undefined;
    return true;
  }

  private applyElement(css: string): void {
    if (this.element === undefined) {
      const style = this.doc.createElement('style');
      style.setAttribute('data-folio-user-css', '');
      // Last in <head>: the cascade order of equal-specificity rules is document order.
      this.doc.head.append(style);
      this.element = style;
    }
    this.element.textContent = css;
  }

  private remove(): void {
    this.element?.remove();
    this.element = undefined;
    const sheet = this.sheet;
    if (sheet === undefined) return;
    this.sheet = undefined;
    const adopted = this.doc.adoptedStyleSheets as CSSStyleSheet[] | undefined;
    if (adopted !== undefined) this.doc.adoptedStyleSheets = adopted.filter((s) => s !== sheet);
  }
}
