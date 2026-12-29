import type { Child, EngineInterface, Register } from 'claude-code'
import type { DocketAbout, DocketQueue } from '../types/index.d.ts'
import { type DocketOutcome, type Effect, Link, type Mode, RETRY_MS } from './lib/link.ts'
import { placesOf, whyNotOpened } from './lib/places.ts'

// folio-link: shows this session's CC-Docket queue in Folio's Inbox and brings the person's answers back (ADR 0867).
// This file only wires: the rules are in lib/link.ts. It reads the queue through $.docket and nothing else of the session but
// what it is doing and its last report. Nothing here may delay or break the session: every failure ends in the debug log.

/** How long a session that ends waits for the bridge to say goodbye. All mods share about 1.5 s then. */
const GOODBYE_MS = 700
/**
 * CC-Docket reads its settings a moment after a session begins and says "shut" until then, so a "shut" at the beginning is
 * asked about again after these waits. After the last one the end of a turn asks, as always.
 */
const LOOK_AGAIN_MS = [500, 2_000, 5_000]
/** A bridge that does not end by itself after its input closed is ended. */
const LINGER_MS = 10_000

const USAGE = '`/folio-link` says how the connection stands. `/folio-link connect` connects, `/folio-link off` stops for this session.'

type Bridge = {
  turnEnded: (answer: string) => Promise<void>
  stateIs: (state: 'busy' | 'waiting' | 'idle') => Promise<void>
  command: (args: string) => Promise<string>
  end: (isLast: boolean) => Promise<void>
  begin: () => void
}

