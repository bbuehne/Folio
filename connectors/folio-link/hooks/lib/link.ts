// What to do when: the connection to Folio as a state machine. It takes what happened and answers with effects for the hooks
// module to carry out, and holds no engine access, no timer and no process, so every rule can be tested with plain Node.
import type { DocketItem, DocketQueue, DocketSession } from '../../types/index.d.ts'
import {
  ASSUMED_PROTOCOL,
  type Built,
  type DocketAnswer,
  type DocketFinish,
  buildItem,
  changesOf,
  isWaiting,
  mapAnswer,
} from './items.ts'
import { LIMITS, fitLine, wireId } from './text.ts'
import {
  type Incoming,
  LineSplitter,
  PROTOCOL,
  PROTOCOL_WITHOUT_ROOT,
  type SessionStateWord,
  byeOf,
  deliveredOf,
  failedOf,
  helloOf,
  line,
  parseIncoming,
  statusOf,
} from './wire.ts'

/** Between two tries that the person did not ask for. */
export const RETRY_MS = 60_000

/** `running`: connect to a running Folio only (`--no-start`). `start`: start Folio when none runs. */
export type Mode = 'running' | 'start'

export type Effect =
  | { do: 'open'; attempt: number; mode: Mode }
  | { do: 'send'; attempt: number; text: string }
  /** The bridge has nothing more to do: its input is closed, and it ends by itself. */
  | { do: 'close'; attempt: number }
  | { do: 'answer'; attempt: number; id: string; call: DocketAnswer }
  | { do: 'finish'; attempt: number; id: string; call: DocketFinish }
  /** One line in the transcript, for what the person must know now. */
  | { do: 'say'; text: string }
  | { do: 'status'; text: string }
  | { do: 'debug'; text: string }

export type DocketState = 'unknown' | 'absent' | 'shut' | 'unsupported' | 'open'
export type OpenFailure = 'notFound' | 'refused' | 'failed'
export type DocketOutcome = { isAccepted: true; outcome: string } | { isAccepted: false; reason: string }

type Phase = 'none' | 'connecting' | 'permission' | 'connected'

/** Why the mod stays away from Folio until the person says `connect`. */
type Halt = { why: 'off' | 'refused' | OpenFailure; text: string }

type Shown = Built & {
  /** Folio was told the answer was taken while the docket still holds it (its group is not complete). */
  isDelivered: boolean
  /** The docket has shown that held answer since. */
  wasHeld: boolean
}

export class Link {
  private docket: DocketState = 'unknown'
  private docketText = ''
  private session: DocketSession | null = null
  /** Whether a queue came since the docket was last found shut or gone. */
  private hasQueue = false
  /** The person said `connect` before the queue was here. */
  private isConnectDue = false
  private items: DocketItem[] = []
  /** The session that ended: its docket may still speak once more before the next one's does. */
  private endedId: string | null = null

  private phase: Phase = 'none'
  private attempt = 0
  private mode: Mode = 'running'
  private helloProtocol = PROTOCOL
  private version = 0
  private lines = new LineSplitter()
  private lastError = ''
  private isSwitchedOff = false
  private waitingText = ''

  private halt: Halt | null = null
  private wasLost = false
  private hasTriedStarting = false
  private isKnownNotRunning = false
  private isOldFolio = false
  private lastTryAt: number | null = null

  private shown = new Map<string, Shown>()
  /** Items an earlier connection of this session showed: Folio may still list them. */
  private leftOver = new Set<string>()
  private answering = new Set<string>()

  private state: SessionStateWord = 'idle'
  private report = ''
  private sentStatus = ''
  private statusText = ''

  private readonly client: string
  private readonly startsFolio: boolean

  // Written out: Node runs these files by stripping types, which parameter properties do not survive.
  constructor(client: string, startsFolio: boolean) {
    this.client = client
    this.startsFolio = startsFolio
  }

  // ---- what happened ------------------------------------------------------------------------------------------------

  /** What `$.docket.about` said, or that its stream ended because the person shut it. */
  docketIs(state: DocketState, detail = ''): Effect[] {
    this.docket = state
    this.docketText = fitLine(detail, 200)

    if (state === 'open') {
      return this.finish([])
    }

    // Nothing may be shown that the person no longer opens to other mods.
    this.items = []
    this.hasQueue = false
    this.isConnectDue = false

    return this.finish(this.leave())
  }

