// The mod as Claude Code loads it, with a stand-in for CC-Docket and for the bridge process: no Folio is started or reached.
// The rules themselves are tested in link.test.mjs; these check that they are wired to the session. Run: claude plugin test <folder>
import { expect, mock, test } from 'claude-code/testing'
import type { Engine } from 'claude-code/testing'
import type { On } from 'claude-code'
import type { DocketItem } from '../types/index.d.ts'

type Docket = {
  api?: number
  isOpen?: boolean
  id?: string
  items?: Partial<DocketItem>[]
  /** What `answer` and `finish` return; `throw` makes them throw. */
  result?: object | 'throw'
}

// Stands in for CC-Docket. The kit loads it as a module of its own, so tests set it and read its calls through its command.
const DOCKET = {
  name: 'cc-docket',
  register: (on: On) => {
    let now = { api: 1, isOpen: true, id: 's-1', items: [] as object[], result: { isAccepted: true, outcome: 'sent' } as object | string }
    let revision = 0
    let wakes: (() => void)[] = []
    const calls: object[] = []
    const session = () => ({ id: now.id, name: 'api', cwd: 'C:\\work\\shelf\\api', root: 'C:\\work\\shelf\\api', repoRoot: null, project: 'C:\\work\\shelf' })
    const take = (call: object) => {
      calls.push(call)

      if (now.result === 'throw') {
        throw new Error('the pane is gone')
      }

      return now.result
    }

    on('engine.create', async ($, e, next) => {
      const beneath = await next(e)
      const docket = {
        about: async () => ({ api: now.api, version: '9.9.9', isOpen: now.isOpen, session: session() }),
        async *changes() {
          for (;;) {
            if (!now.isOpen) {
              return
            }

            const seen = revision
            yield { api: now.api, revision, session: session(), items: now.items }

            if (seen === revision) {
              await new Promise<void>(done => wakes.push(done))
            }
          }
        },
        answer: async (call: object) => take({ answer: call }),
        finish: async (call: object) => take({ finish: call }),
      }

      return { ...beneath, docket } as never
    })
    on('command.run', { command: 'fake-docket' }, async ($, e) => {
      now = { ...now, ...(JSON.parse(e.args) as object) }
      revision++
      const waiting = wakes
      wakes = []
      waiting.forEach(wake => wake())

      return { text: JSON.stringify(calls) }
    })
  },
}

const AT = { origin: { kind: 'composer' }, presentation: { isFullscreen: false, columns: 80 } }

const item = (id: string, over: Partial<DocketItem> = {}): Partial<DocketItem> => ({
  id, kind: 'question', title: 'Tabs or spaces?', context: '', options: ['Tabs', 'Spaces'], isMulti: false,
  priority: 'medium', ifUnanswered: 'assume', status: 'open', isDeferred: false, ...over,
})

type Sent = Record<string, unknown> & { type: string }
type Bridge = { argv: readonly string[]; cwd: string | undefined; sent: Sent[]; isEnded: boolean; say: (message: object) => Promise<void>; exit: (code: number) => Promise<void> }

/** A full path on the system that runs the tests: Claude Code would put its own folder before any other. */
const LOCAL = /^(file:\/\/\/)?[A-Za-z]:/.test(import.meta.url) ? 'C:\\Local' : '/Local'

