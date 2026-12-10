import { describe, expect, it } from 'vitest';
import { imageMarkdown, isPasteableUrl, planLink, planPasteUrl, planToggleEmphasis } from '../../../src/markdown/editing';
import { run } from './editingHarness';

const bold = (s: string): string | undefined => run(s, (src, sel) => planToggleEmphasis(src, sel, 2));
const italic = (s: string): string | undefined => run(s, (src, sel) => planToggleEmphasis(src, sel, 1));
const link = (s: string): string | undefined => run(s, planLink);
const pasteUrl = (s: string, url: string): string | undefined => run(s, (src, sel) => planPasteUrl(src, sel, url));

describe('bold', () => {
  it('wraps the selection and keeps it selected', () => {
    expect(bold('say ‹hello› there')).toBe('say **‹hello›** there');
  });

  it('wraps the word at the caret and keeps the caret in place', () => {
    expect(bold('say hel¦lo there')).toBe('say **hel¦lo** there');
    expect(bold('say hello¦ there')).toBe('say **hello¦** there');
    expect(bold('say ¦hello there')).toBe('say **¦hello** there');
  });

  it('inserts an empty pair with the caret between when there is no word', () => {
    expect(bold('a ¦ b')).toBe('a **¦** b');
    expect(bold('¦')).toBe('**¦**');
  });

  it('toggles an empty pair off again', () => {
    expect(bold('a **¦** b')).toBe('a ¦ b');
  });

  it('unwraps when the markers are just outside the selection', () => {
    expect(bold('say **‹hello›** there')).toBe('say ‹hello› there');
  });

  it('unwraps when the markers are inside the selection', () => {
    expect(bold('say ‹**hello**› there')).toBe('say ‹hello› there');
  });

  it('unwraps the word at a caret inside bold text', () => {
    expect(bold('say **hel¦lo** there')).toBe('say hel¦lo there');
  });

  it('keeps surrounding whitespace outside the markers', () => {
    expect(bold('a‹ hello ›b')).toBe('a **‹hello›** b');
  });

  it('adds bold inside italic and removes only bold from bold italic', () => {
    expect(bold('*‹hi›*')).toBe('***‹hi›***');
    expect(bold('***‹hi›***')).toBe('*‹hi›*');
  });

  it('treats a whitespace-only selection like a caret', () => {
    expect(bold('a‹ ›b')).toBe('a **¦**b');
  });

  it('declines nothing: every selection yields a plan', () => {
    expect(bold('¦')).toBeDefined();
  });

  it('wraps each non-blank line of a multi-line selection and skips list markers', () => {
    expect(bold('‹- one\n\n- two›')).toBe('- **‹one**\n\n- **two›**');
  });

  it('unwraps a multi-line selection only when every line is wrapped', () => {
    expect(bold('‹**one**\n**two**›')).toBe('‹one\ntwo›');
    expect(bold('‹**one**\ntwo›')).toBe('‹**one**\n**two›**');
  });

  it('works on several cursors at once', () => {
    expect(bold('‹a› and ‹b›')).toBe('**‹a›** and **‹b›**');
    expect(bold('x¦ y¦')).toBe('**x¦** **y¦**');
  });

  it('applies a word under two cursors only once', () => {
    expect(bold('he¦l¦lo')).toBe('**he¦llo**');
  });

  it('shifts later selections on the same line', () => {
    expect(bold('‹ab› ‹cd›')).toBe('**‹ab›** **‹cd›**');
    expect(bold('**‹ab›** ‹cd›')).toBe('‹ab› **‹cd›**');
  });

  it('wraps an accented or CJK word whole', () => {
    expect(bold('naïve ¦café')).toBe('naïve **¦café**');
    expect(bold('日本¦語 です')).toBe('**日本¦語** です');
  });
});

describe('italic', () => {
  it('wraps and unwraps with single asterisks', () => {
    expect(italic('say ‹hello› there')).toBe('say *‹hello›* there');
    expect(italic('say *‹hello›* there')).toBe('say ‹hello› there');
    expect(italic('say *hel¦lo* there')).toBe('say hel¦lo there');
  });

  it('does not mistake bold for italic', () => {
    expect(italic('**‹hi›**')).toBe('***‹hi›***');
    expect(italic('‹**hi**›')).toBe('*‹**hi**›*');
  });

  it('removes only italic from bold italic', () => {
    expect(italic('***‹hi›***')).toBe('**‹hi›**');
  });

  it('inserts and toggles an empty pair', () => {
    expect(italic('a ¦ b')).toBe('a *¦* b');
    expect(italic('a *¦* b')).toBe('a ¦ b');
  });
});

