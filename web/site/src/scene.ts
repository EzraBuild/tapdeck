/**
 * The isometric desk in "How it works": a PC, a keyboard and an old phone on a stand, drawn with
 * hairlines. The two screens change with the step (install, scan, tap).
 */

export type Step = 'install' | 'scan' | 'tap';

const C = Math.cos(Math.PI / 6);
const S = 0.5;
type P3 = [number, number, number];

interface Box {
  x: number;
  y: number;
  z: number;
  w: number;
  d: number;
  h: number;
  cls?: string;
}

const n = (v: number): string => (Math.round(v * 100) / 100).toString();
const iso = ([x, y, z]: P3): [number, number] => [(x - y) * C, (x + y) * S - z];
const pts = (ps: P3[]): string =>
  ps
    .map((p) => {
      const [a, b] = iso(p);
      return `${n(a)},${n(b)}`;
    })
    .join(' ');

function corners(b: Box): P3[] {
  const out: P3[] = [];
  for (const x of [b.x, b.x + b.w])
    for (const y of [b.y, b.y + b.d]) for (const z of [b.z, b.z + b.h]) out.push([x, y, z]);
  return out;
}

/** The three faces you can see: top, front (facing down-left) and side (facing down-right). */
function box(b: Box): string {
  const [x0, x1, y0, y1, z0, z1] = [b.x, b.x + b.w, b.y, b.y + b.d, b.z, b.z + b.h];
  const top = pts([
    [x0, y0, z1],
    [x1, y0, z1],
    [x1, y1, z1],
    [x0, y1, z1],
  ]);
  const front = pts([
    [x0, y1, z1],
    [x1, y1, z1],
    [x1, y1, z0],
    [x0, y1, z0],
  ]);
  const side = pts([
    [x1, y0, z1],
    [x1, y1, z1],
    [x1, y1, z0],
    [x1, y0, z0],
  ]);
  return `<g class="iso ${b.cls ?? ''}"><polygon class="iso-top" points="${top}"/><polygon class="iso-front" points="${front}"/><polygon class="iso-side" points="${side}"/></g>`;
}

/** Draw on a box's front face: u runs along x, v runs down. */
function onFront(b: Box, content: string): string {
  const [ox, oy] = iso([b.x, b.y + b.d, b.z + b.h]);
  return `<g transform="matrix(${n(C)} ${n(S)} 0 1 ${n(ox)} ${n(oy)})">${content}</g>`;
}

/** Draw on a box's top: u runs along x, v along y. */
function onTop(b: Box, content: string): string {
  const [ox, oy] = iso([b.x, b.y, b.z + b.h]);
  return `<g transform="matrix(${n(C)} ${n(S)} ${n(-C)} ${n(S)} ${n(ox)} ${n(oy)})">${content}</g>`;
}

const DESK: Box = { x: 0, y: 0, z: -10, w: 280, d: 160, h: 10, cls: 'desk' };
const BASE: Box = { x: 100, y: 14, z: 0, w: 50, d: 26, h: 3 };
const NECK: Box = { x: 121, y: 22, z: 3, w: 8, d: 6, h: 44 };
const SCREEN: Box = { x: 30, y: 28, z: 46, w: 190, d: 6, h: 110 };
const KEYBOARD: Box = { x: 60, y: 80, z: 0, w: 130, d: 34, h: 4 };
const STAND: Box = { x: 234, y: 100, z: 0, w: 26, d: 22, h: 5 };
const PHONE: Box = { x: 230, y: 108, z: 5, w: 34, d: 4, h: 66, cls: 'phone' };

/** A fixed pseudo-random pattern, so the QR code looks the same on every load. */
function qr(x: number, y: number, cells: number, size: number): string {
  let seed = 7;
  const rand = (): number => {
    seed = (seed * 9301 + 49297) % 233280;
    return seed / 233280;
  };
  const finder = (cx: number, cy: number): string =>
    `<rect x="${n(x + cx * size)}" y="${n(y + cy * size)}" width="${n(size * 3)}" height="${n(size * 3)}" class="qr-finder"/><rect x="${n(x + (cx + 1) * size)}" y="${n(y + (cy + 1) * size)}" width="${n(size)}" height="${n(size)}" class="qr-dot"/>`;
  let out = finder(0, 0) + finder(cells - 3, 0) + finder(0, cells - 3);
  for (let r = 0; r < cells; r++) {
    for (let c = 0; c < cells; c++) {
      const inFinder = (r < 4 && c < 4) || (r < 4 && c >= cells - 4) || (r >= cells - 4 && c < 4);
      if (!inFinder && rand() < 0.45) {
        out += `<rect x="${n(x + c * size)}" y="${n(y + r * size)}" width="${n(size * 0.86)}" height="${n(size * 0.86)}" class="qr-dot"/>`;
      }
    }
  }
  return out;
}

function trayMark(x: number, y: number): string {
  return `<g class="tray"><rect x="${x}" y="${y}" width="2.6" height="2.6"/><rect x="${x + 3.4}" y="${y}" width="2.6" height="2.6" class="lime"/><rect x="${x}" y="${y + 3.4}" width="2.6" height="2.6"/><rect x="${x + 3.4}" y="${y + 3.4}" width="2.6" height="2.6"/></g>`;
}

