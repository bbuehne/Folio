// Writes picture.png: 320 x 200 pixels, a disc that fades into a transparent background. Run: node fixtures/images/generate-images.mjs
import { writeFileSync } from 'node:fs';
import { crc32, deflateSync } from 'node:zlib';

const width = 320;
const height = 200;

function chunk(type, data) {
  const body = Buffer.concat([Buffer.from(type, 'latin1'), data]);
  const out = Buffer.alloc(body.length + 8);
  out.writeUInt32BE(data.length, 0);
  body.copy(out, 4);
  out.writeUInt32BE(crc32(body), body.length + 4);
  return out;
}

const rows = Buffer.alloc((width * 4 + 1) * height);
for (let y = 0; y < height; y++) {
  for (let x = 0; x < width; x++) {
    const distance = Math.hypot(x - width / 2, y - height / 2);
    const at = y * (width * 4 + 1) + 1 + x * 4;
    rows[at] = 9;
    rows[at + 1] = 105;
    rows[at + 2] = 218;
    rows[at + 3] = Math.round(255 * Math.min(1, Math.max(0, (90 - distance) / 30)));
  }
}

const header = Buffer.alloc(13);
header.writeUInt32BE(width, 0);
header.writeUInt32BE(height, 4);
header.set([8, 6, 0, 0, 0], 8);
writeFileSync(
  new URL('picture.png', import.meta.url),
  Buffer.concat([Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]), chunk('IHDR', header), chunk('IDAT', deflateSync(rows, { level: 9 })), chunk('IEND', Buffer.alloc(0))]),
);