  /** The queue as `$.docket.changes` streams it: the only source of what Folio shows. */
  queueIs(queue: DocketQueue, now: number): Effect[] {
    if (this.endedId !== null && queue.session.id === this.endedId) {
      return []
    }

    this.endedId = null
    const effects: Effect[] = []
    const isOther = this.session !== null && this.session.id !== queue.session.id

    if (isOther) {
      // The session went on under another id: one bridge serves one session.
      effects.push(...this.leave())
      this.leftOver.clear()
      this.report = ''
    }

    const isFirst = !this.hasQueue || isOther
    const known = new Set(this.items.map(one => one.id))
    this.docket = 'open'
    this.hasQueue = true
    this.session = queue.session
    this.items = queue.items
    const isNew = queue.items.some(one => isWaiting(one) && !known.has(one.id))

    if (this.phase === 'connected') {
      effects.push(...this.sync(), ...this.tellStatus(now))
    } else if (isFirst || isNew) {
      effects.push(...this.connect(now, this.isConnectDue ? 'person' : isFirst ? 'first' : 'item'))
    }

    this.isConnectDue = false

    return this.finish(effects)
  }

  /** The main conversation's turn ended: a moment to look again, and the session's latest report. */
  turnEnded(report: string, now: number): Effect[] {
    if (report.trim() !== '') {
      this.report = report
    }

    return this.finish([...this.connect(now, 'turn'), ...this.tellStatus(now)])
  }

  stateIs(state: 'busy' | 'waiting' | 'idle', now: number): Effect[] {
    this.state = state === 'busy' ? 'working' : state === 'waiting' ? 'waitingOnYou' : 'idle'

    return this.finish(this.tellStatus(now))
  }

  openFailed(attempt: number, why: OpenFailure, detail: string): Effect[] {
    if (attempt !== this.attempt) {
      return []
    }

    this.phase = 'none'
    const reason = fitLine(detail, 300)
    const text =
      why === 'notFound' ? reason
      : why === 'refused' ? `Claude Code refused to start Folio's bridge, by a policy or another mod: ${reason}`
      : `Folio's bridge did not start: ${reason}`

    return this.finish(this.stop({ why, text }))
  }

  output(attempt: number, piece: string, now: number): Effect[] {
    if (attempt !== this.attempt || this.phase === 'none') {
      return []
    }

    const effects: Effect[] = []

    for (const text of this.lines.push(piece)) {
      if (!this.isOpen) {
        break // a line before this one ended it
      }

      const message = parseIncoming(text)

      if (message === null) {
        effects.push({ do: 'debug', text: 'ignored a line from the bridge that is not a message this mod knows' })
      } else {
        effects.push(...this.hear(message, now))
      }
    }

    return this.finish(effects)
  }

  /** The bridge ended. Exit codes: 0 session over, 2 command line refused, 3 no Folio or Folio lost, 4 refused by Folio. */
  exited(attempt: number, code: number | null, now: number): Effect[] {
    if (attempt !== this.attempt || this.phase === 'none') {
      return []
    }

    const was = this.phase
    this.phase = 'none'
    this.forgetShown()

    if (this.isSwitchedOff || code === 4) {
      return this.finish(this.stop({ why: 'refused', text: this.lastError || 'Folio refused this session.' }))
    }

    if (was !== 'connecting') {
      // Folio was there and went away. The person may have closed it, so it is not started again unasked.
      this.wasLost = true
      this.isKnownNotRunning = false

      return this.finish([{ do: 'debug', text: `the connection to Folio was lost (${String(code)}): ${this.lastError}` }])
    }

    if (code === 3 || (code === 2 && this.mode === 'running')) {
      this.isKnownNotRunning = true
      this.isOldFolio ||= code === 2

      return this.finish(this.mode === 'running' ? this.connect(now, 'unavailable') : [])
    }

    return this.finish(
      this.stop({
        why: 'failed',
        text: code === 2 ? 'This Folio does not know "folio bridge". Update Folio.' : `Folio's bridge ended unexpectedly (${String(code)}). ${this.lastError}`.trim(),
      }),
    )
  }

