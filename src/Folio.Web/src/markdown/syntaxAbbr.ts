// Abbreviation definitions `*[HTML]: Hyper Text Markup Language` (PHP Markdown Extra syntax,
// ADR 0211).
//
// A definition is one whole line (after up to three spaces of indent). Like a link reference
// definition it cannot interrupt a paragraph, so it needs a blank line (or another definition,
// heading, etc.) before it. The label is one or more characters other than `]` (`\]` escapes);
// the value is the rest of the line, trimmed, and may be empty. The definition itself renders
// nothing; `toHast` wraps whole-word occurrences of the label in `<abbr title="value">`.

import type { Extension as FromMarkdownExtension, Handle as FromMarkdownHandle } from 'mdast-util-from-markdown';
import type { Handle as ToMarkdownHandle, Options as ToMarkdownExtension } from 'mdast-util-to-markdown';
import { markdownLineEnding, markdownSpace } from 'micromark-util-character';
import { codes, types } from 'micromark-util-symbol';
import type { Code, Construct, Extension, State, TokenizeContext, Tokenizer } from 'micromark-util-types';
import type { AbbrDefinition } from './nodes';

const tokenizeAbbrDefinition: Tokenizer = function (this: TokenizeContext, effects, ok, nok) {
  const interrupt = this.interrupt === true;
  let labelSize = 0;
  return start;

  function start(code: Code): State | undefined {
    if (code !== codes.asterisk || interrupt) return nok(code);
    effects.enter('abbrDefinition');
    effects.enter('abbrDefinitionMarker');
    effects.consume(code);
    return bracket;
  }

  function bracket(code: Code): State | undefined {
    if (code !== codes.leftSquareBracket) return nok(code);
    effects.consume(code);
    effects.exit('abbrDefinitionMarker');
    effects.enter('abbrDefinitionLabel');
    effects.enter(types.chunkString, { contentType: 'string' });
    return label;
  }

  function label(code: Code): State | undefined {
    if (code === codes.eof || markdownLineEnding(code)) return nok(code);
    if (code === codes.rightSquareBracket) {
      if (labelSize === 0) return nok(code);
      effects.exit(types.chunkString);
      effects.exit('abbrDefinitionLabel');
      effects.enter('abbrDefinitionMarker');
      effects.consume(code);
      return colon;
    }
    labelSize++;
    effects.consume(code);
    return code === codes.backslash ? labelEscape : label;
  }

  function labelEscape(code: Code): State | undefined {
    if (code === codes.rightSquareBracket || code === codes.backslash) {
      labelSize++;
      effects.consume(code);
      return label;
    }
    return label(code);
  }

  function colon(code: Code): State | undefined {
    if (code !== codes.colon) return nok(code);
    effects.consume(code);
    effects.exit('abbrDefinitionMarker');
    return spaceBefore;
  }

  function spaceBefore(code: Code): State | undefined {
    if (markdownSpace(code)) {
      effects.enter(types.whitespace);
      return space(code);
    }
    return valueStart(code);
  }

  function space(code: Code): State | undefined {
    if (markdownSpace(code)) {
      effects.consume(code);
      return space;
    }
    effects.exit(types.whitespace);
    return valueStart(code);
  }

  function valueStart(code: Code): State | undefined {
    if (code === codes.eof || markdownLineEnding(code)) return end(code);
    effects.enter('abbrDefinitionValue');
    effects.enter(types.chunkString, { contentType: 'string' });
    return value(code);
  }

  function value(code: Code): State | undefined {
    if (code === codes.eof || markdownLineEnding(code)) {
      effects.exit(types.chunkString);
      effects.exit('abbrDefinitionValue');
      return end(code);
    }
    effects.consume(code);
    return value;
  }

  function end(code: Code): State | undefined {
    effects.exit('abbrDefinition');
    return ok(code);
  }
};

const abbrDefinitionConstruct: Construct = { name: 'abbrDefinition', tokenize: tokenizeAbbrDefinition };

/** micromark syntax extension for abbreviation definitions. */
export function abbrSyntax(): Extension {
  return { flow: { [codes.asterisk]: abbrDefinitionConstruct } };
}

/** mdast-util-from-markdown extension: `abbrDefinition` nodes. */
export function abbrFromMarkdown(): FromMarkdownExtension {
  const enterDefinition: FromMarkdownHandle = function (token) {
    this.enter({ type: 'abbrDefinition', label: '', value: '' }, token);
  };
  const buffer: FromMarkdownHandle = function () {
    this.buffer();
  };
  const current = (context: { stack: unknown[] }): AbbrDefinition => {
    const node = context.stack[context.stack.length - 1] as AbbrDefinition;
    return node;
  };
  const exitLabel: FromMarkdownHandle = function () {
    const text = this.resume();
    current(this).label = text;
  };
  const exitValue: FromMarkdownHandle = function () {
    const text = this.resume();
    current(this).value = text.trim();
  };
  const exitDefinition: FromMarkdownHandle = function (token) {
    this.exit(token);
  };
  return {
    enter: {
      abbrDefinition: enterDefinition,
      abbrDefinitionLabel: buffer,
      abbrDefinitionValue: buffer,
    },
    exit: {
      abbrDefinition: exitDefinition,
      abbrDefinitionLabel: exitLabel,
      abbrDefinitionValue: exitValue,
    },
  };
}

const handleAbbrDefinition: ToMarkdownHandle = (node: AbbrDefinition, _parent, state) => {
  const exit = state.enter('abbrDefinition');
  const label = node.label.replace(/[\\\]]/g, '\\$&');
  exit();
  return node.value === '' ? `*[${label}]:` : `*[${label}]: ${node.value}`;
};

/** mdast-util-to-markdown extension. */
export function abbrToMarkdown(): ToMarkdownExtension {
  return {
    handlers: { abbrDefinition: handleAbbrDefinition },
    // Consecutive definitions stay on consecutive lines, as people write them.
    join: [(left, right) => (left.type === 'abbrDefinition' && right.type === 'abbrDefinition' ? 0 : undefined)],
  };
}
