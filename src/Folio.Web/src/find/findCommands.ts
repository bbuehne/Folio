/**
 * The page side of the find commands (folio-6ov, ADR 0824). The host's Find, Find Next, Find Previous and Replace arrive as
 * `editor.action` text written by `DocumentFind.ToEditorAction` (Folio.ViewModels): `<verb>:<pane>[:<query>]`, where the verb
 * is `find`, `findNext`, `findPrevious` or `replace`, the pane `editor`, `preview` or empty ("the page decides"), and the query
 * is the rest, taken as written. The page decides an empty pane from where its keyboard was last, and acts on Monaco's find
 * widget or the preview's find bar. Nothing here imports Monaco: the editor side is a small interface (editorFind.ts drives
 * the real one), so the routing is unit tested.
 */
import type { ViewMode } from '../bridge/protocol';

export type FindVerb = 'find' | 'findNext' | 'findPrevious' | 'replace';
export type FindPane = 'editor' | 'preview';

export interface FindCommand {
  readonly verb: FindVerb;
  /** Undefined: the page decides. */
  readonly pane: FindPane | undefined;
  /** Undefined: keep the bar's text or seed it from the selection. */
  readonly query: string | undefined;
}

const VERBS: ReadonlySet<string> = new Set<FindVerb>(['find', 'findNext', 'findPrevious', 'replace']);

/** Reads a find action; undefined when `action` is not one (another `editor.action`). */
export function parseFindAction(action: string): FindCommand | undefined {
  const first = action.indexOf(':');
  if (first < 0) return undefined;
  const verb = action.slice(0, first);
  if (!VERBS.has(verb)) return undefined;
  const rest = action.slice(first + 1);
  const second = rest.indexOf(':');
  const paneText = second < 0 ? rest : rest.slice(0, second);
  const query = second < 0 ? undefined : rest.slice(second + 1);
  const pane = paneText === 'editor' || paneText === 'preview' ? paneText : undefined;
  if (paneText !== '' && pane === undefined) return undefined;
  return { verb: verb as FindVerb, pane, query };
}

/**
 * The pane a command acts on: Replace always edits the source; the diff view, when open, stands in for both panes (it is the
 * editor); Raw has only the editor and Rendered only the preview; in Split the pane the host named, else the one the keyboard
 * was in last (the editor before the page has seen any).
 */
export function resolvePane(command: FindCommand, mode: ViewMode, diffOpen: boolean, lastPane: FindPane | undefined): FindPane {
  if (command.verb === 'replace' || diffOpen || mode === 'raw') return 'editor';
  if (mode === 'rendered') return 'preview';
  return command.pane ?? lastPane ?? 'editor';
}

/** What a find command drives in the editor (Monaco's find widget; editorFind.ts). */
export interface EditorFindTarget {
  find(query: string | undefined): void;
  step(forward: boolean, query: string | undefined): void;
  replace(query: string | undefined): void;
}

/** What a find command drives in the rendered view (the find bar; findBar.ts). */
export interface PreviewFindTarget {
  readonly open: boolean;
  readonly query: string;
  show(query?: string): void;
  step(forward: boolean, query?: string): void;
}

export interface FindRouterDeps {
  readonly mode: () => ViewMode;
  readonly diffOpen: () => boolean;
  readonly editor: EditorFindTarget;
  readonly preview: PreviewFindTarget;
}

/** Routes find commands and remembers which pane the keyboard was in last (`noteFocus`). */
export class FindRouter {
  readonly #deps: FindRouterDeps;
  #lastPane: FindPane | undefined;

  constructor(deps: FindRouterDeps) {
    this.#deps = deps;
  }

  /** The pane the keyboard was in last, if the page has seen one. */
  get lastPane(): FindPane | undefined {
    return this.#lastPane;
  }

  /** The keyboard went into `pane` (a focusin in the editor, the diff view, the preview or its find bar). */
  noteFocus(pane: FindPane): void {
    this.#lastPane = pane;
  }

  /** Runs `command`; returns the pane it acted on. */
  run(command: FindCommand): FindPane {
    const pane = resolvePane(command, this.#deps.mode(), this.#deps.diffOpen(), this.#lastPane);
    const { editor, preview } = this.#deps;
    if (pane === 'editor') {
      switch (command.verb) {
        case 'find':
          editor.find(command.query);
          break;
        case 'findNext':
        case 'findPrevious':
          editor.step(command.verb === 'findNext', command.query);
          break;
        case 'replace':
          // From the rendered view (the host switched the tab to Split first), the preview bar's text is the query.
          editor.replace(command.query ?? (preview.open && preview.query !== '' ? preview.query : undefined));
          break;
      }
    } else if (command.verb === 'find') {
      preview.show(command.query);
    } else {
      preview.step(command.verb !== 'findPrevious', command.query);
    }

    this.#lastPane = pane;
    return pane;
  }
}