  /** What the docket said to an answer that `answer` or `finish` carried to it. */
  answered(attempt: number, id: string, result: DocketOutcome, now: number): Effect[] {
    if (attempt !== this.attempt || this.phase !== 'connected' || this.session === null) {
      return []
    }

    this.answering.delete(id)
    const session = wireId(this.session.id)
    const shown = this.shown.get(id)
    const effects: Effect[] = []

    if (!result.isAccepted) {
      effects.push(this.send(failedOf(session, id, result.reason)))
    } else {
      effects.push(this.send(deliveredOf(session, id)))

      if (result.outcome === 'held') {
        if (shown !== undefined) {
          shown.isDelivered = true
        }
      } else if (shown !== undefined) {
        // It is on its way to Claude and gone from the queue. If the docket puts it back, its next queue shows it anew.
        this.items = this.items.filter(one => one.id !== shown.docketId)
        this.shown.delete(id)
        effects.push(this.send({ type: 'item.remove', session, id, reason: 'answered in Folio' }))
      }
    }

    return this.finish([...effects, ...this.sync(), ...this.tellStatus(now)])
  }

  /** The person's `/folio-link connect`. */
  connectAsked(now: number): Effect[] {
    this.halt = null
    this.wasLost = false
    this.hasTriedStarting = false
    this.isConnectDue = this.docket === 'open' && !this.hasQueue

    return this.finish(this.isConnectDue ? [] : this.connect(now, 'person'))
  }

  /** The person's `/folio-link off`: nothing more goes to Folio until `connect`. */
  offAsked(): Effect[] {
    const effects = this.leave()
    this.halt = { why: 'off', text: 'Switched off for this session.' }
    this.isConnectDue = false

    return this.finish(effects)
  }

  /** The session ends, or goes on under a new id (`/clear`). */
  sessionEnded(): Effect[] {
    const effects = this.leave()
    this.endedId = this.session?.id ?? null
    this.session = null
    this.hasQueue = false
    this.items = []
    this.leftOver.clear()
    this.report = ''
    this.state = 'idle'

    return effects
  }

  /** A session begins in the same process: any queue is taken again. */
  sessionBegan(): void {
    this.endedId = null
  }

  // ---- what the person is told ----------------------------------------------------------------------------------------

  /** Whether CC-Docket is here and said that it is not open to other mods. */
  get isShut(): boolean {
    return this.docket === 'shut'
  }

  /** One short line for the status area. The surface puts the mod's name before it. */
  get status(): string {
    switch (this.docket) {
      case 'unknown':
        return 'looking for CC-Docket'
      case 'absent':
        return 'CC-Docket is not here'
      case 'shut':
        return 'CC-Docket is shut to other mods (/docket mods on)'
      case 'unsupported':
        return 'this CC-Docket is too new or too old'
      default:
        if (!this.hasQueue) {
          return 'looking for CC-Docket'
        }
    }

    if (this.halt !== null) {
      return this.halt.why === 'off' ? 'off' : 'not connected to Folio (/folio-link)'
    }

    switch (this.phase) {
      case 'connected':
        return 'connected to Folio'
      case 'connecting':
        return 'connecting to Folio'
      case 'permission':
        return 'waiting for your permission in Folio'
      default:
        return this.wasLost ? 'connection to Folio lost' : 'Folio is not running'
    }
  }

  /** What `/folio-link` says. */
  describe(): string {
    const lines = [`**folio-link:** ${this.status}.`]

    if (this.docket === 'absent') {
      lines.push('Folio shows the questions and tasks that the CC-Docket mod queues. Install or turn on CC-Docket; this mod looks again when a turn ends, or at `/folio-link`.')
    } else if (this.docket === 'shut') {
      lines.push('Type `/docket mods on` to let other mods read and answer the queue. This mod looks again when a turn ends, or at `/folio-link`.')
    } else if (this.docket === 'unsupported') {
      lines.push(`It offers another version of its interface than this mod knows (1)${this.docketText === '' ? '' : `: ${this.docketText}`}. Update the older of the two.`)
    } else if (this.halt !== null) {
      lines.push(this.halt.text, '`/folio-link connect` tries again.')
    } else if (this.phase === 'permission') {
      lines.push(this.waitingText)
    } else if (this.phase === 'connected') {
      const left = this.items.length - this.shown.size
      lines.push(`Folio's Inbox shows ${this.shown.size} ${this.shown.size === 1 ? 'item' : 'items'} of this session.${left > 0 ? ` ${left} more are in CC-Docket only.` : ''}`)

      if (this.lastError !== '') {
        lines.push(`Folio's last message: ${this.lastError}`)
      }
    } else if (this.phase === 'none' && this.docket === 'open' && this.hasQueue) {
      lines.push(this.idleText())
    }

    return lines.join('\n\n')
  }

