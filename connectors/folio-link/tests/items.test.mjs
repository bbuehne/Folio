import assert from 'node:assert/strict'
import { test } from 'node:test'
import { CANNOT, DONE, buildItem, changesOf, mapAnswer } from '../hooks/lib/items.ts'
import { MAX_ITEM_COST, wireCost } from '../hooks/lib/text.ts'
import { question, task } from './helpers.mjs'

const answer = (over = {}) => ({ type: 'answer', session: 's-1', id: 'q1', choices: [], asCorrection: false, ...over })
const costOfItem = item => Object.values(item).flat().reduce((sum, one) => sum + (typeof one === 'string' ? wireCost(one) : 5), 0)

test('a question goes over as it is', () => {
  const { item, labels } = buildItem(question('q1', { recommend: 'Tabs', because: 'Shorter.', isMulti: true, priority: 'high' }), 3)
  assert.deepEqual(item, {
    kind: 'question',
    title: 'Tabs or spaces?',
    body: 'The linter needs one.',
    options: ['Tabs', 'Spaces'],
    recommend: 'Tabs',
    because: 'Shorter.',
    priority: 'high',
    multiSelect: true,
  })
  assert.equal(labels.get('Tabs'), 'Tabs')
})

test('a label changed for the wire maps back to the exact one, also in the recommendation', () => {
  const long = `${'x'.repeat(400)} end`
  const built = buildItem(question('q1', { options: ['Two\nlines', long], recommend: long }), 3)
  const [first, second] = built.item.options
  assert.equal(first, 'Two lines')
  assert.equal(second.length, 300)
  assert.equal(built.item.recommend, second)
  assert.ok(built.item.body.includes(long))
  assert.deepEqual(mapAnswer(built, answer({ choices: [first] })).answer.choices, ['Two\nlines'])
  assert.deepEqual(mapAnswer(built, answer({ choices: [second] })).answer.choices, [long])
})

test('options that cannot be told apart, are blank or too many are listed in the body, not offered', () => {
  for (const options of [['a\nb', 'a b'], ['a', '\u202E'], Array.from({ length: 13 }, (_, at) => `o${at}`)]) {
    const { item, labels } = buildItem(question('q1', { options, isMulti: true }), 3)
    assert.equal(item.options, undefined)
    assert.equal(item.multiSelect, undefined)
    assert.equal(labels.size, 0)
    assert.match(item.body, /Suggested answers:/)
    assert.match(item.body, /type your answer/)
  }

  assert.deepEqual(buildItem(question('q1', { options: ['a', 'a'] }), 3).item.options, ['a'])
})

test('nothing refuses an item: odd and missing fields are fitted', () => {
  const { item } = buildItem({ id: 'q1', kind: 'question', title: '\u0000' }, 3)
  assert.deepEqual(item, { kind: 'question', title: '(no title)', priority: 'medium' })
  assert.equal(buildItem(question('q1', { kind: 'poll' }), 3).item.kind, 'note')
})

test('the largest item in another script stays within a line, and its notes survive', () => {
  const big = 'é'.repeat(50_000)
  const { item } = buildItem(
    question('q1', { title: big, context: big, recommend: big, because: big, group: big, heldAnswer: big, blocks: big, askedBy: big, ifUnanswered: 'blocked',
      status: 'assumed', assumption: big, options: Array.from({ length: 12 }, (_, at) => `${at}${big}`) }),
    3,
  )
  assert.ok(costOfItem(item) < MAX_ITEM_COST, String(costOfItem(item)))
  assert.ok(item.body.length <= 20_000)
  assert.match(item.body, /shortened/)
  assert.match(item.body, /Claude has stopped until you answer/)
  assert.ok(buildItem(question('q1', { context: 'x '.repeat(20_000) }), 3).item.body.length <= 20_000)
})

test('an assumed question: a field at protocol 2, words at protocol 1', () => {
  const assumed = question('q1', { status: 'assumed', assumption: 'Tabs' })
  assert.equal(buildItem(assumed, 2).item.status, 'assumed')
  assert.equal(buildItem(assumed, 2).item.assumption, 'Tabs')
  const old = buildItem(assumed, 1).item
  assert.equal('status' in old || 'assumption' in old, false)
  assert.match(old.body, /assuming: Tabs/)
})

test('only what changed goes into an update', () => {
  const of = over => buildItem(question('q1', over), 3).item
  assert.equal(changesOf(of(), of()), null)
  assert.deepEqual(changesOf(of(), of({ title: 'New' })), { title: 'New' })
  assert.deepEqual(changesOf(of({ recommend: 'a', because: 'b', isMulti: true }), of({ context: '', options: [] })), {
    body: '', options: [], recommend: '', because: '', multiSelect: false,
  })
  assert.deepEqual(changesOf(of(), of({ status: 'assumed', assumption: 'x' })), { status: 'assumed', assumption: 'x' })
  assert.deepEqual(changesOf(of({ status: 'assumed', assumption: 'x' }), of()), { status: 'open' })
  assert.equal(changesOf(of({ status: 'assumed', assumption: 'x' }), of({ status: 'assumed' })), 'again')
  assert.equal(changesOf(of(), buildItem(task('q1'), 3).item), 'again')
})

test('an answer is what the person sent and nothing else', () => {
  const built = buildItem(question('q1'), 3)
  assert.deepEqual(mapAnswer(built, answer({ choices: ['Tabs'] })), { answer: { id: 'q1', choices: ['Tabs'], from: 'Folio' } })
  assert.deepEqual(mapAnswer(built, answer({ text: ' both ', asCorrection: true })), { answer: { id: 'q1', text: ' both ', from: 'Folio', asCorrection: true } })
  assert.ok('refuse' in mapAnswer(built, answer({ choices: ['tabs'] })))
})

test('a task is done only when the person chose so', () => {
  const built = buildItem(task('q1'), 3)
  assert.deepEqual(built.item.options, [DONE, CANNOT])
  assert.match(built.item.body, /1\. Open it\.\n2\. Press Merge\./)
  assert.deepEqual(mapAnswer(built, answer({ choices: [DONE] })), { finish: { id: 'q1', isDone: true, from: 'Folio' } })
  assert.deepEqual(mapAnswer(built, answer({ choices: [CANNOT], text: 'no rights' })), { finish: { id: 'q1', isDone: false, note: 'no rights', from: 'Folio' } })
  assert.ok('refuse' in mapAnswer(built, answer({ text: 'done' })))
  assert.ok('refuse' in mapAnswer(built, answer({ choices: [DONE, CANNOT] })))
})