/** A session with the mod in it. `refuse` makes the start of a process fail with that text. */
const world = ($: Engine, on: On, { refuse, hasFolio = true, isDeaf = false, env = { LOCALAPPDATA: LOCAL } }: { refuse?: string; hasFolio?: boolean; isDeaf?: boolean; env?: Record<string, string> } = {}) => {
  const clock = mock.clock(on, { now: 1_800_000_000_000 })
  mock.env(on, env)
  const bridges: Bridge[] = []
  const pieces: { queue: object[]; wake: (() => void) | undefined }[] = []
  const said: string[] = []
  const lines: (string | undefined)[] = []
  // The engine hands hooks a token of its own: each new one is the next bridge, since the mod writes to each at once.
  const tokens: string[] = []
  const at = (e: { token: unknown }): number => {
    const token = JSON.stringify(e.token)

    return tokens.includes(token) ? tokens.indexOf(token) : tokens.push(token) - 1
  }
  const put = async (index: number, piece: object): Promise<void> => {
    pieces[index]!.queue.push(piece)
    pieces[index]!.wake?.()
    await clock.settle()
  }

  on('session.start', (_, e) => ({ cwd: e.cwd }))
  on('session.end', (_, e) => ({ sessionId: e.sessionId }))
  on('turn.complete', (_, e) => ({ text: e.answer }))
  on('classic.SessionStart', () => ({}))
  on('session.version', () => ({ value: { version: '2.1.0' } }) as never)
  on('fs.stat', () => (hasFolio ? { value: { kind: 'file' } } : { deny: 'ENOENT: no such file' }) as never)
  on('ui.status', (_, e) => (lines.push(e.text), { value: undefined }))
  on('ui.log', (_, e) => {
    if (e.to !== 'debug') {
      said.push(e.text)
    }

    return { value: undefined }
  })
  on('process.open', (_, e) => {
    if (refuse !== undefined) {
      return { deny: refuse }
    }

    const index = bridges.length
    pieces.push({ queue: [], wake: undefined })
    bridges.push({
      argv: e.argv,
      cwd: e.cwd,
      sent: [],
      isEnded: false,
      say: message => put(index, { stream: 'stdout', text: `${JSON.stringify(message)}\n` }),
      exit: code => put(index, { exit: { code, signal: null } }),
    })

    return { value: { token: `c${index}` as never, pid: 1 } }
  })
  on('process.send', (_, e) => {
    bridges[at(e)]!.sent.push(...String(e.text).split('\n').filter(Boolean).map(one => JSON.parse(one) as Sent))

    return { value: undefined }
  })
  on('process.end', (_, e) => {
    bridges[at(e)]!.isEnded = true

    if (!isDeaf) {
      void put(at(e), { exit: { code: 0, signal: null } })
    }

    return { value: undefined }
  })
  on('process.close', () => ({ value: undefined }))
  on('process.read', async (_, e) => {
    const from = pieces[at(e)]!

    while (from.queue.length === 0) {
      await new Promise<void>(done => (from.wake = done))
    }

    return { value: from.queue.shift() } as never
  })

  return {
    clock,
    bridges,
    said,
    last: () => bridges.at(-1)!,
    status: () => lines.at(-1),
    start: async () => {
      await $.session.start({ cwd: 'C:\\work\\shelf', surface: null, isInteractive: false })
      await clock.settle()
    },
    docket: async (next: Docket): Promise<unknown[]> => {
      const { text } = await $.command.run({ command: 'fake-docket', args: JSON.stringify(next), ...AT } as never)
      await clock.settle()

      return JSON.parse(text ?? '[]') as unknown[]
    },
    link: async (args = ''): Promise<string> => {
      const { text } = await $.command.run({ command: 'folio-link', args, ...AT } as never)
      await clock.settle()

      return text ?? ''
    },
    turn: async (answer = 'Done.', agentId?: string) => {
      const done = await $.turn.complete({ answer, durationMs: 1, isAborted: false, turnId: 't', reason: 'answer', ...(agentId === undefined ? {} : { agentId }) } as never)
      await clock.settle()

      return done
    },
  }
}

// The kit's clock takes a real second to settle when nothing but the queue's stream is under way.
const WITH = { plugins: [DOCKET], timeoutMs: 30_000 }
const types = (bridge: Bridge): string[] => bridge.sent.map(one => one.type)

test('without CC-Docket it says so and starts nothing', async ($, on) => {
  const it = world($, on)
  await it.start()
  await it.turn()
  expect(it.status()).toMatch(/CC-Docket is not here/)
  expect(await it.link('connect')).toMatch(/Install or turn on CC-Docket/)
  expect(it.bridges).toHaveLength(0)
  expect(it.said).toHaveLength(0)
})

