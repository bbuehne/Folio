// A docket item as an inbox item, what changed between two of them, and an answer mapped back. No engine access: tested with
// plain Node. Everything in a docket item was written by a model: it is fitted and shown, never interpreted.
import type { DocketItem } from '../../types/index.d.ts'
import { LIMITS, MAX_ITEM_COST, asText, cutToCost, fitBlock, fitLine, wireCost, wireId } from './text.ts'
import type { Incoming } from './wire.ts'

/** The two answers a task takes. Fixed: Folio's `answer` has no field for "done". */
export const DONE = 'Done'
export const CANNOT = "I can't do this"

/** The first protocol with `status`, `assumption`, `asCorrection` and `session.status`. */
export const ASSUMED_PROTOCOL = 2

export type WireItem = {
  kind: 'question' | 'task' | 'note'
  title: string
  body?: string
  options?: string[]
  recommend?: string
  because?: string
  priority: 'low' | 'medium' | 'high'
  multiSelect?: true
  status?: 'assumed'
  assumption?: string
}

export type Built = {
  /** The id on the wire, and the docket's own. */
  id: string
  docketId: string
  item: WireItem
  /** Each offered option as Folio shows it, with the docket's exact label. */
  labels: Map<string, string>
  isHeld: boolean
}

export type DocketAnswer = { id: string; choices?: string[]; text?: string; from: string; asCorrection?: true }
export type DocketFinish = { id: string; isDone: boolean; note?: string; from: string }
export type Mapped = { answer: DocketAnswer } | { finish: DocketFinish } | { refuse: string }

const FROM = 'Folio'

const SHORTENED = 'This text was shortened. All of it is in CC-Docket.'

const numbered = (list: string[]): string => list.map((one, at) => `${at + 1}. ${one}`).join('\n')

type Offered = { labels: Map<string, string>; note?: string; full?: string }

/**
 * The options as Folio may offer them. A label Folio shows differently keeps its own label beside it. Where the list cannot be
 * shown whole, or two options would look the same, none is offered: a wrong choice is worse than typing.
 */
const offer = (options: unknown): Offered => {
  const list = [...new Set((Array.isArray(options) ? options : []).filter(one => typeof one === 'string'))] as string[]
  const labels = new Map(list.map(one => [fitLine(one, LIMITS.option), one]))
  const problem =
    list.length > LIMITS.options ? `This question has ${list.length} suggested answers and Folio shows at most ${LIMITS.options}, so none is offered here.`
    : labels.has('') ? 'One of the suggested answers has no text that can be shown, so none is offered here.'
    : labels.size !== list.length ? 'Some of the suggested answers would look the same here, so none is offered.'
    : undefined

  if (problem !== undefined) {
    return {
      labels: new Map(),
      note: `${problem} Choose in CC-Docket, or type your answer.`,
      full: `Suggested answers:\n${numbered(list.map(one => fitBlock(one, LIMITS.note)))}`,
    }
  }

  const long = list.map((one, at) => ({ one, at })).filter(({ one }) => one.trim().length > LIMITS.option)

  return {
    labels,
    ...(long.length === 0 ? {} : { full: long.map(({ one, at }) => `Suggested answer ${at + 1} in full: ${fitBlock(one, LIMITS.note)}`).join('\n\n') }),
  }
}

/** What the docket knows about an item that the inbox has no field for: short lines at the end of the body, never cut away. */
const notesOf = (item: DocketItem, offered: Offered, version: number): string[] => {
  const group = fitLine(item.group, 200)
  const held = fitLine(item.heldAnswer, 300)
  const blocks = fitLine(item.blocks, 240)
  const askedBy = fitLine(item.askedBy, 200)
  const assumption = fitLine(item.assumption, LIMITS.assumption)

  return [
    held !== '' ? `Already answered: ${held}. It goes to Claude once the rest of the group${group === '' ? '' : ` "${group}"`} is answered.` : '',
    held === '' && group !== '' ? `Part of the group "${group}": the answers go to Claude together.` : '',
    item.isDeferred === true ? 'You set this aside in CC-Docket.' : '',
    item.kind === 'task' ? `Choose "${DONE}" or "${CANNOT}". What you type goes along as a note.` : '',
    item.kind !== 'task' && item.kind !== 'question' ? 'This can only be answered in CC-Docket.' : '',
    offered.note ?? '',
    item.ifUnanswered === 'wait' ? `Claude will not guess this one${blocks === '' ? '.' : `. It holds up: ${blocks}`}` : '',
    item.ifUnanswered === 'blocked' ? `Claude has stopped until you answer${blocks === '' ? '.' : `: ${blocks}`}` : '',
    askedBy !== '' ? `Asked by a subagent: ${askedBy}` : '',
    item.status === 'assumed' && version < ASSUMED_PROTOCOL ?
      `Claude went ahead${assumption === '' ? ' on a guess' : ` assuming: ${assumption}`}. This Folio cannot send a correction; answer in CC-Docket.`
    : '',
  ].filter(one => one !== '')
}

