import '@fontsource-variable/geist';
import '@fontsource-variable/geist-mono';
import '@tapdeck/shared/tokens.css';
import '@tapdeck/shared/key.css';
import './site.css';
import { renderKey, type KeyState } from '@tapdeck/shared';
import { DECKS, type DemoDeck, type DemoKey } from './decks';
import { sceneSvg, type Step } from './scene';

const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
const $ = <T extends HTMLElement>(id: string): T | null => document.getElementById(id) as T | null;

/* ------------------------------------------------------------------ theme */

// Dark by default, as the brand; the button flips to light and remembers it.
const root = document.documentElement;
if (localStorage.getItem('tapdeck.site.theme') === 'light') root.dataset.theme = 'light';
const themeButton = $('theme');
const syncTheme = (): void => {
  const light = root.dataset.theme === 'light';
  themeButton?.setAttribute(
    'aria-label',
    light ? 'Switch to the dark theme' : 'Switch to the light theme',
  );
  document
    .querySelector('meta[name="theme-color"]')
    ?.setAttribute('content', light ? '#fafafa' : '#050505');
};
syncTheme();
themeButton?.addEventListener('click', () => {
  if (root.dataset.theme === 'light') delete root.dataset.theme;
  else root.dataset.theme = 'light';
  localStorage.setItem('tapdeck.site.theme', root.dataset.theme ?? 'dark');
  syncTheme();
});

/* ------------------------------------------------------------------ tabs */

/** Wires a row of tab buttons: click, arrow keys, Home and End. */
function tabs(
  buttons: HTMLButtonElement[],
  onSelect: (index: number, byUser: boolean) => void,
): (i: number) => void {
  const select = (index: number, byUser = false, focus = false): void => {
    buttons.forEach((b, i) => {
      b.setAttribute('aria-selected', String(i === index));
      b.tabIndex = i === index ? 0 : -1;
    });
    if (focus) buttons[index]?.focus();
    onSelect(index, byUser);
  };
  buttons.forEach((button, i) => {
    button.setAttribute('role', 'tab');
    button.addEventListener('click', () => select(i, true));
    button.addEventListener('keydown', (e) => {
      const last = buttons.length - 1;
      const next = {
        ArrowRight: i === last ? 0 : i + 1,
        ArrowLeft: i === 0 ? last : i - 1,
        Home: 0,
        End: last,
      }[e.key];
      if (next !== undefined) {
        e.preventDefault();
        select(next, true, true);
      }
    });
  });
  return (i) => select(i);
}

/* ------------------------------------------------------------------ hero deck */

const grid = $('demo');
const log = $('log');
const states = new Map<string, Record<string, KeyState>>(
  DECKS.map((d) => [d.id, structuredClone(d.initial)]),
);
let volume = 40;
let deck: DemoDeck = DECKS[0]!;

const time = (): string => new Date().toLocaleTimeString('en-GB', { hour12: false });

function addLog(key: DemoKey, text: string): void {
  if (!log) return;
  const line = document.createElement('li');
  const stamp = document.createElement('span');
  stamp.className = 'log__time';
  stamp.textContent = time();
  const what = document.createElement('span');
  what.textContent = `press ${key.label.toLowerCase()}`;
  const arrow = document.createElement('span');
  arrow.className = 'log__arrow';
  arrow.textContent = '→';
  const result = document.createElement('span');
  result.className = 'log__result';
  result.textContent = text;
  line.append(stamp, what, arrow, result);
  log.prepend(line);
  while (log.children.length > 4) log.lastElementChild?.remove();
}

function press(key: DemoKey): void {
  const state = states.get(deck.id)!;
  const does = key.does;
  let text = '';
  switch (does.type) {
    case 'toggle': {
      const on = !state[key.id]?.on;
      state[key.id] = { on };
      text = on ? does.on : does.off;
      break;
    }
    case 'scene':
      for (const k of deck.keys) {
        if (k.does.type === 'scene' && k.does.group === does.group)
          state[k.id] = { on: k.id === key.id };
      }
      text = `OBS · scene → ${does.scene}`;
      break;
    case 'play': {
      const playing = state[key.id]?.icon === 'builtin:pause';
      state[key.id] = playing ? {} : { icon: 'builtin:pause', label: 'Pause' };
      text = playing ? 'media · paused' : 'media · playing';
      break;
    }
    case 'volume':
      volume = Math.max(0, Math.min(100, does.set ?? volume + (does.by ?? 0)));
      text = `speaker · volume ${volume}%`;
      break;
    case 'log':
      text = does.text;
      break;
  }
  addLog(key, text);
  drawDeck();
}

function drawDeck(): void {
  if (!grid) return;
  const state = states.get(deck.id)!;
  const buttons = Array.from(grid.children) as HTMLButtonElement[];
  deck.keys.forEach((key, i) => {
    const button = buttons[i];
    if (button) renderKey(button, key, state[key.id], { litBadge: key.badge });
  });
}