test('shut, opened later, shut again', WITH, async ($, on) => {
  const it = world($, on)
  await it.docket({ isOpen: false, items: [item('q1')] })
  await it.start()
  expect(it.status()).toMatch(/\/docket mods on/)
  expect(it.bridges).toHaveLength(0)

  await it.docket({ isOpen: true })
  expect(it.bridges).toHaveLength(0)
  await it.turn()
  expect(it.bridges).toHaveLength(1)
  await it.last().say({ type: 'welcome', protocol: 3 })
  expect(types(it.last())).toEqual(['hello', 'item.add', 'session.status'])
  expect(it.status()).toBe('connected to Folio')

  await it.docket({ isOpen: false })
  expect(types(it.last()).at(-1)).toBe('bye')
  expect(it.last().isEnded).toBe(true)
  expect(it.status()).toMatch(/shut/)
})

test('an interface of another version is refused in words', WITH, async ($, on) => {
  const it = world($, on)
  await it.docket({ api: 2 })
  await it.start()
  expect(await it.link()).toMatch(/offers version 2/)
  expect(it.bridges).toHaveLength(0)
})

test('it connects to a running Folio only, and shows the queue as it changes', WITH, async ($, on) => {
  const it = world($, on)
  await it.start()
  const bridge = it.last()
  expect(bridge.argv).toEqual([`${LOCAL}\\FolioApp\\current\\bin\\folio.exe`, 'bridge', '--no-start'])
  expect(bridge.cwd).toBe(LOCAL)
  expect(bridge.sent[0]).toEqual({ type: 'hello', session: 's-1', name: 'shelf', cwd: 'C:\\work\\shelf\\api', client: 'claude-code 2.1.0', protocol: 3, root: 'C:\\work\\shelf' })
  await bridge.say({ type: 'welcome', protocol: 3 })
  await it.docket({ items: [item('q1')] })
  await it.docket({ items: [item('q1', { status: 'assumed', assumption: 'Tabs' })] })
  await it.docket({ items: [item('q1')] })
  await it.docket({ items: [] })
  const items = bridge.sent.filter(one => one.type.startsWith('item.'))
  expect(items.map(one => one.type)).toEqual(['item.add', 'item.update', 'item.update', 'item.remove'])
  expect(items[1]).toMatchObject({ status: 'assumed', assumption: 'Tabs' })
  expect(items[2]).toEqual({ type: 'item.update', session: 's-1', id: 'q1', status: 'open' })
})

test('answers: taken, held, refused, thrown, unknown, for another session', WITH, async ($, on) => {
  const it = world($, on)
  await it.docket({ items: [item('q1'), item('q2'), item('t1', { kind: 'task', options: [] })] })
  await it.start()
  const bridge = it.last()
  await bridge.say({ type: 'welcome', protocol: 3 })
  const answer = async (over: object): Promise<Sent[]> => {
    const before = bridge.sent.length
    await bridge.say({ type: 'answer', session: 's-1', choices: ['Tabs'], ...over })

    return bridge.sent.slice(before).filter(one => one.type.startsWith('answer.'))
  }

  await it.docket({ result: { isAccepted: false, reason: 'It takes one option.' } })
  expect(await answer({ id: 'q1' })).toEqual([{ type: 'answer.failed', id: 'q1', reason: 'It takes one option.', session: 's-1' }])
  await it.docket({ result: 'throw' })
  expect((await answer({ id: 'q1' }))[0]?.reason).toMatch(/the pane is gone/)
  await it.docket({ result: { isAccepted: true, outcome: 'held' } })
  expect((await answer({ id: 'q1' }))[0]?.type).toBe('answer.delivered')
  expect(types(bridge)).not.toContain('item.remove')
  await it.docket({ result: { isAccepted: true, outcome: 'sent' } })
  expect((await answer({ id: 'q2', text: 'Four.', asCorrection: true }))[0]?.type).toBe('answer.delivered')
  expect((await answer({ id: 't1', choices: ["I can't do this"], text: 'No rights.' }))[0]?.type).toBe('answer.delivered')
  expect((await answer({ id: 'q9' }))[0]?.type).toBe('answer.failed')
  expect((await answer({ id: 'q1', session: 's-2' }))[0]?.type).toBe('answer.failed')

  const plain = { answer: { id: 'q1', choices: ['Tabs'], from: 'Folio' } }
  expect(await it.docket({})).toEqual([
    plain,
    plain,
    plain,
    { answer: { id: 'q2', choices: ['Tabs'], text: 'Four.', from: 'Folio', asCorrection: true } },
    { finish: { id: 't1', isDone: false, note: 'No rights.', from: 'Folio' } },
  ])
})

