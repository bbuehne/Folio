// Deterministic generator for markdown fixture assets.
// Usage: node fixtures/markdown/generate-assets.mjs
// Writes: images/sample.png (64x64 gradient RGB PNG), long-document.md (~4000 lines, LF).
import { writeFileSync, mkdirSync } from 'node:fs';
import { deflateSync } from 'node:zlib';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));

// ---- PNG -------------------------------------------------------------
const crcTable = new Int32Array(256).map((_, n) => {
  let c = n;
  for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
  return c;
});
const crc32 = (buf) => {
  let c = -1;
  for (const b of buf) c = crcTable[(c ^ b) & 0xff] ^ (c >>> 8);
  return (c ^ -1) >>> 0;
};
const chunk = (type, data) => {
  const len = Buffer.alloc(4); len.writeUInt32BE(data.length);
  const td = Buffer.concat([Buffer.from(type, 'ascii'), data]);
  const crc = Buffer.alloc(4); crc.writeUInt32BE(crc32(td));
  return Buffer.concat([len, td, crc]);
};
const W = 64, H = 64;
const raw = Buffer.alloc((W * 3 + 1) * H);
for (let y = 0; y < H; y++) {
  raw[y * (W * 3 + 1)] = 0; // filter none
  for (let x = 0; x < W; x++) {
    const o = y * (W * 3 + 1) + 1 + x * 3;
    const checker = ((x >> 3) + (y >> 3)) & 1;
    raw[o] = Math.round((x / (W - 1)) * 255);
    raw[o + 1] = Math.round((y / (H - 1)) * 255);
    raw[o + 2] = checker ? 200 : 80;
  }
}
const ihdr = Buffer.alloc(13);
ihdr.writeUInt32BE(W, 0); ihdr.writeUInt32BE(H, 4);
ihdr[8] = 8; ihdr[9] = 2; ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;
const png = Buffer.concat([
  Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
  chunk('IHDR', ihdr),
  chunk('IDAT', deflateSync(raw, { level: 9 })),
  chunk('IEND', Buffer.alloc(0)),
]);
mkdirSync(join(here, 'images'), { recursive: true });
writeFileSync(join(here, 'images', 'sample.png'), png);

// ---- Long document ---------------------------------------------------
let seed = 12345;
const rnd = () => (seed = (Math.imul(seed, 1103515245) + 12345) & 0x7fffffff) / 0x7fffffff;
const words = 'alpha beta gamma delta epsilon zeta eta theta iota kappa lambda mu nu xi omicron pi rho sigma tau upsilon phi chi psi omega render scroll anchor outline heading paragraph sync preview editor monaco viewport'.split(' ');
const sentence = () => {
  const n = 8 + Math.floor(rnd() * 10);
  const w = Array.from({ length: n }, () => words[Math.floor(rnd() * words.length)]);
  w[0] = w[0][0].toUpperCase() + w[0].slice(1);
  return w.join(' ') + '.';
};
const lines = ['# Long document', '', 'Generated deterministically by `generate-assets.mjs` for scroll-sync testing.', ''];
let section = 0;
while (lines.length < 4000) {
  section++;
  lines.push(`## Section ${section}`, '');
  lines.push(`Marker line: SECTION-${String(section).padStart(4, '0')}-START`, '');
  for (let sub = 1; sub <= 3; sub++) {
    lines.push(`### Section ${section}.${sub}`, '');
    lines.push(sentence() + ' ' + sentence() + ' ' + sentence(), '');
    if (sub === 1) lines.push(`- ${sentence()}`, `- ${sentence()}`, `- ${sentence()}`, '');
    if (sub === 2) lines.push('| Key | Value |', '|---|---:|', `| s${section} | ${Math.floor(rnd() * 1000)} |`, `| t${section} | ${Math.floor(rnd() * 1000)} |`, '');
    if (sub === 3) lines.push('```js', `const section = ${section};`, `console.log('section', section);`, '```', '');
  }
}
lines.push('Marker line: END-OF-LONG-DOCUMENT', '');
writeFileSync(join(here, 'long-document.md'), lines.join('\n'));
