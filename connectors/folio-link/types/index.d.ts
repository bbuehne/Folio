// folio-link's own copy of CC-Docket's interface for other mods, version 1 (MIT, https://github.com/bbuehne/cc-docket,
// types/index.d.ts). A copy, because listing CC-Docket under `dependencies` would make it required: then it could not be turned
// off while this mod is on. CC-Docket may be absent, so every call is made in a try/catch.

export type DocketPriority = 'low' | 'medium' | 'high'
/** What Claude does without an answer: may guess, will not guess, or has stopped. */
export type DocketMode = 'assume' | 'wait' | 'blocked'

/** The session a queue belongs to. */
export type DocketSession = {
  /** The session's id, the transcript file's name: stable while it lives. */
  id: string
  /** A readable name: the last part of its working folder. */
  name: string
  /** The working folder, absolute, as the session reports it. */
  cwd: string
  /** The session's project root, absolute: where it started. */
  root: string
  /**
   * The literal git top level the session works in, absolute, or null outside
   * git: for a linked worktree, the worktree's own folder. Use `project` to
   * group sessions by project.
   */
  repoRoot: string | null
  /**
   * The project the session belongs to, by the rule shared with Eponine
   * and the other tools that group work by project: the repository's main
   * working tree (a linked worktree counts as its main repository), else the
   * nearest folder above holding `.beads`, else null. Normalized: absolute, no
   * trailing separator but a drive's, on Windows an upper-case drive letter and backslashes.
   * Compare without case on Windows and macOS.
   */
  project: string | null
}

/** One question or task, as the pane shows it. */
export type DocketItem = {
  id: string
  kind: 'question' | 'task'
  /** The question, or what the task asks for, in one line. */
  title: string
  /** The few lines Claude gave to answer it cold; '' when none. */
  context: string
  /** The suggested answers; empty for a task or a free answer. */
  options: string[]
  /** True: several options may be chosen and sent together. */
  isMulti: boolean
  /** What Claude would choose, and why. */
  recommend?: string
  because?: string
  priority: DocketPriority
  /** What Claude does meanwhile: may guess, will not guess, or has stopped. */
  ifUnanswered: DocketMode
  /** The work held up, with `wait` and `blocked`. */
  blocks?: string
  /** The group it is answered with, all together. */
  group?: string
  /** An answer given and held until its group is sent. */
  heldAnswer?: string
  /** When it was queued, in milliseconds since 1970. */
  askedAt?: number
  /** `assumed`: Claude moved on with `assumption`; it can still be answered. */
  status: 'open' | 'assumed'
  assumption?: string
  /** Set aside by the person to answer later. */
  isDeferred: boolean
  /** A task's steps, and how Claude said it would check. */
  steps?: string[]
  check?: string
  /** Set when a subagent asked, not the main conversation. */
  askedBy?: string
}

/** What `about` answers: enough to know CC-Docket is there, and how far it is open. */
export type DocketAbout = {
  /** The interface's version: 1. A caller refuses one it does not know. */
  api: number
  /** CC-Docket's own version. */
  version: string
  /** Whether the person has opened the queue to other mods. */
  isOpen: boolean
  session: DocketSession
}

/** The queue of one session, as `items` answers and `changes` streams it. */
export type DocketQueue = {
  api: number
  /** Counts up with every change this process has seen; starts over on a reload. */
  revision: number
  session: DocketSession
  /** What waits, and what Claude moved on from, in the pane's order. */
  items: DocketItem[]
}

/**
 * What became of an answer, a task's outcome, a deferral or a group's send.
 * `sent`: on its way to Claude, and gone from the queue. `held`: kept until
 * the rest of its group is answered. `deferred`, `returned`: set aside or
 * brought back. `discussing`: Claude was asked to talk it through in chat.
 * `cleared`: a question Claude moved on from, its guess kept, taken off the queue.
 */
export type DocketResult =
  | { isAccepted: true; outcome: 'sent' | 'held' | 'deferred' | 'returned' | 'discussing' | 'cleared' }
  | { isAccepted: false; reason: string }

export type Docket = {
  /** Whether CC-Docket is here, its version, and whether it is open. Always answers. */
  about: (e: Record<string, never>) => Promise<DocketAbout>
  /** The queue now. Throws while the person has not opened it. */
  items: (e: Record<string, never>) => Promise<DocketQueue>
  /** The queue now, then again at each change, until the caller stops reading. */
  changes: (e: Record<string, never>) => AsyncIterable<DocketQueue>
  /**
   * Answers a question as a press in the pane does: chosen options (labels
   * exactly as listed), text, or both. `from` names where it was answered
   * ("Notes"), and the answer says so to Claude and in the pane. A question
   * Claude moved on from (`status: 'assumed'`) is refused unless
   * `asCorrection` is true: show the person what Claude went with first.
   */
  answer: (e: { id: string; choices?: string[]; text?: string; from: string; asCorrection?: boolean }) => Promise<DocketResult>
  /** Asks Claude to talk a question or task through in chat; it stays queued. */
  discuss: (e: { id: string; from: string }) => Promise<DocketResult>
  /** Says a task is done, or that the person cannot do it, with a note. */
  finish: (e: { id: string; isDone: boolean; note?: string; from: string }) => Promise<DocketResult>
  /** Sets an item aside to answer later, or brings it back. */
  defer: (e: { id: string; isDeferred: boolean; from: string }) => Promise<DocketResult>
  /** Sends a group's answers so far, as "Send what I have" does. */
  send: (e: { group: string; from: string }) => Promise<DocketResult>
}

declare module 'claude-code' {
  interface EngineInterface {
    docket: Docket
  }
}