  private idleText(): string {
    const again = 'This mod looks for a running Folio when a question arrives or a turn ends, at most once a minute. `/folio-link connect` connects now'
    const starts = this.startsFolio ? ', and starts Folio if needed.' : '.'

    const failed = this.hasTriedStarting && this.lastError !== '' ? `${this.lastError} ` : ''

    return this.isOldFolio ?
        `${failed}This Folio is too old to be asked whether it is running. Update Folio. \`/folio-link connect\` connects now${starts}`
      : `${failed}${again}${starts}`
  }

  /** A method, so that a check after a call that may end it is not taken for settled. */
  private get isOpen(): boolean {
    return this.phase !== 'none'
  }

  // ---- inside ----------------------------------------------------------------------------------------------------------

  private connect(now: number, why: 'first' | 'item' | 'turn' | 'unavailable' | 'person'): Effect[] {
    if (this.docket !== 'open' || this.session === null || this.halt !== null || this.phase !== 'none') {
      return []
    }

    const isPerson = why === 'person'
    // Folio is started for the person's own command, or once for an item that waits, never after a lost connection.
    const mayStart = this.startsFolio && (isPerson || (!this.wasLost && !this.hasTriedStarting && this.items.some(isWaiting)))

    if (mayStart && (isPerson || this.isKnownNotRunning)) {
      return this.open(now, 'start')
    }

    const isTooSoon = this.lastTryAt !== null && now - this.lastTryAt < RETRY_MS

    if (why === 'unavailable' || (this.isOldFolio && !isPerson) || (isTooSoon && !isPerson && why !== 'first')) {
      return []
    }

    return this.open(now, 'running')
  }

  private open(now: number, mode: Mode): Effect[] {
    this.attempt++
    this.phase = 'connecting'
    this.mode = mode
    this.hasTriedStarting ||= mode === 'start'
    this.lastTryAt = now
    this.lines = new LineSplitter()
    this.lastError = ''
    this.isSwitchedOff = false
    this.helloProtocol = PROTOCOL
    this.sentStatus = ''

    return [{ do: 'open', attempt: this.attempt, mode }, this.hello()]
  }

  private hello(): Effect {
    return this.send(helloOf(this.session as DocketSession, this.client, this.helloProtocol))
  }

  private hear(message: Incoming, now: number): Effect[] {
    if (message.type === 'error') {
      return this.hearError(message)
    }

    if (message.type === 'answer') {
      return this.phase === 'connected' ? this.hearAnswer(message) : []
    }

    if (this.phase === 'connected') {
      return []
    }

    if (message.type === 'waiting') {
      this.phase = 'permission'
      this.waitingText = message.message || 'Folio asks you whether this session may connect.'

      return [{ do: 'say', text: `Folio asks whether this session may show its questions there. ${this.waitingText}` }]
    }

    this.phase = 'connected'
    this.version = Math.min(message.protocol, this.helloProtocol)
    this.lastError = ''
    this.isKnownNotRunning = false

    return [...this.sync(), ...this.tellStatus(now)]
  }

  private hearError(error: Extract<Incoming, { type: 'error' }>): Effect[] {
    const debug: Effect = { do: 'debug', text: `Folio said ${error.code}${error.id === undefined ? '' : ` (${fitLine(error.id, LIMITS.id)})`}: ${error.message}` }
    this.isSwitchedOff ||= error.code === 'connectorOff'

    // Folio does not have an item this mod takes back: that is what was wanted.
    if (error.code !== 'unknownItem') {
      this.lastError = error.message
    }

    if (this.phase === 'connecting' && (error.code === 'invalid' || error.code === 'unsupportedProtocol')) {
      if (this.helloProtocol > PROTOCOL_WITHOUT_ROOT) {
        // An older `folio bridge` does not know `root`, or not this version: once more, as it can read it.
        this.helloProtocol = PROTOCOL_WITHOUT_ROOT

        return [debug, this.hello()]
      }

      const attempt = this.attempt
      this.phase = 'none'

      return [debug, { do: 'close', attempt }, ...this.stop({ why: 'refused', text: `Folio did not take this session: ${error.message}` })]
    }

    return [debug]
  }

