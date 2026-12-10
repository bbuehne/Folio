// Subscript `~x~` and superscript `^x^` (Pandoc rules, ADR 0211).
//
// The content between the markers may not be empty and may not contain unescaped spaces, tabs
// or line endings, so prose such as `~5 ms to ~10 ms` or `a ^ b` stays literal. Backslash
// escapes and character references work inside (`~a\~b~`). There is no nested markup.
// `~~x~~` is GFM strikethrough: a `~` run of two never starts or ends a subscript, and GFM's
// single-tilde strikethrough is switched off (remark-gfm `singleTilde: false`).

import type { Extension as FromMarkdownExtension, Handle as FromMarkdownHandle } from 'mdast-util-from-markdown';
import type { Handle as ToMarkdownHandle, Options as ToMarkdownExtension } from 'mdast-util-to-markdown';
import { markdownLineEndingOrSpace } from 'micromark-util-character';
import { codes, types } from 'micromark-util-symbol';
import type { Code, Construct, Extension, State, TokenizeContext, Tokenizer } from 'micromark-util-types';
import type { Subscript, Superscript } from './nodes';

interface Spec {
  readonly marker: number;
  readonly node: 'subscript' | 'superscript';
  readonly markerToken: 'subscriptMarker' | 'superscriptMarker';
  readonly textToken: 'subscriptText' | 'superscriptText';
}

const sub: Spec = {
  marker: codes.tilde,
  node: 'subscript',
  markerToken: 'subscriptMarker',
  textToken: 'subscriptText',
};
const sup: Spec = {
  marker: codes.caret,
  node: 'superscript',
  markerToken: 'superscriptMarker',
  textToken: 'superscriptText',
};

function construct(spec: Spec): Construct {
  const tokenize: Tokenizer = function (this: TokenizeContext, effects, ok, nok) {
    const previous = this.previous;
    const lastEvent = this.events[this.events.length - 1];
    return start;

    function start(code: Code): State | undefined {
      // A marker right after the same marker belongs to a longer run (e.g. `~~` strikethrough),
      // unless that previous marker was escaped.
      if (code !== spec.marker) return nok(code);
      if (previous === spec.marker && lastEvent?.[1].type !== types.characterEscape) {
        return nok(code);
      }
      effects.enter(spec.node);
      effects.enter(spec.markerToken);
      effects.consume(code);
      effects.exit(spec.markerToken);
      return open;
    }

    function open(code: Code): State | undefined {
      if (code === spec.marker || code === codes.eof || markdownLineEndingOrSpace(code)) {
        return nok(code);
      }
      effects.enter(spec.textToken);
      effects.enter(types.chunkString, { contentType: 'string' });
      return inside(code);
    }

    function inside(code: Code): State | undefined {
      if (code === codes.eof || markdownLineEndingOrSpace(code)) return nok(code);
      if (code === spec.marker) {
        effects.exit(types.chunkString);
        effects.exit(spec.textToken);
        effects.enter(spec.markerToken);
        effects.consume(code);
        effects.exit(spec.markerToken);
        return after;
      }
      effects.consume(code);
      return code === codes.backslash ? escape : inside;
    }

    function escape(code: Code): State | undefined {
      if (code === spec.marker || code === codes.backslash) {
        effects.consume(code);
        return inside;
      }
      return inside(code);
    }

    function after(code: Code): State | undefined {
      // `~a~~` is not a subscript followed by a stray marker: leave the whole run alone.
      if (code === spec.marker) return nok(code);
      effects.exit(spec.node);
      return ok(code);
    }
  };
  return { name: spec.node, tokenize };
}

/** micromark syntax extension for `~sub~` and `^sup^`. */
export function subSupSyntax(): Extension {
  return {
    text: {
      [codes.tilde]: construct(sub),
      [codes.caret]: construct(sup),
    },
  };
}

/** mdast-util-from-markdown extension: `subscript` / `superscript` nodes. */
export function subSupFromMarkdown(): FromMarkdownExtension {
  const enterSub: FromMarkdownHandle = function (token) {
    this.enter({ type: 'subscript', children: [] }, token);
  };
  const enterSup: FromMarkdownHandle = function (token) {
    this.enter({ type: 'superscript', children: [] }, token);
  };
  const exit: FromMarkdownHandle = function (token) {
    this.exit(token);
  };
  return {
    enter: { subscript: enterSub, superscript: enterSup },
    exit: { subscript: exit, superscript: exit },
  };
}

function handler(marker: string, construct: 'subscript' | 'superscript'): ToMarkdownHandle {
  const handle: ToMarkdownHandle = (node: Subscript | Superscript, _parent, state, info) => {
    const tracker = state.createTracker(info);
    const exit = state.enter(construct);
    let value = tracker.move(marker);
    value += state.containerPhrasing(node, { ...tracker.current(), before: value, after: marker });
    value += tracker.move(marker);
    exit();
    return value;
  };
  // mdast-util-to-markdown asks a handler's `peek` for its first character.
  return Object.assign(handle, { peek: () => marker });
}

/**
 * mdast-util-to-markdown extension. `~` in phrasing is already escaped by GFM strikethrough's
 * unsafe rule; `^` followed by a non-space is escaped here so text never turns into superscript.
 * Known limit: a subscript/superscript whose text contains whitespace cannot be written back in
 * this syntax (it serializes, but re-parses as literal text). Only the WYSIWYG phase can create one.
 */
export function subSupToMarkdown(): ToMarkdownExtension {
  return {
    handlers: {
      subscript: handler('~', 'subscript'),
      superscript: handler('^', 'superscript'),
    },
    unsafe: [{ character: '^', after: '[^\\s]', inConstruct: 'phrasing' }],
  };
}
