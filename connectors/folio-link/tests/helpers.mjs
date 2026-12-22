// What the Node tests share: docket items, and a Link whose effects are easy to read.
import { Link } from '../hooks/lib/link.ts'

export const NOW = Date.UTC(2026, 11, 22, 9, 30)
export const MINUTE = 60_000

export const session = (id = 's-1', project = 'C:\\work\\bookshelf') => ({
  id,
  name: 'api',
  cwd: 'C:\\work\\bookshelf\\api',
  root: 'C:\\work\\bookshelf\\api',
  repoRoot: project,
  project,
})

export const question = (id, over = {}) => ({
  id,
  kind: 'question',
  title: 'Tabs or spaces?',
  context: 'The linter needs one.',
  options: ['Tabs', 'Spaces'],
  isMulti: false,
  priority: 'medium',
  ifUnanswered: 'assume',
  status: 'open',
  isDeferred: false,
  ...over,
})

export const task = (id, over = {}) =>
  question(id, { kind: 'task', title: 'Merge pull request 42', context: '', options: [], steps: ['Open it.', 'Press Merge.'], ...over })

export const queue = (items, of = session()) => ({ api: 1, revision: 1, session: of, items })

export const json = message => `${JSON.stringify(message)}\n`
export const sent = effects => effects.filter(one => one.do === 'send').map(one => JSON.parse(one.text))
export const kinds = effects => effects.map(one => one.do).filter(one => one !== 'status' && one !== 'debug')
export const opened = effects => effects.find(one => one.do === 'open')

/** A link that is connected at `protocol` and shows `items`. */
export const connected = (items = [], { protocol = 3, startsFolio = true } = {}) => {
  const link = new Link('claude-code 2.1.0', startsFolio)
  link.docketIs('open')
  const { attempt } = opened(link.queueIs(queue(items), NOW))
  const first = link.output(attempt, json({ type: 'welcome', protocol }), NOW)

  return { link, attempt, first: sent(first), hear: message => link.output(attempt, json(message), NOW) }
}