  private hearAnswer(answer: Extract<Incoming, { type: 'answer' }>): Effect[] {
    const session = wireId(this.session?.id)

    if (answer.session !== session) {
      return [this.send(failedOf(session, wireId(answer.id), 'This answer is for another session.'))]
    }

    const shown = this.shown.get(answer.id)

    if (shown === undefined) {
      return [this.send(failedOf(session, wireId(answer.id), 'This item is no longer waiting in the session.'))]
    }

    if (this.answering.has(answer.id)) {
      // The first one is on its way, and what becomes of it is still to be said.
      return [{ do: 'debug', text: `ignored a second answer to ${answer.id} while the first is on its way` }]
    }

    const mapped = mapAnswer(shown, answer)

    if ('refuse' in mapped) {
      return [this.send(failedOf(session, answer.id, mapped.refuse))]
    }

    this.answering.add(answer.id)

    return 'finish' in mapped ?
        [{ do: 'finish', attempt: this.attempt, id: answer.id, call: mapped.finish }]
      : [{ do: 'answer', attempt: this.attempt, id: answer.id, call: mapped.answer }]
  }

  /** Brings Folio's list to the queue's. */
  private sync(): Effect[] {
    if (this.phase !== 'connected' || this.session === null) {
      return []
    }

    const session = wireId(this.session.id)
    const effects: Effect[] = []
    // Folio takes 200 items of a session; the queue leads with what is most urgent.
    const wanted = new Map(this.items.slice(0, LIMITS.items).map(one => buildItem(one, this.version)).map(one => [one.id, one]))
    const remove = (id: string): void => {
      this.shown.delete(id)
      effects.push(this.send({ type: 'item.remove', session, id, reason: 'no longer waiting in the session' }))
    }

    for (const id of this.leftOver) {
      if (!wanted.has(id)) {
        remove(id)
      }
    }

    this.leftOver.clear()

    for (const id of [...this.shown.keys()]) {
      // While an answer is on its way its item stays, so that Folio can say what became of it.
      if (!wanted.has(id) && !this.answering.has(id)) {
        remove(id)
      }
    }

    for (const [id, built] of wanted) {
      const shown = this.shown.get(id)
      const wasPutBack = shown !== undefined && shown.isDelivered && shown.wasHeld && !built.isHeld
      const changes = shown === undefined || wasPutBack ? 'again' : changesOf(shown.item, built.item)

      if (changes === 'again') {
        if (shown !== undefined) {
          remove(id)
        }

        effects.push(this.send({ type: 'item.add', session, id, ...built.item }))
        this.shown.set(id, { ...built, isDelivered: false, wasHeld: false })
        continue
      }

      if (changes !== null) {
        effects.push(this.send({ type: 'item.update', session, id, ...changes }))
      }

      this.shown.set(id, { ...built, isDelivered: shown?.isDelivered === true, wasHeld: shown?.wasHeld === true || built.isHeld })
    }

    return effects
  }

  private tellStatus(now: number): Effect[] {
    if (this.phase !== 'connected' || this.version < ASSUMED_PROTOCOL || this.session === null) {
      return []
    }

    const state = this.state === 'idle' && this.items.some(isWaiting) ? 'waitingOnYou' : this.state
    const said = `${state}\n${this.report}`

    if (said === this.sentStatus) {
      return []
    }

    this.sentStatus = said

    return [this.send(statusOf(wireId(this.session.id), state, this.report, now))]
  }

  private send(message: object): Effect {
    return { do: 'send', attempt: this.attempt, text: line(message) }
  }

  private forgetShown(): void {
    for (const id of this.shown.keys()) {
      this.leftOver.add(id)
    }

    this.shown.clear()
    this.answering.clear()
  }

  /** Says goodbye and lets the bridge end. What it still says is no longer heard. */
  private leave(): Effect[] {
    if (this.phase === 'none') {
      return []
    }

    const attempt = this.attempt
    const effects: Effect[] = this.phase === 'connected' ? [this.send(byeOf(wireId(this.session?.id)))] : []
    this.phase = 'none'
    this.forgetShown()

    return [...effects, { do: 'close', attempt }]
  }

  private stop(halt: Halt): Effect[] {
    this.halt = halt

    return [{ do: 'say', text: `Not connected to Folio. ${halt.text} (\`/folio-link connect\` tries again)` }]
  }

  /** Adds the status line when it changed. */
  private finish(effects: Effect[]): Effect[] {
    const { status } = this

    if (status === this.statusText) {
      return effects
    }

    this.statusText = status

    return [...effects, { do: 'status', text: status }]
  }
}
