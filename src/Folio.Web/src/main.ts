import { BridgeClient } from './bridge/client';
import { createBridgeTransport } from './bridge/guards';
import { PAGE_BUILD_ID } from './buildInfo';
import { PlainTextDocument, startPageHost } from './host/pageHost';
import { setRenderState } from './renderState';

/** Sequence number of the page boot. Real editor loads and renders get later seqs (M1, M2). */
const BOOT_SEQ = 0;

async function boot(): Promise<void> {
  const root = document.documentElement;
  setRenderState(root, 'pending', BOOT_SEQ);
  await document.fonts.ready;
  setRenderState(root, 'complete', BOOT_SEQ);
}

/**
 * Connects to the host when the page runs as the top window of the app origin inside WebView2.
 * Anywhere else (Playwright against a static server, a frame, another origin) there is no
 * transport and the page stays a plain page (ARCHITECTURE 6.4).
 */
async function connectHost(): Promise<void> {
  const transport = createBridgeTransport(window);
  if (transport === undefined) return;
  const client = new BridgeClient(transport, { buildId: PAGE_BUILD_ID });
  try {
    await startPageHost(client, new PlainTextDocument());
  } catch (e) {
    console.error('[bridge] handshake failed', e);
  }
}

void boot();
void connectHost();