test('an older bridge gets a second hello without the root', WITH, async ($, on) => {
  const it = world($, on)
  await it.start()
  await it.last().say({ type: 'error', code: 'invalid', message: 'root' })
  expect(it.last().sent.map(one => one.protocol)).toEqual([3, 2])
  expect(it.last().sent[1]).not.toHaveProperty('root')
  expect(it.bridges).toHaveLength(1)
})

test('waiting for permission is said in the session; a refusal is not retried', WITH, async ($, on) => {
  const it = world($, on)
  await it.docket({ items: [item('q1')] })
  await it.start()
  await it.last().say({ type: 'waiting', reason: 'permission', message: 'Allow it in Folio.' })
  expect(it.said.join()).toMatch(/Allow it in Folio\./)
  await it.last().say({ type: 'error', code: 'connectorOff', message: 'Turned off in Settings.' })
  await it.last().exit(4)
  expect(it.said).toHaveLength(2)
  await it.clock.advance(600_000)
  await it.turn()
  await it.docket({ items: [item('q2')] })
  expect(it.bridges).toHaveLength(1)
  expect(await it.link()).toMatch(/Turned off in Settings\./)
  await it.link('connect')
  expect(it.bridges).toHaveLength(2)
})

test('Folio is started for a waiting question, and not again once it was lost', WITH, async ($, on) => {
  const it = world($, on)
  await it.docket({ items: [item('q1')] })
  await it.start()
  await it.last().exit(3)
  expect(it.last().argv.slice(1)).toEqual(['bridge'])
  await it.last().say({ type: 'welcome', protocol: 3 })
  await it.last().exit(3)
  expect(it.bridges).toHaveLength(2)
  await it.turn()
  expect(it.bridges).toHaveLength(2)
  await it.clock.advance(61_000)
  expect(it.bridges).toHaveLength(2)
  await it.turn()
  expect(it.bridges).toHaveLength(3)
  expect(it.last().argv).toContain('--no-start')
  await it.last().exit(3)
  expect(it.bridges).toHaveLength(3)
})

test('startsFolio off: never started', { ...WITH, options: { startsFolio: false } }, async ($, on) => {
  const it = world($, on)
  await it.docket({ items: [item('q1')] })
  await it.start()
  await it.last().exit(3)
  expect(it.bridges).toHaveLength(1)
})

test('an older folio.exe that refuses --no-start counts as none running', WITH, async ($, on) => {
  const it = world($, on)
  await it.start()
  await it.last().exit(2)
  expect(it.bridges).toHaveLength(1)
  await it.docket({ items: [item('q1')] })
  expect(it.last().argv.slice(1)).toEqual(['bridge'])
})

test('/clear: goodbye, then a hello under the new id', WITH, async ($, on) => {
  const it = world($, on)
  await it.start()
  await it.last().say({ type: 'welcome', protocol: 3 })
  await $.session.end({ reason: 'clear', sessionId: 's-1', resume: { id: 's-1' } })
  await it.clock.settle()
  expect(types(it.last()).at(-1)).toBe('bye')
  await it.docket({ id: 's-2' })
  await $.classic.SessionStart({ source: 'clear' })
  await it.clock.settle()
  expect(it.bridges).toHaveLength(2)
  expect(it.last().sent[0]).toMatchObject({ type: 'hello', session: 's-2' })
})

test('/clear: a docket that says shut until it has read its settings is asked again', WITH, async ($, on) => {
  const it = world($, on)
  await it.start()
  await it.last().say({ type: 'welcome', protocol: 3 })
  await $.session.end({ reason: 'clear', sessionId: 's-1', resume: { id: 's-1' } })
  await it.docket({ id: 's-2', isOpen: false })
  await $.classic.SessionStart({ source: 'clear' })
  await it.clock.settle()
  expect(it.bridges).toHaveLength(1)
  await it.docket({ isOpen: true })
  await it.clock.advance(500)
  await it.clock.settle()
  expect(it.bridges).toHaveLength(2)
  expect(it.last().sent[0]).toMatchObject({ type: 'hello', session: 's-2' })
})

