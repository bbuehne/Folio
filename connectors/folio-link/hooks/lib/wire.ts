// The messages other than items, and reading what `folio bridge` writes. No engine access: tested with plain Node.
import type { DocketSession } from '../../types/index.d.ts'
import { LIMITS, asText, fitBlock, fitLine, isFullPath, wireId } from './text.ts'

/** The newest protocol this mod speaks (SessionBridgeProtocol.Version), and the one without `root` it falls back to. */
export const PROTOCOL = 3
export const PROTOCOL_WITHOUT_ROOT = 2

export type Incoming =
  | { type: 'welcome'; protocol: number }
  | { type: 'waiting'; reason: string; message: string }
  | { type: 'answer'; session: string; id: string; text?: string; choices: string[]; asCorrection: boolean }
  | { type: 'error'; code: string; message: string; id?: string }

export type SessionStateWord = 'working' | 'waitingOnYou' | 'idle'

export const line = (message: object): string => `${JSON.stringify(message)}\n`

const lastPart = (path: string): string => path.split(/[\\/]/).filter(Boolean).pop() ?? ''

/** What the session is called in Folio: its project's folder; a worktree's own folder name says little. */
export const nameOf = (session: DocketSession): string =>
  fitLine(lastPart(asText(session.project)), LIMITS.name) ||
  fitLine(session.name, LIMITS.name) ||
  fitLine(lastPart(asText(session.cwd)), LIMITS.name) ||
  'Claude session'

/** The project root as `hello.root` takes it, or undefined: a path that would have to be changed is not a path any more. */
const rootOf = (session: DocketSession): string | undefined => {
  const root = asText(session.project)

  return isFullPath(root) && fitLine(root, LIMITS.root) === root ? root : undefined
}

export const helloOf = (session: DocketSession, client: string, protocol: number): object => {
  const root = protocol >= PROTOCOL ? rootOf(session) : undefined

  return {
    type: 'hello',
    session: wireId(session.id),
    name: nameOf(session),
    cwd: fitLine(session.cwd, LIMITS.cwd) || '(unknown)',
    client: fitLine(client, LIMITS.client) || 'claude-code',
    protocol,
    ...(root === undefined ? {} : { root }),
  }
}

export const byeOf = (session: string): object => ({ type: 'bye', session })

export const statusOf = (session: string, state: SessionStateWord, report: string, now: number): object => {
  const fitted = fitBlock(report, LIMITS.report)

  return {
    type: 'session.status',
    session,
    state,
    ...(fitted === '' ? {} : { report: fitted }),
    at: new Date(now).toISOString(),
  }
}

export const deliveredOf = (session: string, id: string): object => ({ type: 'answer.delivered', id, session })

export const failedOf = (session: string, id: string, reason: string): object => ({
  type: 'answer.failed',
  id,
  reason: fitLine(reason, LIMITS.reason) || 'The session did not take the answer.',
  session,
})

/** One line from the bridge, or null when it is not a message this mod knows. */
export const parseIncoming = (text: string): Incoming | null => {
  let raw: unknown

  try {
    raw = JSON.parse(text)
  } catch {
    return null
  }

  if (typeof raw !== 'object' || raw === null || Array.isArray(raw)) {
    return null
  }

  const e = raw as Record<string, unknown>

  switch (e.type) {
    case 'welcome':
      return typeof e.protocol === 'number' && Number.isInteger(e.protocol) && e.protocol >= 1 ? { type: 'welcome', protocol: e.protocol } : null
    case 'waiting':
      return { type: 'waiting', reason: fitLine(e.reason, 64), message: fitLine(e.message, LIMITS.note) }
    case 'error':
      return {
        type: 'error',
        code: fitLine(e.code, 64),
        message: fitLine(e.message, LIMITS.note),
        ...(typeof e.id === 'string' ? { id: e.id } : {}),
      }
    case 'answer': {
      const choices = e.choices ?? []

      // Anything odd about an answer refuses the whole of it: half an answer is not what the person sent.
      if (
        typeof e.session !== 'string' ||
        typeof e.id !== 'string' ||
        !(e.text === undefined || typeof e.text === 'string') ||
        !Array.isArray(choices) ||
        !choices.every(one => typeof one === 'string') ||
        !(e.asCorrection === undefined || e.asCorrection === true)
      ) {
        return null
      }

      const isBlank = (e.text ?? '').trim() === ''

      if (isBlank && choices.length === 0) {
        return null
      }

      return {
        type: 'answer',
        session: e.session,
        id: e.id,
        ...(isBlank ? {} : { text: e.text as string }),
        choices: choices as string[],
        asCorrection: e.asCorrection === true,
      }
    }
    default:
      return null
  }
}

/** The most text kept while waiting for a line's end: twice the protocol's longest line. */
const MAX_PENDING = 128 * 1024

/** Puts a child's output, which arrives in pieces of any size, back into lines. */
export class LineSplitter {
  private rest = ''
  private isSkipping = false

  push(piece: string): string[] {
    const parts = (this.rest + piece).split('\n')
    this.rest = parts.pop() ?? ''

    if (this.isSkipping && parts.length > 0) {
      parts.shift()
      this.isSkipping = false
    }

    if (this.rest.length > MAX_PENDING) {
      this.isSkipping = true
    }

    if (this.isSkipping) {
      this.rest = ''
    }

    return parts.map(one => one.replace(/\r$/, '')).filter(one => one.trim() !== '')
  }
}
