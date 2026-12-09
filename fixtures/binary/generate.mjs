// Deterministic generator for fixtures/binary/sample.bin.
// PNG signature + an IHDR-like prefix, then 4 KiB of seeded pseudo-random bytes
// (contains NUL bytes), so it is clearly binary and not a valid image.
// Usage: node fixtures/binary/generate.mjs
import { writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

let seed = 0xf011c0;
const next = () => (seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0);
const body = Buffer.alloc(4096);
for (let i = 0; i < body.length; i++) body[i] = next() >>> 24;
body[10] = 0; body[11] = 0; body[100] = 0; // guarantee NULs
const header = Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0x00, 0x00, 0x00, 0x0d, 0x49, 0x48, 0x44, 0x52]);
writeFileSync(join(dirname(fileURLToPath(import.meta.url)), 'sample.bin'), Buffer.concat([header, body]));
