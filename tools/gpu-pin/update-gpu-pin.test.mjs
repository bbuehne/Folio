// Update-GpuPin.ps1 against a folder and a registry key of its own; the person's real choices are never touched. -Install is not run
// here: it adds a scheduled task.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

const SCRIPT = fileURLToPath(new URL('./Update-GpuPin.ps1', import.meta.url));
const CHOICE = 'SpecificAdapter=1002&13C0&7E591462;GpuPreference=1073741824;';
const skip = process.platform !== 'win32' && 'Windows only';

function machine(t, versions, choices) {
  const root = mkdtempSync(join(tmpdir(), 'folio-gpu-pin-'));
  const sub = `Software\\FolioTests\\gpu-pin-${process.pid}-${Math.random().toString(36).slice(2)}`;
  const reg = (...args) => execFileSync('reg.exe', args, { stdio: ['ignore', 'pipe', 'ignore'] }).toString();
  t.after(() => {
    rmSync(root, { recursive: true, force: true });
    reg('delete', `HKCU\\${sub}`, '/f');
  });
  for (const v of versions) {
    mkdirSync(join(root, v));
    writeFileSync(join(root, v, 'msedgewebview2.exe'), '');
  }

  const exe = (v) => join(root, v, 'msedgewebview2.exe');
  reg('add', `HKCU\\${sub}`, '/f');
  for (const [v, data] of Object.entries(choices)) reg('add', `HKCU\\${sub}`, '/v', v.includes('\\') ? v : exe(v), '/d', data, '/f');
  return {
    run: () => execFileSync('powershell.exe', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', SCRIPT, '-RuntimeRoot', root, '-PreferencesKey', `HKCU:\\${sub}`], { stdio: 'pipe' }).toString(),
    choice: (v) => reg('query', `HKCU\\${sub}`).split(/\r?\n/).find((l) => l.includes(exe(v)))?.split('REG_SZ')[1].trim(),
  };
}

test('copies the choice of the newest version that has one', { skip }, (t) => {
  const m = machine(t, ['159.0.9.72', '159.0.10.8', 'SetupMetrics'], { '159.0.9.55': 'SpecificAdapter=old;', '159.0.9.72': CHOICE });
  assert.match(m.run(), /159\.0\.10\.8 now uses/);
  assert.equal(m.choice('159.0.10.8'), CHOICE);
  assert.equal(m.choice('159.0.9.55'), 'SpecificAdapter=old;');
  assert.match(m.run(), /Nothing changed/);
});

test('never replaces a choice', { skip }, (t) => {
  const m = machine(t, ['1.0.0.2'], { '1.0.0.1': CHOICE, '1.0.0.2': 'GpuPreference=2;' });
  assert.match(m.run(), /Nothing changed/);
  assert.equal(m.choice('1.0.0.2'), 'GpuPreference=2;');
});

test('copies nothing from another program, and says that there is nothing to copy', { skip }, (t) => {
  const m = machine(t, ['1.0.0.2'], { 'C:\\Other\\1.0.0.1\\msedgewebview2.exe': CHOICE, '1.0.0.1': 'GpuPreference=1;' });
  assert.throws(() => m.run(), /nothing to copy/);
  assert.equal(m.choice('1.0.0.2'), undefined);
});
