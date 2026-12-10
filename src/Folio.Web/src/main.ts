import './editor/editor.css';
import './views/views.css';
import { BridgeClient } from './bridge/client';
import { createBridgeTransport } from './bridge/guards';
import { PAGE_BUILD_ID } from './buildInfo';
import { installKeyboardRouter } from './editor/keyboard';
import { createMonacoEditorPort } from './editor/monacoAdapter';
import { initMonaco } from './editor/monacoSetup';
import { EditorSession, type EmitFn } from './editor/session';
import { bridgeEmitter, startPageHost } from './host/pageHost';
import { setRenderState } from './renderState';
import { createViewLayout } from './views/viewLayout';

/** Sequence number of the page boot (no document yet). Each `doc.open` gets the next seq. */
const BOOT_SEQ = 0;

const root = document.documentElement;
setRenderState(root, 'pending', BOOT_SEQ);

const container = document.getElementById('app');
if (container === null) throw new Error('editor.html has no #app element.');

// Editor pane (Monaco) and the empty preview seam, laid out by the tab's view mode (ADR 0201).
const layout = createViewLayout(container);

const transport = createBridgeTransport(window);
const client = transport === undefined ? undefined : new BridgeClient(transport, { buildId: PAGE_BUILD_ID });

// Outside WebView2 (no transport) the page shows an empty editor and sends nothing (ARCHITECTURE 6.4).
const emit: EmitFn = client === undefined ? () => undefined : bridgeEmitter(client);
const monaco = initMonaco();
const session = new EditorSession(createMonacoEditorPort(monaco, layout.editorPane), {
  emit,
  onViewMode: (mode) => {
    layout.setMode(mode);
  },
  setRenderState: (state, seq) => {
    setRenderState(root, state, seq);
  },
  mark: (name) => performance.mark(name),
});

const keyboard = installKeyboardRouter(window, {
  onCommand: (commandId) => {
    emit('command.invoke', { commandId });
  },
  onZoom: (key) => {
    session.zoomBy(key);
  },
});

async function boot(): Promise<void> {
  await document.fonts.ready;
  // A doc.open that arrived meanwhile owns the render state now.
  if (session.seq === BOOT_SEQ) setRenderState(root, 'complete', BOOT_SEQ);
}

async function connectHost(): Promise<void> {
  if (client === undefined) return;
  try {
    await startPageHost(client, session, {
      onShortcuts: (shortcuts) => {
        keyboard.setShortcuts(shortcuts);
      },
    });
  } catch (e) {
    console.error('[bridge] handshake failed', e);
    return;
  }

  window.addEventListener('error', (e) => {
    const stack = e.error instanceof Error ? e.error.stack : undefined;
    emit('error.report', stack === undefined ? { message: e.message, source: 'error' } : { message: e.message, stack, source: 'error' });
  });
  window.addEventListener('unhandledrejection', (e) => {
    const reason: unknown = e.reason;
    emit('error.report', { message: reason instanceof Error ? reason.message : String(reason), source: 'unhandledRejection' });
  });
}

void boot();
void connectHost();