describe('link (Ctrl+K)', () => {
  it('turns the selection into a link with the url placeholder selected', () => {
    expect(link('see ‹the docs› now')).toBe('see [the docs](‹url›) now');
  });

  it('links the word at the caret', () => {
    expect(link('see do¦cs now')).toBe('see [docs](‹url›) now');
  });

  it('inserts an empty link with the caret between the brackets', () => {
    expect(link('see ¦ now')).toBe('see [¦](url) now');
  });

  it('turns a selected URL into the address of a new link', () => {
    expect(link('‹https://example.com/a›')).toBe('[¦](https://example.com/a)');
  });

  it('selects the address of an existing link instead of nesting', () => {
    expect(link('[the ¦docs](https://x.y/z)')).toBe('[the docs](‹https://x.y/z›)');
    expect(link('[‹the docs›](https://x.y/z)')).toBe('[the docs](‹https://x.y/z›)');
  });

  it('keeps whitespace around the selection outside the link', () => {
    expect(link('a‹ b ›c')).toBe('a [b](‹url›) c');
  });

  it('links a selection across lines but not across a blank line', () => {
    expect(link('‹one\ntwo›')).toBe('[one\ntwo](‹url›)');
    expect(link('‹one\n\ntwo›')).toBeUndefined();
  });

  it('works on several cursors', () => {
    expect(link('‹a› ‹b›')).toBe('[a](‹url›) [b](‹url›)');
  });
});

describe('paste a URL over a selection', () => {
  it('makes a link and puts the caret after it', () => {
    expect(pasteUrl('see ‹the docs› now', 'https://example.com/a')).toBe('see [the docs](https://example.com/a)¦ now');
  });

  it('accepts mailto and ignores surrounding whitespace and a trailing newline', () => {
    expect(pasteUrl('‹mail me›', 'mailto:a@b.c')).toBe('[mail me](mailto:a@b.c)¦');
    expect(pasteUrl('‹x›', '  http://a.b/c\r\n')).toBe('[x](http://a.b/c)¦');
  });

  it('does nothing without a selection', () => {
    expect(pasteUrl('see ¦ now', 'https://example.com')).toBeUndefined();
  });

  it('does nothing for text that is not exactly one URL', () => {
    expect(pasteUrl('‹x›', 'see https://example.com')).toBeUndefined();
    expect(pasteUrl('‹x›', 'https://a.b https://c.d')).toBeUndefined();
    expect(pasteUrl('‹x›', 'ftp://a.b')).toBeUndefined();
    expect(pasteUrl('‹x›', 'https://')).toBeUndefined();
    expect(pasteUrl('‹x›', 'https://a.b\nsecond line')).toBeUndefined();
  });

  it('does nothing when the selection is multi-line, holds brackets or is itself a URL', () => {
    expect(pasteUrl('‹a\nb›', 'https://a.b')).toBeUndefined();
    expect(pasteUrl('‹a [b]›', 'https://a.b')).toBeUndefined();
    expect(pasteUrl('‹https://old.example›', 'https://a.b')).toBeUndefined();
  });

  it('does nothing when any selection is empty', () => {
    expect(pasteUrl('‹a› ¦', 'https://a.b')).toBeUndefined();
  });

  it('links every selection of a multi-cursor paste', () => {
    expect(pasteUrl('‹a› ‹b›', 'https://a.b')).toBe('[a](https://a.b)¦ [b](https://a.b)¦');
  });

  it('wraps a destination with unbalanced parentheses in angle brackets and leaves balanced ones', () => {
    expect(pasteUrl('‹w›', 'https://en.wikipedia.org/wiki/Foo_(bar)')).toBe('[w](https://en.wikipedia.org/wiki/Foo_(bar))¦');
    expect(pasteUrl('‹w›', 'https://a.b/x)y')).toBe('[w](<https://a.b/x)y>)¦');
  });

  it('keeps the selection untouched in the pasted-text check helper', () => {
    expect(isPasteableUrl(' https://a.b ')).toBe(true);
    expect(isPasteableUrl('a.b')).toBe(false);
  });
});

describe('imageMarkdown', () => {
  it('builds the image link and encodes spaces and parentheses', () => {
    expect(imageMarkdown('', 'assets/image-1.png')).toBe('![](assets/image-1.png)');
    expect(imageMarkdown('a [b]', 'assets/my pic (1).png')).toBe('![a  b](assets/my%20pic%20%281%29.png)');
  });
});