const openBridge = ($: EngineInterface, client: string, folioPath: string, startsFolio: boolean): Bridge => {
  const link = new Link(client, startsFolio)
  const children = new Map<number, Promise<Child | undefined>>()
  const endings = new Map<number, Promise<void>>()
  let isWatching = false
  let watched = 0
  let begun = 0
  let stream: AsyncIterator<DocketQueue> | undefined

  const debug = (text: string): void => $.ui.log(text, { to: 'debug' })

  /** Runs on without holding anything up; a failure is one line in the debug log. */
  const inBackground = (work: () => Promise<void>): void => {
    void work().catch(error => debug(`failed: ${String(error)}`))
  }

  // ---- Folio's bridge -------------------------------------------------------------------------------------------------

  /** Starts `folio bridge` from the first place that has it, or says why not. */
  const start = async (mode: Mode): Promise<{ token: Child } | { why: 'notFound' | 'refused' | 'failed'; text: string }> => {
    const places = placesOf(folioPath, await $.env.get('LOCALAPPDATA'), await $.env.get('HOME'))

    if ('problem' in places) {
      return { why: 'notFound', text: places.problem }
    }

    const { files, command, cwd, missing } = places
    let program = command

    for (const file of files) {
      try {
        if ((await $.fs.stat(file)).kind === 'file') {
          program = file
          break
        }
      } catch {
        // Not there: the next place.
      }
    }

    if (program === null) {
      return { why: 'notFound', text: missing }
    }

    try {
      const argv = mode === 'running' ? [program, 'bridge', '--no-start'] : [program, 'bridge']

      return { token: (await $.process.open({ argv, ...(cwd === undefined ? {} : { cwd }) })).token }
    } catch (error) {
      const text = error instanceof Error ? error.message : String(error)
      const why = whyNotOpened(text)

      return { why, text: why === 'notFound' ? missing : text }
    }
  }

  /** Reads one bridge until it ends. */
  const listen = async (attempt: number, token: Child): Promise<void> => {
    let code: number | null = null

    try {
      for (;;) {
        const piece = await $.process.read({ token })

        if ('exit' in piece) {
          code = piece.exit.code
          break
        }

        if (!('text' in piece)) {
          continue
        }

        if (piece.stream === 'stdout') {
          run(link.output(attempt, piece.text, await $.clock.now()))
        } else {
          debug(`the bridge wrote: ${piece.text.trim().slice(0, 500)}`)
        }
      }
    } catch (error) {
      debug(`reading the bridge ended: ${String(error)}`)
    }

    children.delete(attempt)
    endings.delete(attempt)
    run(link.exited(attempt, code, await $.clock.now()))
  }

  const open = (attempt: number, mode: Mode): void => {
    const opening = start(mode)
    const child = opening.then(opened => ('token' in opened ? opened.token : undefined))
    children.set(attempt, child)
    endings.set(
      attempt,
      opening
        .then(async opened => {
          if ('token' in opened) {
            await listen(attempt, opened.token)
          } else {
            children.delete(attempt)
            endings.delete(attempt)
            run(link.openFailed(attempt, opened.why, opened.text))
          }
        })
        .catch(error => debug(`the bridge failed: ${String(error)}`)),
    )
  }

  const send = async (attempt: number, text: string): Promise<void> => {
    const token = await children.get(attempt)

    if (token !== undefined) {
      await $.process.send({ token, text })
    }
  }

  const close = async (attempt: number): Promise<void> => {
    const token = await children.get(attempt)

    if (token === undefined) {
      return
    }

    await $.process.end({ token })
    $.clock.after(LINGER_MS, () => {
      if (children.has(attempt)) {
        inBackground(() => $.process.close({ token }))
      }
    })
  }

  // ---- effects ----------------------------------------------------------------------------------------------------------

  const settle = async (attempt: number, id: string, ask: () => Promise<DocketOutcome>): Promise<void> => {
    let result: DocketOutcome

    try {
      result = await ask()
    } catch (error) {
      result = { isAccepted: false, reason: `CC-Docket did not take the answer: ${error instanceof Error ? error.message : String(error)}` }
    }

    run(link.answered(attempt, id, result, await $.clock.now()))
  }

  const run = (effects: Effect[]): void => {
    for (const effect of effects) {
      switch (effect.do) {
        case 'open':
          open(effect.attempt, effect.mode)
          break
        case 'send':
          // The engine writes in the order asked; each of these waits for the same child first, which keeps that order.
          inBackground(() => send(effect.attempt, effect.text))
          break
        case 'close':
          inBackground(() => close(effect.attempt))
          break
        case 'answer':
          inBackground(() => settle(effect.attempt, effect.id, () => $.docket.answer(effect.call)))
          break
        case 'finish':
          inBackground(() => settle(effect.attempt, effect.id, () => $.docket.finish(effect.call)))
          break
        case 'say':
          $.ui.log(effect.text)
          break
        case 'status':
          $.ui.status(effect.text)
          break
        default:
          debug(effect.text)
      }
    }
  }

  // ---- the docket -------------------------------------------------------------------------------------------------------

  /** Whether CC-Docket is here and open; tells the link. */
  const look = async (): Promise<boolean> => {
    let about: DocketAbout

    try {
      about = await $.docket.about({})
    } catch {
      // Absent: a call on a missing interface throws a TypeError.
      run(link.docketIs('absent'))

      return false
    }

    if (about.api !== 1) {
      run(link.docketIs('unsupported', `CC-Docket ${String(about.version)} offers version ${String(about.api)}`))

      return false
    }

    if (about.isOpen !== true) {
      run(link.docketIs('shut'))

      return false
    }

    return true
  }

  /** Follows the queue until it is shut, gone, or replaced by a newer call. */
  const watch = async (): Promise<void> => {
    if (isWatching) {
      return
    }

    isWatching = true
    const mine = ++watched
    const beganAt = await $.clock.now()

    try {
      if (!(await look())) {
        return
      }

      run(link.docketIs('open'))

      try {
        const queues = $.docket.changes({})[Symbol.asyncIterator]()
        stream = queues

        for (;;) {
          const next = await queues.next()

          if (next.done === true || mine !== watched) {
            break
          }

          if (next.value.api !== 1) {
            run(link.docketIs('unsupported', `its queue has version ${String(next.value.api)}`))

            return
          }

          run(link.queueIs(next.value, await $.clock.now()))
        }
      } catch (error) {
        debug(`the queue's stream ended: ${String(error)}`)
      }

      if (mine !== watched) {
        return
      }

      // Shut, switched off or reloaded: what it is now decides what Folio may still show.
      if (!(await look())) {
        return
      }

      run(link.docketIs('unknown'))
    } finally {
      if (mine === watched) {
        isWatching = false
        stream = undefined
      }
    }

    // Still open, so CC-Docket was reloaded: follow it again, but never in a tight loop. Otherwise the next turn's end does.
    if ((await $.clock.now()) - beganAt >= RETRY_MS) {
      await watch()
    }
  }

  /** Follows the queue of a session that begins. */
  const watchFromTheStart = async (): Promise<void> => {
    const mine = ++begun
    // Not awaited: where the docket is open, this runs as long as the session.
    inBackground(watch)

    for (const wait of LOOK_AGAIN_MS) {
      await $.clock.sleep(wait)

      if (mine !== begun || isWatching || !link.isShut) {
        return
      }

      inBackground(watch)
    }
  }

  /** Drops the stream and asks for the queue anew: after /clear the session has another id. */
  const watchAnew = async (): Promise<void> => {
    const old = stream
    watched++
    isWatching = false
    stream = undefined
    // Not awaited: a stream that waits for a change ends only when it gets one.
    void Promise.resolve(old?.return?.()).catch(() => undefined)
    await watchFromTheStart()
  }

  inBackground(watchFromTheStart)

  return {
    turnEnded: async answer => {
      run(link.turnEnded(answer, await $.clock.now()))
      await watch()
    },
    stateIs: async state => run(link.stateIs(state, await $.clock.now())),
    command: async args => {
      const word = args.trim().toLowerCase()

      if (word === 'off') {
        run(link.offAsked())

        return link.describe()
      }

      if (word !== '' && word !== 'status' && word !== 'connect') {
        return USAGE
      }

      // The person may just have opened CC-Docket. The queue comes by itself; the answer here does not wait for it.
      if (!isWatching && (await look())) {
        run(link.docketIs('open'))
        inBackground(watch)
      }

      if (word === 'connect') {
        run(link.connectAsked(await $.clock.now()))
      }

      return link.describe()
    },
    end: async isLast => {
      const running = [...endings.values()]
      run(link.sessionEnded())

      if (isLast && running.length > 0) {
        await Promise.race([Promise.all(running), $.clock.sleep(GOODBYE_MS)])
      }
    },
    begin: () => {
      link.sessionBegan()
      inBackground(watchAnew)
    },
  }
}

