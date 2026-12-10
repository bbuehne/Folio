// Inline math `$...$` and `$$...$$` with Pandoc's dollar rules for single dollars (ADR 0261).
//
// Modelled on micromark-extension-math 3.1.0 `math-text.js` (MIT, Titus Wormer), which works like
// code (text): an opening run of dollars, content, and a closing run of the same size. remark-math
// accepts any single-dollar pair, so `$5 and $6` would be math. Folio adds Pandoc's rules
// (tex_math_dollars) for runs of exactly one dollar:
//
// - the opening `$` must have a non-whitespace character immediately to its right;
// - a `$` with whitespace immediately to its left cannot close, and it ends the attempt (the content
//   of single-dollar math cannot hold such a `$`), so the next `$` is tried as a new opener;
// - the closing `$` must not be followed immediately by an ASCII digit.
//
// Runs of two or more dollars (`$$x$$` inside a paragraph) keep remark-math's rules. The tokens and
// the resolver are the original construct's, so mdast-util-math builds the same `inlineMath` nodes.

import type { Code, Construct, Event, Extension, Resolver, State, Token, TokenizeContext, Tokenizer } from 'micromark-util-types';
import { asciiDigit, markdownLineEnding, markdownLineEndingOrSpace } from 'micromark-util-character';
import { codes, types } from 'micromark-util-symbol';

function eventAt(events: readonly Event[], index: number): Event {
  const event = events[index];
  if (event === undefined) throw new Error(`math text resolver: no event at ${String(index)}`);
  return event;
}

const tokenizeMathText: Tokenizer = function (this: TokenizeContext, effects, ok, nok) {
  let sizeOpen = 0;
  let size = 0;
  let token: Token | undefined;
  /** The last character consumed inside the math was whitespace (space or line ending). */
  let afterSpace = false;

  return start;

  function start(code: Code): State | undefined {
    if (code !== codes.dollarSign) return nok(code);
    effects.enter('mathText');
    effects.enter('mathTextSequence');
    return sequenceOpen(code);
  }

  function sequenceOpen(code: Code): State | undefined {
    if (code === codes.dollarSign) {
      effects.consume(code);
      sizeOpen++;
      return sequenceOpen;
    }

    // Pandoc: `$` followed by whitespace (or the end) does not open math.
    if (sizeOpen === 1 && (code === codes.eof || code === codes.horizontalTab || markdownLineEndingOrSpace(code))) return nok(code);
    effects.exit('mathTextSequence');
    return between(code);
  }

  function between(code: Code): State | undefined {
    if (code === codes.eof) return nok(code);

    if (code === codes.dollarSign) {
      // Pandoc: whitespace right before a single `$` ends the attempt.
      if (sizeOpen === 1 && afterSpace) return nok(code);
      token = effects.enter('mathTextSequence');
      size = 0;
      return sequenceClose(code);
    }

    if (code === codes.space) {
      effects.enter('space');
      effects.consume(code);
      effects.exit('space');
      afterSpace = true;
      return between;
    }

    if (markdownLineEnding(code)) {
      effects.enter(types.lineEnding);
      effects.consume(code);
      effects.exit(types.lineEnding);
      afterSpace = true;
      return between;
    }

    effects.enter('mathTextData');
    return data(code);
  }

  function data(code: Code): State | undefined {
    if (code === codes.eof || code === codes.space || code === codes.dollarSign || markdownLineEnding(code)) {
      effects.exit('mathTextData');
      return between(code);
    }

    effects.consume(code);
    afterSpace = code === codes.horizontalTab || code === codes.virtualSpace;
    return data;
  }

  function sequenceClose(code: Code): State | undefined {
    if (code === codes.dollarSign) {
      effects.consume(code);
      size++;
      return sequenceClose;
    }

    if (size === sizeOpen) {
      // Pandoc: `$` followed by a digit does not close (`$20,000 and $30,000`).
      if (sizeOpen === 1 && asciiDigit(code)) return nok(code);
      effects.exit('mathTextSequence');
      effects.exit('mathText');
      return ok(code);
    }

    // More or fewer dollars: data, as in the original construct.
    if (token !== undefined) token.type = 'mathTextData';
    afterSpace = false;
    return data(code);
  }
};

/** The original construct's resolver: strips one padding space on each side, merges data. */
const resolveMathText: Resolver = (events) => {
  let tailExitIndex = events.length - 4;
  let headEnterIndex = 3;
  let index: number;
  let enter: number | undefined;

  if (
    (eventAt(events, headEnterIndex)[1].type === types.lineEnding || eventAt(events, headEnterIndex)[1].type === 'space') &&
    (eventAt(events, tailExitIndex)[1].type === types.lineEnding || eventAt(events, tailExitIndex)[1].type === 'space')
  ) {
    index = headEnterIndex;
    while (++index < tailExitIndex) {
      if (eventAt(events, index)[1].type === 'mathTextData') {
        eventAt(events, tailExitIndex)[1].type = 'mathTextPadding';
        eventAt(events, headEnterIndex)[1].type = 'mathTextPadding';
        headEnterIndex += 2;
        tailExitIndex -= 2;
        break;
      }
    }
  }

  index = headEnterIndex - 1;
  tailExitIndex++;
  while (++index <= tailExitIndex) {
    if (enter === undefined) {
      if (index !== tailExitIndex && eventAt(events, index)[1].type !== types.lineEnding) enter = index;
    } else if (index === tailExitIndex || eventAt(events, index)[1].type === types.lineEnding) {
      eventAt(events, enter)[1].type = 'mathTextData';
      if (index !== enter + 2) {
        eventAt(events, enter)[1].end = eventAt(events, index - 1)[1].end;
        events.splice(enter + 2, index - enter - 2);
        tailExitIndex -= index - enter - 2;
        index = enter + 2;
      }

      enter = undefined;
    }
  }

  return events;
};

/** A `$` may only open when it does not follow another `$` (unless that one was escaped). */
function previous(this: TokenizeContext, code: Code): boolean {
  return code !== codes.dollarSign || this.events[this.events.length - 1]?.[1].type === types.characterEscape;
}

const mathTextConstruct: Construct = { name: 'mathText', tokenize: tokenizeMathText, resolve: resolveMathText, previous };

/** micromark text extension: Folio's inline math (replaces micromark-extension-math's `mathText`). */
export function mathTextSyntax(): Extension {
  return { text: { [codes.dollarSign]: mathTextConstruct } };
}