function monitorScreen(): string {
  const w = SCREEN.w;
  const h = SCREEN.h;
  const taskbar = `<line x1="0" y1="${h - 11}" x2="${w}" y2="${h - 11}" class="hair"/>${trayMark(w - 16, h - 8)}`;
  const install = `<g class="scr scr-install">
    <rect x="12" y="12" width="${w - 24}" height="66" class="win"/>
    <text x="20" y="27" class="t t-strong">Tapdeck-win-Setup.exe</text>
    <rect x="20" y="36" width="120" height="5" class="bar"/>
    <rect x="20" y="36" width="120" height="5" class="bar-fill"/>
    <text x="20" y="56" class="t">Installed. No admin needed.</text>
    <text x="20" y="67" class="t t-dim">Tapdeck is in the tray.</text>
    ${taskbar}</g>`;
  const scan = `<g class="scr scr-scan">
    ${qr(16, 14, 13, 4.4)}
    <text x="84" y="24" class="t t-strong">Connect a phone</text>
    <text x="84" y="37" class="t t-dim">Scan with its camera.</text>
    <text x="84" y="47" class="t t-dim">No app to install.</text>
    <text x="84" y="66" class="t t-mono">WORKS ONCE · 9:59</text>
    ${taskbar}</g>`;
  const tap = `<g class="scr scr-tap">
    <g class="mic">
      <rect x="18" y="17" width="11" height="19" rx="5.5"/>
      <path d="M14 29 a9.5 9.5 0 0 0 19 0 M23.5 38.5 v6 M18 44.5 h11"/>
      <line x1="13" y1="16" x2="35" y2="44" class="when-muted"/>
    </g>
    <text x="42" y="31" class="t t-big when-muted">Mic muted</text>
    <text x="42" y="31" class="t t-big when-on">Mic on</text>
    <text x="42" y="43" class="t t-dim">in Zoom, Teams, Meet and Discord</text>
    <text x="18" y="66" class="t t-mono when-muted">press mic  →  every mic muted · 22 ms</text>
    <text x="18" y="66" class="t t-mono when-on">press mic  →  mics back on · 22 ms</text>
    <text x="18" y="76" class="t t-mono t-faint">press main  →  OBS scene Main</text>
    ${taskbar}</g>`;
  return `<rect x="0" y="0" width="${w}" height="${h}" class="glass"/>${install}${scan}${tap}`;
}

function phoneScreen(): string {
  const w = PHONE.w;
  const h = PHONE.h;
  let keys = '';
  for (let r = 0; r < 4; r++) {
    for (let c = 0; c < 3; c++) {
      const cls = r === 0 && c === 1 ? 'key key-mic' : r === 1 && c === 0 ? 'key key-lit' : 'key';
      keys += `<rect x="${n(3 + c * 10)}" y="${n(11 + r * 13)}" width="8" height="11" rx="1" class="${cls}"/>`;
    }
  }
  const finder = [
    'M7 20 v-4 h4',
    `M${w - 11} 16 h4 v4`,
    `M7 ${h - 22} v4 h4`,
    `M${w - 11} ${h - 18} h4 v-4`,
  ]
    .map((d) => `<path d="${d}" class="hair-strong"/>`)
    .join('');
  return `<rect x="0" y="0" width="${w}" height="${h}" rx="3" class="glass"/>
    <line x1="14" y1="3.5" x2="20" y2="3.5" class="hair"/>
    <g class="scr scr-scan">${finder}${qr(11, 25, 7, 1.7)}</g>
    <g class="scr scr-tap"><line x1="3" y1="8" x2="${w - 3}" y2="8" class="hair"/>${keys}</g>`;
}

function keyboardTop(): string {
  let keys = '';
  for (let r = 0; r < 3; r++) {
    for (let c = 0; c < 13; c++) {
      if (r === 2 && c >= 4 && c <= 8) continue;
      keys += `<rect x="${n(4 + c * 9.5)}" y="${n(3.5 + r * 9.5)}" width="8" height="8" rx="0.8" class="kb-key"/>`;
    }
  }
  keys += `<rect x="${n(4 + 4 * 9.5)}" y="${n(3.5 + 2 * 9.5)}" width="${n(4 * 9.5 + 8)}" height="8" rx="0.8" class="kb-key"/>`;
  return keys;
}

function deskLabels(): string {
  return `<text x="10" y="60" class="t label">your-pc · tapdeck in the tray</text>
    <text x="206" y="140" class="t label">old phone</text>
    <text x="64" y="132" class="t label">same wi-fi · nothing leaves it</text>`;
}

export function sceneSvg(): string {
  const all = [DESK, BASE, NECK, SCREEN, KEYBOARD, STAND, PHONE].flatMap(corners).map(iso);
  const pad = 10;
  const minX = Math.min(...all.map((p) => p[0])) - pad;
  const maxX = Math.max(...all.map((p) => p[0])) + pad;
  const minY = Math.min(...all.map((p) => p[1])) - pad;
  const maxY = Math.max(...all.map((p) => p[1])) + pad;
  return `<svg class="scene__svg" viewBox="${n(minX)} ${n(minY)} ${n(maxX - minX)} ${n(maxY - minY)}" aria-hidden="true" focusable="false">
    ${box(DESK)}
    ${onTop(DESK, deskLabels())}
    ${box(BASE)}${box(NECK)}
    ${box(SCREEN)}${onFront(SCREEN, monitorScreen())}
    ${box(KEYBOARD)}${onTop(KEYBOARD, keyboardTop())}
    ${box(STAND)}
    ${box(PHONE)}${onFront(PHONE, phoneScreen())}
  </svg>`;
}