test('a docket that stays shut is asked a few times only', WITH, async ($, on) => {
  const it = world($, on)
  await it.docket({ isOpen: false })
  await it.start()
  await it.clock.advance(500)
  await it.clock.advance(2_000)
  await it.clock.advance(5_000)
  await it.clock.settle()
  await it.docket({ isOpen: true })
  await it.clock.advance(60_000)
  await it.clock.settle()
  expect(it.bridges).toHaveLength(0)
  await it.turn('Done.')
  await it.clock.settle()
  expect(it.bridges).toHaveLength(1)
})

test('the end of a session says goodbye, and a bridge that does not end holds it up only briefly', WITH, async ($, on) => {
  const it = world($, on, { isDeaf: true })
  await it.start()
  await it.last().say({ type: 'welcome', protocol: 3 })
  let ended: unknown
  const ending = $.session.end({ reason: 'other', sessionId: 's-1', resume: { id: 's-1' } }).then(result => (ended = result))
  await it.clock.settle()
  expect(ended).toBeUndefined()
  expect(types(it.last()).at(-1)).toBe('bye')
  expect(it.last().isEnded).toBe(true)
  await it.clock.advance(700)
  await ending
  expect(ended).toMatchObject({ sessionId: 's-1' })
})

test('only the main conversation reports, and its result passes unchanged', WITH, async ($, on) => {
  const it = world($, on)
  await it.start()
  await it.last().say({ type: 'welcome', protocol: 3 })
  await it.turn('A subagent.', 'a1')
  expect((await it.turn('All built.')).text).toBe('All built.')
  expect(it.last().sent.filter(one => one.type === 'session.status').map(one => one.report)).toEqual([undefined, 'All built.'])
})

test('what the session is doing goes over when it changes', WITH, async ($, on) => {
  const it = world($, on)
  on('session.state', (_, e) => e as never)
  await it.start()
  await it.last().say({ type: 'welcome', protocol: 3 })
  await $.session.state({ status: 'busy' } as never)
  await $.session.state({ status: 'waiting' } as never)
  await it.clock.settle()
  expect(it.last().sent.filter(one => one.type === 'session.status').map(one => one.state)).toEqual(['idle', 'working', 'waitingOnYou'])
})

test('a refusal by policy and a missing Folio are said once', WITH, async ($, on) => {
  const it = world($, on, { refuse: 'programs are not allowed here' })
  await it.start()
  await it.clock.advance(600_000)
  await it.turn()
  expect(it.said).toHaveLength(1)
  expect(it.said[0]).toMatch(/refused to start.*programs are not allowed here/)
})

test('on a Mac the program inside Folio.app is started, in the home folder', WITH, async ($, on) => {
  const it = world($, on, { env: { HOME: '/Users/x' } })
  await it.start()
  expect(it.last().argv).toEqual(['/Applications/Folio.app/Contents/MacOS/Folio.App.Maui', 'bridge', '--no-start'])
  // On Windows the test kit writes the folder as C:\Users\x. Elsewhere it must come back as it was given.
  const cwd = LOCAL === '/Local' ? it.last().cwd : it.last().cwd?.replace(/^[A-Za-z]:/, '').replaceAll('\\', '/')
  expect(cwd).toBe('/Users/x')
})

test('no folio anywhere', { ...WITH, options: { folioPath: 'D:\\none\\folio.exe' } }, async ($, on) => {
  const it = world($, on, { hasFolio: false })
  await it.start()
  expect(it.said).toHaveLength(1)
  expect(it.said[0]).toMatch(/there is no such file/)
  expect(it.bridges).toHaveLength(0)
})

test('off for this session', WITH, async ($, on) => {
  const it = world($, on)
  await it.start()
  await it.last().say({ type: 'welcome', protocol: 3 })
  expect(await it.link('off')).toMatch(/off/)
  await it.clock.advance(600_000)
  await it.turn()
  expect(it.bridges).toHaveLength(1)
  expect(await it.link('huh')).toMatch(/folio-link connect/)
})