if (grid) {
  for (let i = 0; i < 9; i++) {
    const button = document.createElement('button');
    button.type = 'button';
    const release = (): void => button.removeAttribute('data-pressed');
    // Acts on pointerdown, like the real deck.
    button.addEventListener('pointerdown', () => {
      button.setAttribute('data-pressed', '');
      const key = deck.keys[i];
      if (key) press(key);
    });
    button.addEventListener('pointerup', release);
    button.addEventListener('pointerleave', release);
    button.addEventListener('keydown', (e) => {
      if (e.key === 'Enter' || e.key === ' ') {
        e.preventDefault();
        button.dispatchEvent(new PointerEvent('pointerdown'));
        window.setTimeout(release, 120);
      }
    });
    grid.append(button);
  }

  const tabRow = document.querySelector<HTMLElement>('.tabs--deck');
  const buttons = DECKS.map((d) => {
    const b = document.createElement('button');
    b.type = 'button';
    b.textContent = d.name;
    b.setAttribute('aria-controls', 'demo');
    tabRow?.append(b);
    return b;
  });
  const pageNum = $('demo-page-num');
  const pageName = $('demo-page-name');
  tabs(buttons, (index) => {
    deck = DECKS[index]!;
    if (pageNum) pageNum.textContent = String(index + 1).padStart(2, '0');
    if (pageName) pageName.textContent = deck.name;
    grid.setAttribute('aria-label', `${deck.name} deck`);
    drawDeck();
  })(0);
}

/* ------------------------------------------------------------------ static keys */

function findKey(ref: string): { key: DemoKey; deck: DemoDeck } | null {
  const [deckId, keyId] = ref.split(':');
  const d = DECKS.find((x) => x.id === deckId);
  const key = d?.keys.find((k) => k.id === keyId);
  return d && key ? { key, deck: d } : null;
}

/** Draws a key that is only a picture: no focus, no button semantics. */
function staticKey(el: HTMLElement, key: DemoKey, state: KeyState | undefined): void {
  renderKey(el, key, state, { litBadge: key.badge });
  el.removeAttribute('aria-pressed');
  el.removeAttribute('tabindex');
  el.setAttribute('aria-hidden', 'true');
}

document.querySelectorAll<HTMLElement>('[data-key]').forEach((el) => {
  const found = findKey(el.dataset.key ?? '');
  if (!found) return;
  const state = el.hasAttribute('data-on') ? { on: true } : found.deck.initial[found.key.id];
  // renderKey owns the element's class, so draw into a child and keep the slot's own styles.
  const face = document.createElement('div');
  el.replaceChildren(face);
  staticKey(face, found.key, state);
});

const minis = $('minis');
if (minis) {
  for (const d of DECKS) {
    const item = document.createElement('article');
    item.className = 'mini';
    const phone = document.createElement('div');
    phone.className = 'mini__phone';
    phone.setAttribute('role', 'img');
    phone.setAttribute(
      'aria-label',
      `${d.template} template: ${d.keys.map((k) => k.label).join(', ')}`,
    );
    for (const key of d.keys) {
      const cell = document.createElement('div');
      staticKey(cell, key, d.initial[key.id]);
      phone.append(cell);
    }
    const title = document.createElement('h3');
    title.textContent = d.template;
    const blurb = document.createElement('p');
    blurb.textContent = d.blurb;
    item.append(phone, title, blurb);
    minis.append(item);
  }
}

/* ------------------------------------------------------------------ how it works */

const STEPS: {
  id: Step;
  verb: string;
  what: string;
  result: string;
  hint: string;
  status: string;
}[] = [
  {
    id: 'install',
    verb: 'run',
    what: 'Tapdeck-win-Setup.exe',
    result: 'in the tray, starts with Windows. No admin.',
    hint: 'Click to install',
    status: 'tray · ready',
  },
  {
    id: 'scan',
    verb: 'scan',
    what: 'the QR code',
    result: "deck opens in the phone's browser in 0.4 s",
    hint: 'Click to scan',
    status: 'phone · paired',
  },
  {
    id: 'tap',
    verb: 'tap',
    what: 'Mic',
    result: 'every microphone muted, key turns red · 22 ms',
    hint: 'Click the phone to tap',
    status: 'mic · muted',
  },
];

const sceneButton = $('scene');
const line = $('step-line');
const hint = $('scene-hint');
const status = $('scene-status');
const count = $('step-count');
let step = 0;
let muted = true;
let typing = 0;
let userTouched = false;

function typeLine(index: number): void {
  if (!line) return;
  window.clearInterval(typing);
  const s = STEPS[index]!;
  const verb = document.createElement('span');
  verb.className = 'cmd__verb';
  const what = document.createElement('span');
  what.className = 'cmd__what';
  const rest = document.createElement('span');
  rest.className = 'cmd__rest';
  const caret = document.createElement('span');
  caret.className = 'cmd__caret';
  caret.setAttribute('aria-hidden', 'true');
  line.replaceChildren(verb, what, rest, caret);
  line.setAttribute('aria-label', `${s.verb} ${s.what}: ${s.result}`);
  const parts: [HTMLElement, string][] = [
    [verb, s.verb],
    [what, ` ${s.what}`],
    [rest, ` → ${s.result}`],
  ];
  if (reducedMotion) {
    for (const [el, text] of parts) el.textContent = text;
    return;
  }
  let part = 0;
  let char = 0;
  typing = window.setInterval(() => {
    const current = parts[part];
    if (!current) {
      window.clearInterval(typing);
      return;
    }
    current[0].textContent = current[1].slice(0, ++char);
    if (char >= current[1].length) {
      part++;
      char = 0;
    }
  }, 22);
}

