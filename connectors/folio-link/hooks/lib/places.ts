// Where Folio's command is: the one place that knows the platform. A macOS port adds its app bundle here (ADR 0842, 0867).
import { isFullPath } from './text.ts'

export type Places = {
  /** Files to look for, in order. */
  files: string[]
  /** A command to run by name where none of them exists, or null. */
  command: string | null
  /** The folder the bridge runs in: never the project's, which it would lock on Windows and which may hold a program named folio. */
  cwd: string | undefined
  /** What to say when nothing was found. */
  missing: string
}

export const placesOf = (configured: string, localAppData: string | undefined): Places | { problem: string } => {
  const path = configured.trim()
  const cwd = localAppData !== undefined && isFullPath(localAppData) ? localAppData : undefined

  if (path !== '') {
    return isFullPath(path) ?
        { files: [path], command: null, cwd, missing: `The folioPath option names ${path}, and there is no such file.` }
      : { problem: `The folioPath option needs the full path of folio.exe, not "${path}".` }
  }

  return {
    files: cwd === undefined ? [] : [`${cwd}\\FolioApp\\current\\bin\\folio.exe`],
    command: 'folio',
    cwd,
    missing: 'Folio was not found. Install Folio, or give the full path of folio.exe in the folioPath option.',
  }
}

/** Why the bridge could not be started, read from the engine's words: it has no codes for it. */
export const whyNotOpened = (message: string): 'notFound' | 'failed' | 'refused' => {
  if (/ENOENT|no such file|not found|cannot find/i.test(message)) {
    return 'notFound'
  }

  // The system's own errors carry a code; what remains is a hook's or a policy's refusal, which carries its reason.
  return /\bE[A-Z]{3,}\b|errno|\bspawn\b/.test(message) ? 'failed' : 'refused'
}
