/**
 * The error view for a failed bridge handshake (folio-chl). When the host answers `bridge.hello` with
 * `version_mismatch`, or does not answer within the catalogue timeout (10 s, `bridge.hello`), the editor cannot
 * work: the page shows this fixed view instead of a blank or half-working editor.
 *
 * Plain DOM and CSS only: no bridge, no Monaco, nothing interactive. Colours are system colours (`Canvas`,
 * `CanvasText`) so the view follows the OS light/dark/high-contrast choice without a theme, which the host has not
 * sent yet when the handshake fails.
 */
import { BridgeRequestError } from '../bridge/client';

export type BridgeProblem =
  | { kind: 'versionMismatch'; pageVersion: number; hostVersion: number | undefined }
  | { kind: 'noAnswer'; pageVersion: number };

/** Decides what a failed `connect()` means; `undefined` for any other failure (kept as a logged error). */
export function classifyHandshakeFailure(error: unknown, pageVersion: number): BridgeProblem | undefined {
  if (!(error instanceof BridgeRequestError)) return undefined;
  if (error.code === 'version_mismatch') {
    const host = error.details?.['hostProtocolVersion'];
    return { kind: 'versionMismatch', pageVersion, hostVersion: typeof host === 'number' && Number.isSafeInteger(host) ? host : undefined };
  }

  if (error.code === 'timeout') return { kind: 'noAnswer', pageVersion };
  return undefined;
}

export const BRIDGE_PROBLEM_TITLE = 'This part of Folio is out of date';
export const BRIDGE_PROBLEM_ACTION = 'Restart Folio. If this keeps happening, reinstall or update Folio.';

/** The one line on what happened. */
export function bridgeProblemSummary(problem: BridgeProblem): string {
  if (problem.kind === 'noAnswer') return `The editor page (bridge version ${String(problem.pageVersion)}) got no answer from Folio.`;
  const host = problem.hostVersion === undefined ? 'a different version' : `version ${String(problem.hostVersion)}`;
  return `Folio's bridge is ${host}, but the editor page uses version ${String(problem.pageVersion)}.`;
}

const STYLE = `
.folio-bridge-problem { position: fixed; inset: 0; box-sizing: border-box; padding: 32px; overflow: auto; z-index: 2147483647;
  color-scheme: light dark; background: Canvas; color: CanvasText; font: 14px/1.5 'Segoe UI', system-ui, sans-serif; }
.folio-bridge-problem h1 { margin: 0 0 12px; font-size: 20px; font-weight: 600; }
.folio-bridge-problem h1:focus { outline: 2px solid Highlight; outline-offset: 4px; }
.folio-bridge-problem p { margin: 0 0 8px; max-width: 60ch; }
`;

/** Shows the view in `doc`: hides and inerts `app` (the editor), adds a focused alert. Returns the view's root. */
export function showBridgeProblem(doc: Document, app: HTMLElement | null, problem: BridgeProblem): HTMLElement {
  if (app !== null) {
    app.hidden = true;
    app.style.display = 'none'; // #app has an author `position` rule; the attribute alone is not trusted to win
    app.setAttribute('inert', '');
  }

  const style = doc.createElement('style');
  style.textContent = STYLE;
  const root = doc.createElement('div');
  root.className = 'folio-bridge-problem';
  root.setAttribute('role', 'alert');
  root.dataset['folioBridgeProblem'] = problem.kind;
  const title = doc.createElement('h1');
  title.textContent = BRIDGE_PROBLEM_TITLE;
  title.tabIndex = -1;
  const what = doc.createElement('p');
  what.textContent = bridgeProblemSummary(problem);
  const action = doc.createElement('p');
  action.textContent = BRIDGE_PROBLEM_ACTION;
  root.append(style, title, what, action);
  doc.body.append(root);
  title.focus();
  return root;
}
