import assert from 'node:assert/strict'
import { test } from 'node:test'
import { Link } from '../hooks/lib/link.ts'
import { MINUTE, NOW, connected, json, kinds, opened, queue, question, sent, session, task } from './helpers.mjs'

const fresh = (items = [], startsFolio = true) => {
  const link = new Link('claude-code', startsFolio)
  link.docketIs('open')

  return { link, open: opened(link.queueIs(queue(items), NOW)) }
}

test('nothing is opened while the docket is absent, shut or unknown to this mod', () => {
  const link = new Link('c', true)

  for (const [state, words] of [['absent', /not here/], ['shut', /\/docket mods on/], ['unsupported', /too new/]]) {
    assert.deepEqual(kinds(link.docketIs(state)), [])
    assert.deepEqual(kinds(link.turnEnded('x', NOW)), [])
    assert.deepEqual(kinds(link.connectAsked(NOW)), [])
    assert.match(link.status, words)
  }

  link.docketIs('open')
  assert.equal(opened(link.queueIs(queue([]), NOW)).mode, 'running')
})

test('a queue is added, changed and taken back', () => {
  const { link, first } = connected([question('q1'), task('t1')])
  assert.deepEqual(first.map(one => [one.type, one.id ?? one.state]), [['item.add', 'q1'], ['item.add', 't1'], ['session.status', 'waitingOnYou']])
  assert.deepEqual(sent(link.queueIs(queue([question('q1', { priority: 'high' })]), NOW)), [
    { type: 'item.remove', session: 's-1', id: 't1', reason: 'no longer waiting in the session' },
    { type: 'item.update', session: 's-1', id: 'q1', priority: 'high' },
  ])
  assert.deepEqual(sent(link.queueIs(queue([question('q1', { priority: 'high' })]), NOW)), [])
})

test('protocol 1 gets no field and no message it does not know', () => {
  const { first } = connected([question('q1', { status: 'assumed', assumption: 'Tabs' })], { protocol: 1 })
  assert.deepEqual(first.map(one => one.type), ['item.add'])
  assert.equal('status' in first[0], false)
})

test('the hello falls back to protocol 2 once, then gives up without retry', () => {
  const { link, open } = fresh()
  const refuse = json({ type: 'error', code: 'invalid', message: 'unknown field root' })
  const [second] = sent(link.output(open.attempt, refuse, NOW))
  assert.equal(second.protocol, 2)
  assert.equal('root' in second, false)
  assert.deepEqual(kinds(link.output(open.attempt, refuse, NOW)), ['close', 'say'])
  assert.deepEqual(kinds(link.turnEnded('', NOW + 10 * MINUTE)), [])
  // A welcome that lay behind it changes nothing.
  assert.deepEqual(link.output(open.attempt, json({ type: 'welcome', protocol: 2 }), NOW), [])
})

test('answers: accepted, refused, repeated, unknown, of another session', () => {
  const { link, attempt, hear } = connected([question('q1'), question('q2')])
  const choose = (id, of = 's-1') => hear({ type: 'answer', session: of, id, choices: ['Tabs'] })
  assert.deepEqual(choose('q1').filter(one => one.do === 'answer'), [{ do: 'answer', attempt, id: 'q1', call: { id: 'q1', choices: ['Tabs'], from: 'Folio' } }])
  assert.deepEqual(kinds(choose('q1')), [], 'a second answer while the first is on its way')
  // The docket's queue moves on before its result is here: Folio keeps the item until it knows.
  assert.deepEqual(sent(link.queueIs(queue([question('q2')]), NOW)), [])
  assert.deepEqual(sent(link.answered(attempt, 'q1', { isAccepted: true, outcome: 'sent' }, NOW)).map(one => [one.type, one.id]), [['answer.delivered', 'q1'], ['item.remove', 'q1']])
  assert.deepEqual(sent(choose('q1')).map(one => one.type), ['answer.failed'])
  assert.deepEqual(sent(choose('nope')).map(one => one.type), ['answer.failed'])
  assert.deepEqual(kinds(choose('q2', 's-2')), ['send'])
  choose('q2')
  assert.deepEqual(sent(link.answered(attempt, 'q2', { isAccepted: false, reason: 'No\nway.' }, NOW)), [{ type: 'answer.failed', id: 'q2', reason: 'No way.', session: 's-1' }])
  assert.equal(choose('q2').filter(one => one.do === 'answer').length, 1, 'it can be answered again')
})

