// Draws the Tapdeck app icons (2x2 keys, one lit) as PNGs without any image library.
// Usage: node scripts/make-icons.mjs
import { writeFileSync, mkdirSync } from 'node:fs';
import { deflateSync } from 'node:zlib';

const BG = [5, 5, 5];
const KEY = [245, 245, 245];
const LIT = [198, 242, 78];

function crc32(buf) {
  let c = ~0;
  for (const b of buf) {
    c ^= b;
    for (let k = 0; k < 8; k++) c = (c >>> 1) ^ (0xedb88320 & -(c & 1));
  }
  return ~c >>> 0;
}

function chunk(type, data) {
  const len = Buffer.alloc(4);
  len.writeUInt32BE(data.length);
  const td = Buffer.concat([Buffer.from(type), data]);
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(td));
  return Buffer.concat([len, td, crc]);
}

function png(size, { transparent = false, pad: padRatio = 0.2 } = {}) {
  const pad = size * padRatio; // 0.2 is the safe zone for maskable icons
  const gap = size * 0.06;
  const cell = (size - 2 * pad - gap) / 2;
  const radius = cell * 0.12;
  const rows = [];
  for (let y = 0; y < size; y++) {
    const channels = transparent ? 4 : 3;
    const row = Buffer.alloc(1 + size * channels);
    for (let x = 0; x < size; x++) {
      let color = transparent ? [0, 0, 0, 0] : BG;
      for (let i = 0; i < 4; i++) {
        const cx = pad + (i % 2) * (cell + gap);
        const cy = pad + Math.floor(i / 2) * (cell + gap);
        const dx = Math.max(cx + radius - (x + 0.5), 0, x + 0.5 - (cx + cell - radius));
        const dy = Math.max(cy + radius - (y + 0.5), 0, y + 0.5 - (cy + cell - radius));
        if (
          x + 0.5 >= cx &&
          x + 0.5 <= cx + cell &&
          y + 0.5 >= cy &&
          y + 0.5 <= cy + cell &&
          dx * dx + dy * dy <= radius * radius
        ) {
          color = i === 1 ? LIT : KEY;
          if (transparent) color = [...color, 255];
        }
      }
      row.set(color, 1 + x * channels);
    }
    rows.push(row);
  }
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(size, 0);
  ihdr.writeUInt32BE(size, 4);
  ihdr[8] = 8; // bit depth
  ihdr[9] = transparent ? 6 : 2; // RGBA or RGB
  return Buffer.concat([
    Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]),
    chunk('IHDR', ihdr),
    chunk('IDAT', deflateSync(Buffer.concat(rows))),
    chunk('IEND', Buffer.alloc(0)),
  ]);
}

/** An .ico with PNG-compressed images (Windows Vista and later read these). */
function ico(sizes) {
  const images = sizes.map((size) => png(size, { transparent: true, pad: 0.06 }));
  const header = Buffer.alloc(6 + 16 * sizes.length);
  header.writeUInt16LE(0, 0);
  header.writeUInt16LE(1, 2); // icon
  header.writeUInt16LE(sizes.length, 4);
  let offset = header.length;
  sizes.forEach((size, i) => {
    const entry = 6 + 16 * i;
    header[entry] = size >= 256 ? 0 : size;
    header[entry + 1] = size >= 256 ? 0 : size;
    header.writeUInt16LE(1, entry + 4); // planes
    header.writeUInt16LE(32, entry + 6); // bits per pixel
    header.writeUInt32LE(images[i].length, entry + 8);
    header.writeUInt32LE(offset, entry + 12);
    offset += images[i].length;
  });
  return Buffer.concat([header, ...images]);
}

const out = new URL('../web/deck/public/icons/', import.meta.url);
mkdirSync(out, { recursive: true });
for (const [name, size] of [
  ['apple-touch-icon.png', 180],
  ['icon-192.png', 192],
  ['icon-512.png', 512],
]) {
  writeFileSync(new URL(name, out), png(size));
  console.log(name, size);
}

writeFileSync(
  new URL('../src/Tapdeck.App/tapdeck.ico', import.meta.url),
  ico([16, 24, 32, 48, 64, 128, 256]),
);
console.log('tapdeck.ico', '16-256');
