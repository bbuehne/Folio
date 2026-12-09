import { setRenderState } from './renderState';

/** Sequence number of the page boot. Real editor loads and renders get later seqs (M1, M2). */
const BOOT_SEQ = 0;

async function boot(): Promise<void> {
  const root = document.documentElement;
  setRenderState(root, 'pending', BOOT_SEQ);
  await document.fonts.ready;
  setRenderState(root, 'complete', BOOT_SEQ);
}

void boot();
