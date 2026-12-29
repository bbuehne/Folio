import assert from 'node:assert/strict'
import { test } from 'node:test'
import { cut, cutToCost, fitBlock, fitLine, isFullPath, wireCost, wireId } from '../hooks/lib/text.ts'
import { LineSplitter, helloOf, nameOf, parseIncoming, statusOf } from '../hooks/lib/wire.ts'
import { placesOf, whyNotOpened } from '../hooks/lib/places.ts'
import { NOW, session } from './helpers.mjs'

test('a single line loses breaks, control and bidi characters, and broken surrogates', () => {
  assert.equal(fitLine('a\r\nb\u0007c\u202Ed\uD800e\u009F', 100), 'a  b cd\uFFFDe')
  assert.equal(fitLine('\uD83D\uDE00', 100), '\uD83D\uDE00')
  assert.equal(fitLine(undefined, 100), '')
  assert.equal(fitBlock('a\r\nb\rc\td\u0000', 100), 'a\nb\nc\td')
})

test('a cut never leaves half a character', () => {
  assert.equal(cut('ab\uD83D\uDE00cd', 4), 'ab…')
  assert.equal(cut('abcd', 4), 'abcd')
  assert.equal(cut('abcd', 0), '')
})

test('the cost is what System.Text.Json writes: six bytes for most of what is not plain ASCII', () => {
  assert.equal(wireCost('ab \n\\'), 7)
  assert.equal(wireCost('é"<\''), 24)
  const text = 'é'.repeat(100)
  const short = cutToCost(text, 1000, 60)
  assert.ok(wireCost(short) <= 60 && short.length === 10)
  assert.equal(cutToCost(text, 1000, -5), '')
})

test('ids the protocol refuses get a stable stand-in', () => {
  assert.equal(wireId('q1'), 'q1')
  assert.match(wireId('q 1'), /^x-[0-9a-f]{16}$/)
  assert.equal(wireId('q 1'), wireId('q 1'))
  assert.notEqual(wireId('q 1'), wireId('q 2'))
})

test('hello carries the project folder as name and root, and leaves out a root it cannot send as it is', () => {
  assert.deepEqual(helloOf(session(), 'claude-code', 3), {
    type: 'hello',
    session: 's-1',
    name: 'bookshelf',
    cwd: 'C:\\work\\bookshelf\\api',
    client: 'claude-code',
    protocol: 3,
    root: 'C:\\work\\bookshelf',
  })
  assert.equal('root' in helloOf(session(), 'c', 2), false)
  assert.equal('root' in helloOf(session('s', null), 'c', 3), false)
  assert.equal('root' in helloOf(session('s', 'C:\\a\u202Eb'), 'c', 3), false)
  assert.equal('root' in helloOf(session('s', 'relative'), 'c', 3), false)
  assert.equal(nameOf(session('s', null)), 'api')
  assert.ok(isFullPath('/home/x') && isFullPath('\\\\server\\share') && !isFullPath('C:x'))
})

test('a report is fitted to 2000 characters', () => {
  assert.equal(statusOf('s', 'idle', 'x'.repeat(5000), NOW).report.length, 2000)
  assert.deepEqual(statusOf('s', 'idle', '', NOW), { type: 'session.status', session: 's', state: 'idle', at: '2026-12-22T09:30:00.000Z' })
})

test('lines come together from pieces, and an endless one is dropped alone', () => {
  const lines = new LineSplitter()
  assert.deepEqual(lines.push('{"a"'), [])
  assert.deepEqual(lines.push(':1}\r\n\n{"b":2}\n{'), ['{"a":1}', '{"b":2}'])
  assert.deepEqual(lines.push('x'.repeat(200_000)), [])
  assert.deepEqual(lines.push('y\nnext\n'), ['next'])
})

test('what is not a message this mod knows is null', () => {
  for (const text of [
    'x',
    '[]',
    'null',
    '{"type":"new"}',
    '{"type":"welcome","protocol":"1"}',
    '{"type":"answer","session":"s","id":"q"}',
    '{"type":"answer","session":"s","id":"q","text":" "}',
    '{"type":"answer","session":"s","id":"q","choices":[1]}',
    '{"type":"answer","session":"s","id":"q","text":"x","asCorrection":"yes"}',
  ]) {
    assert.equal(parseIncoming(text), null, text)
  }
})

test('where folio.exe is looked for', () => {
  const found = placesOf('', 'C:\\Users\\x\\AppData\\Local')
  assert.deepEqual(found.files, ['C:\\Users\\x\\AppData\\Local\\FolioApp\\current\\bin\\folio.exe'])
  assert.equal(found.command, 'folio')
  assert.deepEqual(placesOf(' D:\\f\\folio.exe ', undefined).files, ['D:\\f\\folio.exe'])
  assert.equal(placesOf('D:\\f\\folio.exe', undefined).command, null)
  assert.ok('problem' in placesOf('folio.exe', undefined))
  assert.deepEqual(placesOf('', undefined).files, [])
})

test('a home folder changes nothing on Windows', () => {
  const local = 'C:\\Users\\x\\AppData\\Local'

  for (const path of ['', 'D:\\f\\folio.exe', 'folio.exe']) {
    assert.deepEqual(placesOf(path, local, '/c/Users/x'), placesOf(path, local))
    assert.deepEqual(placesOf(path, undefined, 'C:\\Users\\x'), placesOf(path, undefined))
  }
})

test('where Folio.app is looked for on a Mac', () => {
  const inside = '/Contents/MacOS/Folio.App.Maui'
  const found = placesOf('', undefined, '/Users/x')
  assert.deepEqual(found.files, [`/Applications/Folio.app${inside}`, `/Users/x/Applications/Folio.app${inside}`])
  assert.equal(found.command, null)
  assert.equal(found.cwd, '/Users/x')
  assert.deepEqual(placesOf(' /Volumes/a b/Folio.app/ ', undefined, '/Users/x').files, [`/Volumes/a b/Folio.app${inside}`])
  assert.deepEqual(placesOf('/opt/folio', undefined, '/Users/x').files, ['/opt/folio'])

  for (const path of ['', '/opt/Folio.app', 'Folio.app']) {
    const { missing, problem } = placesOf(path, undefined, '/Users/x')
    assert.match(missing ?? problem, /Folio/)
    assert.doesNotMatch(missing ?? problem, /folio\.exe/)
  }
})

test('a refusal by policy is told from a missing program and from a system error', () => {
  assert.equal(whyNotOpened('spawn folio ENOENT'), 'notFound')
  assert.equal(whyNotOpened('spawn EACCES'), 'failed')
  assert.equal(whyNotOpened('guard: $.process.open: programs are not allowed here'), 'refused')
})