test('an answer held for its group stays shown, and comes back when the docket lets go of it', () => {
  const grouped = over => question('q1', { group: 'Release', ...over })
  const { link, attempt, hear } = connected([grouped()])
  hear({ type: 'answer', session: 's-1', id: 'q1', choices: ['Tabs'] })
  assert.deepEqual(sent(link.answered(attempt, 'q1', { isAccepted: true, outcome: 'held' }, NOW)).map(one => one.type), ['answer.delivered'])
  const [update] = sent(link.queueIs(queue([grouped({ heldAnswer: 'Tabs' })]), NOW))
  assert.match(update.body, /Already answered: Tabs\. It goes to Claude once the rest of the group "Release" is answered\./)
  assert.deepEqual(sent(link.queueIs(queue([grouped()]), NOW)).map(one => one.type).slice(0, 2), ['item.remove', 'item.add'])
})

test('Folio is started only for a waiting item, once, and never when switched off', () => {
  const none = fresh()
  assert.equal(none.open.mode, 'running')
  assert.deepEqual(kinds(none.link.exited(none.open.attempt, 3, NOW)), [])
  const start = opened(none.link.queueIs(queue([question('q1')]), NOW + 1))
  assert.equal(start.mode, 'start')
  assert.deepEqual(kinds(none.link.exited(start.attempt, 3, NOW)), [])
  assert.equal(opened(none.link.queueIs(queue([question('q1'), question('q2')]), NOW + 2 * MINUTE)).mode, 'running')

  const waiting = fresh([question('q1')])
  assert.equal(opened(waiting.link.exited(waiting.open.attempt, 3, NOW)).mode, 'start')
  const assumed = fresh([question('q1', { status: 'assumed' }), question('q2', { isDeferred: true })])
  assert.equal(opened(assumed.link.exited(assumed.open.attempt, 3, NOW)), undefined)
  const off = fresh([question('q1')], false)
  assert.equal(opened(off.link.exited(off.open.attempt, 3, NOW)), undefined)
  assert.equal(opened(off.link.connectAsked(NOW)).mode, 'running')
})

test('a lost Folio is looked for at natural moments, at most once a minute, and never started', () => {
  const { link, attempt } = connected([question('q1')])
  assert.deepEqual(kinds(link.exited(attempt, 3, NOW)), [])
  assert.match(link.status, /lost/)
  assert.deepEqual(kinds(link.turnEnded('', NOW + 1000)), [])
  const again = opened(link.turnEnded('', NOW + MINUTE))
  assert.equal(again.mode, 'running')
  assert.equal(opened(link.exited(again.attempt, 3, NOW + MINUTE)), undefined)
  assert.deepEqual(kinds(link.queueIs(queue([question('q1'), question('q2')]), NOW + MINUTE + 5)), [])
  const third = opened(link.queueIs(queue([question('q2'), question('q3')]), NOW + 2 * MINUTE))
  assert.equal(third.mode, 'running')
  // What the first connection showed and is gone since is taken back.
  const lines = sent(link.output(third.attempt, json({ type: 'welcome', protocol: 3 }), NOW))
  assert.deepEqual(lines.slice(0, 3).map(one => [one.type, one.id]), [['item.remove', 'q1'], ['item.add', 'q2'], ['item.add', 'q3']])
  assert.equal(opened(link.exited(third.attempt, 3, NOW)), undefined)
  assert.equal(opened(link.connectAsked(NOW)).mode, 'start', 'the person may start it')
})

test('an older folio.exe refuses --no-start: as if none ran', () => {
  const idle = fresh()
  assert.deepEqual(kinds(idle.link.exited(idle.open.attempt, 2, NOW)), [])
  assert.deepEqual(kinds(idle.link.turnEnded('', NOW + 5 * MINUTE)), [], 'asking again would fail again')
  assert.equal(opened(idle.link.queueIs(queue([question('q1')]), NOW + 6 * MINUTE)).mode, 'start')
})

test('a bridge unknown to a very old folio.exe stops the mod', () => {
  const { link, open } = fresh([question('q1')])
  const start = opened(link.exited(open.attempt, 2, NOW))
  assert.deepEqual(kinds(link.exited(start.attempt, 2, NOW)), ['say'])
  assert.match(link.describe(), /Update Folio/)
})

