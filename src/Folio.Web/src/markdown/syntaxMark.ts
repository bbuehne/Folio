// Highlight `==text==` (ADR 0211).
//
// Modelled on micromark-extension-gfm-strikethrough 2.1.0 (MIT, Titus Wormer): runs of exactly
// two `=` are attention-like sequences that open/close by the same flanking rules, are paired by
// a resolver, and may contain any phrasing (emphasis, code, links). `a == b` and `===` stay text.

import type { Extension as FromMarkdownExtension, Handle as FromMarkdownHandle } from 'mdast-util-from-markdown';
import type { Handle as ToMarkdownHandle, Options as ToMarkdownExtension } from 'mdast-util-to-markdown';
import { splice } from 'micromark-util-chunked';
import { classifyCharacter } from 'micromark-util-classify-character';
import { resolveAll } from 'micromark-util-resolve-all';
import { codes, constants, types } from 'micromark-util-symbol';
import type {
  Code,
  Construct,
  Event,
  Extension,
  Resolver,
  State,
  Token,
  TokenizeContext,
  Tokenizer,
} from 'micromark-util-types';
import type { Mark } from './nodes';

function eventAt(events: readonly Event[], index: number): Event {
  const event = events[index];
  if (event === undefined) throw new Error(`mark resolver: no event at ${String(index)}`);
  return event;
}

function size(token: Token): number {
  return token.end.offset - token.start.offset;
}

const resolveAllMark: Resolver = (events, context) => {
  let index = -1;

  while (++index < events.length) {
    const closer = eventAt(events, index);
    if (closer[0] !== 'enter' || closer[1].type !== 'markSequenceTemporary' || closer[1]._close !== true) {
      continue;
    }
    let open = index;
    while (open--) {
      const opener = eventAt(events, open);
      if (
        opener[0] === 'exit' &&
        opener[1].type === 'markSequenceTemporary' &&
        opener[1]._open === true &&
        size(closer[1]) === size(opener[1])
      ) {
        closer[1].type = 'markSequence';
        opener[1].type = 'markSequence';

        const mark: Token = {
          type: 'mark',
          start: { ...opener[1].start },
          end: { ...closer[1].end },
        };
        const text: Token = {
          type: 'markText',
          start: { ...opener[1].end },
          end: { ...closer[1].start },
        };

        const nextEvents: Event[] = [
          ['enter', mark, context],
          ['enter', opener[1], context],
          ['exit', opener[1], context],
          ['enter', text, context],
        ];

        const insideSpan = context.parser.constructs.insideSpan.null;
        if (insideSpan) {
          splice(nextEvents, nextEvents.length, 0, resolveAll(insideSpan, events.slice(open + 1, index), context));
        }

        splice(nextEvents, nextEvents.length, 0, [
          ['exit', text, context],
          ['enter', closer[1], context],
          ['exit', closer[1], context],
          ['exit', mark, context],
        ]);

        splice(events, open - 1, index - open + 3, nextEvents);
        index = open + nextEvents.length - 2;
        break;
      }
    }
  }

  for (const event of events) {
    if (event[1].type === 'markSequenceTemporary') event[1].type = types.data;
  }
  return events;
};

const tokenizeMark: Tokenizer = function (this: TokenizeContext, effects, ok, nok) {
  const previous = this.previous;
  const lastEvent = this.events[this.events.length - 1];
  let count = 0;
  return start;

  function start(code: Code): State | undefined {
    if (code !== codes.equalsTo) return nok(code);
    if (previous === codes.equalsTo && lastEvent?.[1].type !== types.characterEscape) return nok(code);
    effects.enter('markSequenceTemporary');
    return more(code);
  }

  function more(code: Code): State | undefined {
    const before = classifyCharacter(previous);
    if (code === codes.equalsTo) {
      if (count > 1) return nok(code);
      effects.consume(code);
      count++;
      return more;
    }
    if (count < 2) return nok(code);
    const token = effects.exit('markSequenceTemporary');
    const after = classifyCharacter(code);
    token._open = !after || (after === constants.attentionSideAfter && Boolean(before));
    token._close = !before || (before === constants.attentionSideAfter && Boolean(after));
    return ok(code);
  }
};

const markConstruct: Construct = { name: 'mark', tokenize: tokenizeMark, resolveAll: resolveAllMark };

/** micromark syntax extension for `==mark==`. */
export function markSyntax(): Extension {
  return {
    text: { [codes.equalsTo]: markConstruct },
    insideSpan: { null: [markConstruct] },
    attentionMarkers: { null: [codes.equalsTo] },
  };
}

/** mdast-util-from-markdown extension: `mark` nodes. */
export function markFromMarkdown(): FromMarkdownExtension {
  const enter: FromMarkdownHandle = function (token) {
    this.enter({ type: 'mark', children: [] }, token);
  };
  const exit: FromMarkdownHandle = function (token) {
    this.exit(token);
  };
  return { canContainEols: ['mark'], enter: { mark: enter }, exit: { mark: exit } };
}

const handleMarkBody: ToMarkdownHandle = (node: Mark, _parent, state, info) => {
  const tracker = state.createTracker(info);
  const exit = state.enter('mark');
  let value = tracker.move('==');
  value += state.containerPhrasing(node, { ...tracker.current(), before: value, after: '=' });
  value += tracker.move('==');
  exit();
  return value;
};
// mdast-util-to-markdown asks a handler's `peek` for its first character.
const handleMark = Object.assign(handleMarkBody, { peek: () => '=' });

/** mdast-util-to-markdown extension. A literal `==` in text is written as `\==`. */
export function markToMarkdown(): ToMarkdownExtension {
  return {
    handlers: { mark: handleMark },
    unsafe: [{ character: '=', after: '=', inConstruct: 'phrasing' }],
  };
}