export const register: Register = (on, options) => {
  let bridge: Bridge | undefined
  let hasStarted = false
  let hasEnded = false
  let state: 'busy' | 'waiting' | 'idle' = 'idle'

  on('session.start', async ($, e, next) => {
    const started = await next(e)

    if (hasStarted) {
      return started
    }

    hasStarted = true

    // Not awaited: the session goes on at once, whatever this takes.
    void (async () => {
      try {
        await $.command.register({
          name: 'folio-link',
          description: "Shows this session's questions in Folio: how it stands, connect, off",
          argumentHint: '[connect | off]',
          immediate: true,
        })
      } catch (error) {
        $.ui.log(`the command was not registered: ${String(error)}`, { to: 'debug' })
      }

      let version = ''

      try {
        ;({ version } = await $.session.version())
      } catch {
        // Only a label in Folio.
      }

      bridge = openBridge(
        $,
        `claude-code ${version}`.trim(),
        typeof options.folioPath === 'string' ? options.folioPath : '',
        options.startsFolio !== false,
      )
      await bridge.stateIs(state)
    })().catch(() => undefined)

    return started
  })

  on('session.end', async ($, e, next) => {
    hasEnded = true
    // The process goes on after a /clear or a resume: nothing to wait for there.
    const isLast = e.reason !== 'clear' && e.reason !== 'resume'
    const goodbye = bridge?.end(isLast).catch(() => undefined)
    const ended = await next(e)
    await goodbye

    return ended
  })

  // A /clear or a resume in the same process raises no session.start; the settings hooks' event says that the next one began.
  on('classic.SessionStart', async ($, e, next) => {
    const result = await next(e)

    if (hasEnded && e.source !== 'startup' && e.source !== 'compact') {
      hasEnded = false
      bridge?.begin()
    }

    return result
  })

  on('session.state', async ($, e, next) => {
    state = e.status
    void bridge?.stateIs(state).catch(() => undefined)

    return next(e)
  })

  on('turn.complete', async ($, e, next) => {
    const done = await next(e)

    if (e.agentId === undefined) {
      void bridge?.turnEnded(e.answer).catch(() => undefined)
    }

    return done
  })

  on('command.run', { command: 'folio-link' }, async ($, e) => {
    try {
      return { text: (await bridge?.command(e.args)) ?? 'folio-link is still starting. Try again in a moment.' }
    } catch (error) {
      return { text: `folio-link failed: ${String(error)}` }
    }
  })
}