test('a refusal is final until the person says connect', () => {
  for (const [code, error] of [[4, 'connectorOff'], [3, 'connectorOff'], [4, 'sessionInUse']]) {
    const { link, attempt, hear } = connected([question('q1')])
    hear({ type: 'error', code: error, message: 'Not now.' })
    assert.deepEqual(kinds(link.exited(attempt, code, NOW)), ['say'])
    assert.deepEqual(kinds(link.turnEnded('', NOW + 9 * MINUTE)), [])
    assert.deepEqual(kinds(link.queueIs(queue([question('q9')]), NOW + 9 * MINUTE)), [])
    assert.match(link.describe(), /Not now\./)
    assert.ok(opened(link.connectAsked(NOW)))
  }
})

test('waiting for permission is said once, and the welcome follows on the same bridge', () => {
  const { link, open } = fresh([question('q1')])
  const said = link.output(open.attempt, json({ type: 'waiting', reason: 'permission', message: 'Allow it in Folio.' }), NOW)
  assert.match(said.find(one => one.do === 'say').text, /Allow it in Folio\./)
  assert.match(link.status, /permission/)
  assert.equal(sent(link.output(open.attempt, json({ type: 'welcome', protocol: 3 }), NOW))[0].type, 'item.add')
})

test('a process that was refused, missing or broken is said and not tried again', () => {
  for (const why of ['refused', 'notFound', 'failed']) {
    const { link, open } = fresh([question('q1')])
    assert.deepEqual(kinds(link.openFailed(open.attempt, why, 'because')), ['say'])
    assert.deepEqual(kinds(link.turnEnded('', NOW + 9 * MINUTE)), [])
  }
})

test('off says goodbye and stays off; shutting the docket takes everything back', () => {
  const one = connected([question('q1')])
  assert.deepEqual(sent(one.link.offAsked()), [{ type: 'bye', session: 's-1' }])
  assert.deepEqual(kinds(one.link.queueIs(queue([question('q2')]), NOW + 9 * MINUTE)), [])
  const two = connected([question('q1')])
  assert.deepEqual(kinds(two.link.docketIs('shut')), ['send', 'close'])
  assert.deepEqual(kinds(two.link.exited(two.attempt, 0, NOW)), [])
  two.link.docketIs('open')
  assert.ok(opened(two.link.queueIs(queue([]), NOW)), 'opened again')
})

test('connect before the queue is here waits for it', () => {
  const link = new Link('c', true)
  link.docketIs('open')
  assert.deepEqual(kinds(link.connectAsked(NOW)), [])
  assert.equal(opened(link.queueIs(queue([]), NOW)).mode, 'start')
})

test('/clear: goodbye, the old queue ignored, a hello under the new id', () => {
  const { link } = connected([question('q1')])
  assert.deepEqual(kinds(link.sessionEnded()), ['send', 'close'])
  link.docketIs('open')
  assert.deepEqual(kinds(link.queueIs(queue([question('q1')]), NOW)), [])
  const effects = link.queueIs(queue([], session('s-2')), NOW)
  assert.equal(opened(effects).mode, 'running')
  assert.equal(sent(effects)[0].session, 's-2')
})

test('a queue under another id without a session end does the same', () => {
  const { link } = connected([question('q1')])
  assert.deepEqual(kinds(link.queueIs(queue([], session('s-2')), NOW)), ['send', 'close', 'open', 'send'])
})

test('status goes out on change only, and an idle session with a question waits on the person', () => {
  const { link } = connected([])
  assert.deepEqual(sent(link.stateIs('busy', NOW)).map(one => one.state), ['working'])
  assert.deepEqual(sent(link.stateIs('busy', NOW)), [])
  const [done] = sent(link.turnEnded('All built.', NOW))
  assert.deepEqual([done.state, done.report], ['working', 'All built.'])
  assert.deepEqual(sent(link.stateIs('idle', NOW)).map(one => one.state), ['idle'])
  assert.deepEqual(sent(link.queueIs(queue([question('q1')]), NOW)).map(one => one.state ?? one.type), ['item.add', 'waitingOnYou'])
})

test('Folio gets the first 200 items of a longer queue', () => {
  const { link, first } = connected(Array.from({ length: 205 }, (_, at) => question(`q${at}`)))
  assert.equal(first.filter(one => one.type === 'item.add').length, 200)
  assert.match(link.describe(), /5 more are in CC-Docket only/)
})
