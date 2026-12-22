// The lines this mod really sends, kept in a file that a Folio.Core test reads with the real codec
// (FolioLinkSampleTests), and lines the codec writes, read here. FOLIO_LINK_SAMPLES=write renews the first file.
import assert from 'node:assert/strict'
import { readFileSync, writeFileSync } from 'node:fs'
import { test } from 'node:test'
import { parseIncoming } from '../hooks/lib/wire.ts'
import { MINUTE, NOW, connected, json, opened, queue, question, session, task } from './helpers.mjs'
import { Link } from '../hooks/lib/link.ts'

const linesOf = effects => effects.filter(one => one.do === 'send').map(one => one.text)

const produce = () => {
  const link = new Link('claude-code 2.1.0', true)
  const lines = []
  const take = effects => (lines.push(...linesOf(effects)), effects)
  const wide = 'é"<\u{1F600}'.repeat(20_000)
  link.docketIs('open')
  const { attempt } = opened(take(link.queueIs(queue([]), NOW)))
  const hear = message => take(link.output(attempt, json(message), NOW))
  hear({ type: 'error', code: 'invalid', message: 'root' })
  hear({ type: 'welcome', protocol: 3 })
  take(link.stateIs('busy', NOW))
  const full = question('q1', { recommend: 'Tabs', because: 'Shorter.\nReally.', isMulti: true, priority: 'high', ifUnanswered: 'blocked', blocks: 'the linter', group: 'Style', askedBy: 'reviewer' })
  const largest = question('id with spaces', { title: `\u202E${wide}`, context: `a\u0000\r\n${wide}`, because: wide, recommend: wide, options: Array.from({ length: 12 }, (_, at) => `${at}\n${wide}`) })
  take(link.queueIs(queue([full, task('t1', { check: 'I look at main.' }), question('q2', { status: 'assumed', assumption: 'Port 8080' }), question('q3', { options: Array.from({ length: 13 }, (_, at) => `o${at}`) }), largest]), NOW))
  take(link.queueIs(queue([question('q1', { context: '', options: [] }), task('t1'), question('q2'), question('q3', { status: 'assumed', assumption: 'o1' })]), NOW))
  take(link.queueIs(queue([question('q1'), task('t1', { heldAnswer: 'x', isDeferred: true }), question('q2')]), NOW))
  hear({ type: 'answer', session: 's-1', id: 'q1', choices: ['Tabs'] })
  take(link.answered(attempt, 'q1', { isAccepted: true, outcome: 'sent' }, NOW))
  hear({ type: 'answer', session: 's-1', id: 't1', text: 'done' })
  take(link.turnEnded(`Built.\n\n\tAll tests pass.\u0007 ${wide}`, NOW + 1))
  take(link.queueIs(queue([], session('s-2', null)), NOW + MINUTE))
  // A Folio that speaks protocol 1.
  lines.push(...connected([question('q5', { status: 'assumed', assumption: 'x' })], { protocol: 1 }).first.map(json))
  return lines
}

const file = new URL('./samples/to-folio.jsonl', import.meta.url)

test('the sample file holds what the mod sends', () => {
  const lines = produce()

  if (process.env.FOLIO_LINK_SAMPLES === 'write') {
    writeFileSync(file, lines.join(''))
  }

  assert.deepEqual(readFileSync(file, 'utf8').split(/\r?\n/).filter(Boolean), lines.map(one => one.trimEnd()))

  for (const one of lines) {
    assert.ok(Buffer.byteLength(one) <= 65_536)
  }

  const types = new Set(lines.map(one => JSON.parse(one).type))
  assert.deepEqual([...types].sort(), ['answer.delivered', 'answer.failed', 'bye', 'hello', 'item.add', 'item.remove', 'item.update', 'session.status'])
})

test('every line Folio writes is understood', () => {
  const lines = readFileSync(new URL('./samples/to-session.jsonl', import.meta.url), 'utf8').split(/\r?\n/).filter(Boolean)
  const heard = lines.map(parseIncoming)
  assert.equal(heard.includes(null), false)
  assert.deepEqual([...new Set(heard.map(one => one.type))].sort(), ['answer', 'error', 'waiting', 'welcome'])
  assert.deepEqual(heard.filter(one => one.type === 'answer'), [
    { type: 'answer', session: 's-1', id: 'q1', text: 'With é, "quotes"\nand a line.', choices: ['Tabs', 'Spaces'], asCorrection: false },
    { type: 'answer', session: 's-1', id: 'q2', choices: ['Tabs'], asCorrection: false },
    { type: 'answer', session: 's-1', id: 'q2', text: 'No.', choices: [], asCorrection: true },
  ])
})