export const buildItem = (item: DocketItem, version: number): Built => {
  const isTask = item.kind === 'task'
  const isQuestion = item.kind === 'question'
  const offered: Offered = isTask ? { labels: new Map([[DONE, DONE], [CANNOT, CANNOT]]) } : isQuestion ? offer(item.options) : { labels: new Map() }
  const options = [...offered.labels.keys()]
  const title = fitLine(item.title, LIMITS.title) || '(no title)'
  const notes = notesOf(item, offered, version).join('\n\n')
  const steps = (Array.isArray(item.steps) ? item.steps : []).map(step => fitLine(step, LIMITS.note)).filter(step => step !== '')
  const check = fitBlock(item.check, LIMITS.note)
  const long = [
    fitBlock(item.context, Number.MAX_SAFE_INTEGER),
    steps.length === 0 ? '' : `Steps:\n${numbered(steps)}`,
    check === '' ? '' : `How Claude will check: ${check}`,
    offered.full ?? '',
  ].filter(one => one !== '').join('\n\n')
  const isAssumed = item.status === 'assumed' && version >= ASSUMED_PROTOCOL
  const assumption = isAssumed ? fitLine(item.assumption, LIMITS.assumption) : ''
  // Folio marks a recommended option by its label, so it gets the label Folio shows.
  const recommended = [...offered.labels].find(([, own]) => own === item.recommend)?.[0]
  const isHeld = asText(item.heldAnswer) !== ''

  let recommend = ''
  let because = ''
  let left = 0

  // Text in other scripts costs six times as much on the wire: then the reasons give way before the question's own text does.
  for (const max of [LIMITS.note, 500]) {
    recommend = recommended ?? fitBlock(item.recommend, max)
    because = fitBlock(item.because, max)
    left = MAX_ITEM_COST - 800 - [title, notes, recommend, because, assumption, ...options].reduce((sum, one) => sum + wireCost(one), 0)

    if (left >= Math.min(12_000, wireCost(long))) {
      break
    }
  }

  const kept = cutToCost(long, LIMITS.body - notes.length - SHORTENED.length - 4, left)
  const body = [kept, kept === long ? '' : SHORTENED, notes].filter(one => one !== '').join('\n\n')
  const priority = item.priority === 'high' || item.priority === 'low' ? item.priority : 'medium'

  return {
    id: wireId(item.id),
    docketId: item.id,
    labels: offered.labels,
    isHeld,
    item: {
      kind: isTask ? 'task' : isQuestion ? 'question' : 'note',
      title,
      ...(body === '' ? {} : { body }),
      ...(options.length === 0 ? {} : { options }),
      ...(recommend === '' ? {} : { recommend }),
      ...(because === '' ? {} : { because }),
      // Set aside, or answered already: nothing here is pressing any more.
      priority: item.isDeferred === true || isHeld ? 'low' : priority,
      ...(isQuestion && item.isMulti === true && options.length > 0 ? { multiSelect: true as const } : {}),
      ...(isAssumed ? { status: 'assumed' as const } : {}),
      ...(assumption === '' ? {} : { assumption }),
    },
  }
}

/** What a field is set to when the item no longer has it. */
const CLEARED = { body: '', options: [], recommend: '', because: '', multiSelect: false, status: 'open' } as const

/** The changed fields for `item.update`; null when nothing changed; 'again' when only a new `item.add` can say it. */
export const changesOf = (before: WireItem, after: WireItem): Record<string, unknown> | 'again' | null => {
  const changed: Record<string, unknown> = {}

  for (const key of new Set([...Object.keys(before), ...Object.keys(after)]) as Set<keyof WireItem>) {
    if (JSON.stringify(before[key]) === JSON.stringify(after[key])) {
      continue
    }

    if (key === 'kind') {
      return 'again'
    }

    if (after[key] !== undefined) {
      changed[key] = after[key]
    } else if (key !== 'assumption') {
      changed[key] = CLEARED[key as keyof typeof CLEARED]
    } else if (after.status === 'assumed') {
      // An update cannot take an assumption away while the item stays assumed.
      return 'again'
    }
  }

  return Object.keys(changed).length === 0 ? null : changed
}

/** The person's answer as a call on the docket, or why it is not one. Only what they typed or chose, never anything added. */
export const mapAnswer = (built: Built, answer: Extract<Incoming, { type: 'answer' }>): Mapped => {
  if (built.item.kind === 'note') {
    return { refuse: 'This item can only be answered in CC-Docket.' }
  }

  const choices = answer.choices.map(label => built.labels.get(label))

  if (choices.includes(undefined)) {
    return { refuse: 'The item no longer has the option you chose.' }
  }

  if (built.item.kind === 'task') {
    // Text alone could mean either, and "done" would send Claude on: the person says which.
    if (choices.length !== 1) {
      return { refuse: `Choose "${DONE}" or "${CANNOT}" and send again; your text goes along as a note.` }
    }

    return { finish: { id: built.docketId, isDone: choices[0] === DONE, ...(answer.text === undefined ? {} : { note: answer.text }), from: FROM } }
  }

  return {
    answer: {
      id: built.docketId,
      ...(choices.length === 0 ? {} : { choices: choices as string[] }),
      ...(answer.text === undefined ? {} : { text: answer.text }),
      from: FROM,
      ...(answer.asCorrection ? { asCorrection: true as const } : {}),
    },
  }
}

/** An item that waits for the person now: not answered, not set aside, not one Claude moved on from. */
export const isWaiting = (item: DocketItem): boolean => item.status !== 'assumed' && item.isDeferred !== true && asText(item.heldAnswer) === ''