function showStatus(): void {
  const s = STEPS[step]!;
  if (hint) hint.textContent = s.hint;
  if (status) status.textContent = s.id === 'tap' ? (muted ? 'mic · muted' : 'mic · on') : s.status;
  sceneButton?.setAttribute(
    'aria-label',
    s.id === 'tap'
      ? `A desk with a PC and a phone. Tap the phone to ${muted ? 'unmute' : 'mute'} the mic.`
      : `A desk with a PC and a phone. ${s.hint}.`,
  );
}

if (sceneButton) {
  sceneButton.innerHTML = sceneSvg();
  const svg = sceneButton.querySelector('svg');
  const stepButtons = (['install', 'scan', 'tap'] as const)
    .map((id) => $<HTMLButtonElement>(`step-${id}`))
    .filter((b): b is HTMLButtonElement => b !== null);
  const selectStep = tabs(stepButtons, (index, byUser) => {
    step = index;
    if (byUser) userTouched = true;
    svg?.setAttribute('data-step', STEPS[index]!.id);
    if (count) count.textContent = `0${index + 1}/03`;
    typeLine(index);
    showStatus();
  });
  svg?.setAttribute('data-muted', 'true');
  selectStep(0);

  sceneButton.addEventListener('click', () => {
    userTouched = true;
    if (STEPS[step]!.id === 'tap') {
      muted = !muted;
      svg?.setAttribute('data-muted', String(muted));
      showStatus();
    } else {
      selectStep(step + 1);
    }
  });

  // Plays through the steps once while on screen, until someone clicks.
  if (!reducedMotion && 'IntersectionObserver' in window) {
    let timer = 0;
    new IntersectionObserver(
      ([entry]) => {
        window.clearInterval(timer);
        if (!entry?.isIntersecting) return;
        timer = window.setInterval(() => {
          if (userTouched || step === STEPS.length - 1) {
            window.clearInterval(timer);
            return;
          }
          selectStep(step + 1);
        }, 4200);
      },
      { threshold: 0.5 },
    ).observe(sceneButton);
  }
}

/* ------------------------------------------------------------------ works with */

const works = $('works');
if (works && !reducedMotion) {
  // A second copy makes the strip loop without a gap. Screen readers read the first copy only.
  for (const item of Array.from(works.children)) {
    const copy = item.cloneNode(true) as HTMLElement;
    copy.setAttribute('aria-hidden', 'true');
    works.append(copy);
  }
  works.classList.add('marquee__track--moving');
}

/* ------------------------------------------------------------------ pixel rain */

document.querySelectorAll<HTMLElement>('[data-rain]').forEach((el, section) => {
  const columns = Number(el.dataset.rain) || 6;
  let seed = 11 + section * 17;
  const rand = (): number => {
    seed = (seed * 9301 + 49297) % 233280;
    return seed / 233280;
  };
  for (let i = 0; i < columns; i++) {
    const drop = document.createElement('i');
    // In the side margins, and in the hero's gap between the text and the phone (wide screens
    // only), so the rain never runs behind text.
    const mid = el.dataset.gap !== undefined && i % 3 === 2;
    const left = mid ? 52 + rand() * 8 : i % 2 === 0 ? 0.5 + rand() * 3 : 96.5 + rand() * 3;
    if (mid) drop.className = 'rain__mid';
    drop.style.left = `${left.toFixed(1)}%`;
    drop.style.setProperty('--len', `${Math.round(24 + rand() * 72)}px`);
    drop.style.setProperty('--dur', `${(7 + rand() * 9).toFixed(1)}s`);
    drop.style.setProperty('--delay', `${(-rand() * 12).toFixed(1)}s`);
    el.append(drop);
  }
});

/* ------------------------------------------------------------------ nav */

const links = Array.from(document.querySelectorAll<HTMLAnchorElement>('.nav__links a'));
if ('IntersectionObserver' in window) {
  const observer = new IntersectionObserver(
    (entries) => {
      for (const entry of entries) {
        if (!entry.isIntersecting) continue;
        for (const a of links) {
          if (a.getAttribute('href') === `#${entry.target.id}`)
            a.setAttribute('aria-current', 'true');
          else a.removeAttribute('aria-current');
        }
      }
    },
    { rootMargin: '-45% 0px -50% 0px' },
  );
  for (const a of links) {
    const target = document.querySelector(a.getAttribute('href') ?? '');
    if (target) observer.observe(target);
  }
}
