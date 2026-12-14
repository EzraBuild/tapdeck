import '@fontsource-variable/geist';
import '@fontsource-variable/geist-mono';
import '@tapdeck/shared/tokens.css';
import '@tapdeck/shared/key.css';
import './style.css';
import {
  createIcon,
  renderKey,
  type KeyState,
  type PcInfo,
  type PhoneDeck,
  type PhoneKey,
  type PhonePage,
} from '@tapdeck/shared';
import { DeckConnection, type Auth, type Status } from './connection';
import {
  clearCredentials,
  deviceName,
  fragmentFor,
  isIOS,
  isStandalone,
  loadCredentials,
  parseFragment,
  saveCredentials,
  type Credentials,
} from './credentials';
import { cellLayout, gridFor } from './layout';
import { isIpAddress, localNameWorks } from './localname';
import { KeepAwake } from './wake';

/** How long a press may take before the key shows a spinner. */
const PENDING_AFTER_MS = 400;
/** How long reconnecting may take before the "can't reach" card appears. */
const UNREACHABLE_AFTER_MS = 8000;

interface AppState {
  credentials: Credentials | null;
  status: Status | null;
  deck: PhoneDeck | null;
  states: Record<string, KeyState>;
  pc: PcInfo | null;
  /** Page IDs, top-level page first, then any open folders. */
  stack: string[];
}

const root = document.getElementById('app') as HTMLElement;
const live = document.getElementById('live') as HTMLElement;
const storage = window.localStorage;
const keepAwake = new KeepAwake();
const state: AppState = {
  credentials: null,
  status: null,
  deck: null,
  states: {},
  pc: null,
  stack: [],
};
let connection: DeckConnection | null = null;
let unreachableTimer: number | null = null;

applyTheme(storage.getItem('tapdeck.theme') ?? 'dark');
start();

function start(): void {
  const fragment = parseFragment(location.hash);
  let auth: Auth | null = null;
  if (fragment.kind === 'pair') {
    auth = { kind: 'pair', code: fragment.code, name: deviceName(navigator.userAgent) };
    clearCredentials(storage);
    history.replaceState(null, '', location.pathname);
  } else {
    const credentials =
      fragment.kind === 'credentials' ? fragment.credentials : loadCredentials(storage);
    if (credentials) {
      state.credentials = credentials;
      saveCredentials(storage, credentials);
      auth = { kind: 'hello', device: credentials.device, key: credentials.key };
      syncFragment();
    }
  }

  if (!auth) {
    showScan();
    return;
  }

  const url = `${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}/ws`;
  connection = new DeckConnection(url, auth, {
    status: onStatus,
    paired: (device, key) => {
      state.credentials = { device, key };
      saveCredentials(storage, state.credentials);
      syncFragment();
    },
    message: (message) => {
      switch (message.t) {
        case 'welcome':
          state.deck = message.deck;
          state.states = message.states;
          state.pc = message.pc;
          keepStack();
          renderDeck();
          void maybeMoveToLocalName();
          return;
        case 'deck':
          state.deck = message.deck;
          keepStack();
          renderDeck();
          return;
        case 'state':
          Object.assign(state.states, message.states);
          for (const id of Object.keys(message.states)) updateKey(id);
          return;
        case 'nav':
          if (state.deck?.pages.some((p) => p.id === message.page)) {
            state.stack = [message.page];
            renderDeck();
          }
          return;
      }
    },
  });
  renderConnecting(auth.kind === 'pair');
  connection.start();

  document.addEventListener('visibilitychange', () => {
    const visible = document.visibilityState === 'visible';
    connection?.setVisible(visible);
    if (visible) keepAwake.resume();
  });
  window.addEventListener('pageshow', () => connection?.setVisible(true));
  window.addEventListener('online', () => connection?.retryNow());
  document.addEventListener(
    'pointerdown',
    () => {
      if (storage.getItem('tapdeck.keepAwake') !== 'off') keepAwake.enable();
    },
    { capture: true, passive: true },
  );
  window.addEventListener('resize', () => layoutGrid());
}

/** iPhone home-screen apps have their own storage, so the icon's URL must carry the key. */
function syncFragment(): void {
  if (!state.credentials) return;
  const keep = isIOS(navigator) && !isStandalone();
  history.replaceState(null, '', location.pathname + (keep ? fragmentFor(state.credentials) : ''));
}

async function maybeMoveToLocalName(): Promise<void> {
  const pc = state.pc;
  if (
    !pc?.localName ||
    !state.credentials ||
    isStandalone() ||
    !isIpAddress(location.hostname) ||
    sessionStorage.getItem('tapdeck.triedLocal')
  ) {
    markSettled();
    return;
  }
  sessionStorage.setItem('tapdeck.triedLocal', '1');
  if (await localNameWorks(pc.localName, pc.port, pc.name)) {
    location.replace(`http://${pc.localName}:${pc.port}/${fragmentFor(state.credentials)}`);
    return;
  }
  markSettled();
}

/** The deck won't move itself any more. Tests wait for this before tapping. */
function markSettled(): void {
  document.documentElement.dataset.settled = '';
}

function onStatus(status: Status): void {
  const previous = state.status;
  state.status = status;
  if (unreachableTimer !== null && status.kind !== 'connecting') {
    window.clearTimeout(unreachableTimer);
    unreachableTimer = null;
  }

  switch (status.kind) {
    case 'ready':
      announce(`Connected to ${state.pc?.name ?? 'your PC'}`);
      hideOverlay();
      break;
    case 'connecting':
      if (previous?.kind === 'ready') announce('Reconnecting');
      if (unreachableTimer === null) {
        const wait = Math.max(0, UNREACHABLE_AFTER_MS - (performance.now() - status.since));
        unreachableTimer = window.setTimeout(() => {
          unreachableTimer = null;
          if (state.status?.kind === 'connecting') showUnreachable();
        }, wait);
      }
      break;
    case 'denied':
      if (status.reason === 'unknown' || status.reason === 'code-invalid') {
        clearCredentials(storage);
        state.credentials = null;
        history.replaceState(null, '', location.pathname);
      }
      showDenied(status.message, status.reason === 'version');
      break;
    case 'revoked':
      clearCredentials(storage);
      state.credentials = null;
      history.replaceState(null, '', location.pathname);
      showRevoked();
      break;
    case 'stopped':
      break;
  }
  updateStatusChip();
}

// ---------------------------------------------------------------- deck

function currentPage(): PhonePage | null {
  if (!state.deck) return null;
  const id = state.stack[state.stack.length - 1];
  return state.deck.pages.find((p) => p.id === id) ?? null;
}

function topPages(): PhonePage[] {
  return state.deck?.pages.filter((p) => !p.folder) ?? [];
}

/** After a deck change, keep showing the same page if it still exists. */
function keepStack(): void {
  const pages = state.deck?.pages ?? [];
  state.stack = state.stack.filter((id) => pages.some((p) => p.id === id));
  if (state.stack.length === 0 && pages[0]) state.stack = [topPages()[0]?.id ?? pages[0].id];
}

function renderDeck(): void {
  const page = currentPage();
  if (!state.deck || !page) return;

  const shell = el('div', 'deck');
  shell.append(renderTopBar(page), renderGridArea(page), renderPageTabs());
  root.replaceChildren(shell);
  const touch = window.matchMedia?.('(pointer: coarse)').matches === true;
  if (touch && !isStandalone() && !storage.getItem('tapdeck.homeHintDone'))
    shell.append(renderHomeHint());
  layoutGrid();
  updateStatusChip();
}

function renderTopBar(page: PhonePage): HTMLElement {
  const bar = el('header', 'topbar');
  const left = el('div', 'topbar__left');
  if (state.stack.length > 1) {
    const back = el('button', 'iconbtn');
    back.setAttribute('aria-label', 'Back');
    back.append(createIcon('back', 18) ?? '');
    back.addEventListener('click', () => {
      state.stack.pop();
      renderDeck();
    });
    left.append(back, text('span', 'topbar__title', page.name));
  } else {
    const index = topPages().findIndex((p) => p.id === page.id);
    left.append(
      text('span', 'td-label topbar__num', pad(index + 1)),
      text('span', 'topbar__title', page.name),
    );
  }

  const right = el('div', 'topbar__right');
  const chip = el('span', 'chip');
  chip.id = 'status-chip';
  const menu = el('button', 'iconbtn');
  menu.setAttribute('aria-label', 'Deck settings');
  menu.append(createIcon('settings', 18) ?? '');
  menu.addEventListener('click', openSheet);
  right.append(chip, menu);
  bar.append(left, right);
  return bar;
}

function renderGridArea(page: PhonePage): HTMLElement {
  const area = el('main', 'gridarea');
  area.setAttribute('aria-label', `${page.name} keys`);
  const grid = el('div', 'grid');
  grid.id = 'grid';
  page.keys.forEach((key) => {
    const button = document.createElement('button');
    button.type = 'button';
    if (key) button.dataset.keyId = key.id;
    renderKey(button, key, key ? state.states[key.id] : undefined, badgeFor(key));
    if (key) attachPress(button, key);
    grid.append(button);
  });
  const marks = el('div', 'marks');
  marks.id = 'marks';
  marks.setAttribute('aria-hidden', 'true');
  area.append(marks, grid);
  return area;
}

function renderPageTabs(): HTMLElement {
  const nav = el('nav', 'tabs');
  nav.setAttribute('aria-label', 'Pages');
  const pages = topPages();
  if (pages.length < 2) {
    nav.classList.add('tabs--single');
    return nav;
  }
  const current = state.stack[0];
  pages.forEach((page, i) => {
    const tab = el('button', 'tab');
    tab.append(text('span', 'tab__num', pad(i + 1)), text('span', 'tab__name', page.name));
    if (page.id === current) tab.setAttribute('aria-current', 'page');
    tab.addEventListener('click', () => {
      state.stack = [page.id];
      renderDeck();
    });
    nav.append(tab);
  });
  return nav;
}

function badgeFor(key: PhoneKey | null): { litBadge?: string } {
  if (!key) return {};
  if (key.icon === 'builtin:mic') return { litBadge: 'Muted' };
  if (key.icon === 'builtin:speaker') return { litBadge: 'Muted' };
  if (key.icon === 'builtin:live') return { litBadge: 'Live' };
  if (key.icon === 'builtin:record') return { litBadge: 'Rec' };
  return {};
}

function updateKey(id: string): void {
  const button = root.querySelector<HTMLElement>(`[data-key-id="${CSS.escape(id)}"]`);
  const key = currentPage()?.keys.find((k) => k?.id === id);
  if (button && key) {
    const pressed = button.hasAttribute('data-pressed');
    const pending = button.hasAttribute('data-pending');
    renderKey(button, key, state.states[id], badgeFor(key));
    if (pressed) button.setAttribute('data-pressed', '');
    if (pending) button.setAttribute('data-pending', '');
  }
}

function layoutGrid(): void {
  const grid = document.getElementById('grid');
  const marks = document.getElementById('marks');
  const area = grid?.parentElement;
  if (!grid || !marks || !area || !state.deck) return;
  const box = area.getBoundingClientRect();
  const size = gridFor(state.deck, window.innerWidth, window.innerHeight);
  const { cell, gap, width, height } = cellLayout(size, box.width - 24, box.height - 24);
  grid.style.gridTemplateColumns = `repeat(${size.columns}, ${cell}px)`;
  grid.style.gridTemplateRows = `repeat(${size.rows}, ${cell}px)`;
  grid.style.gap = `${gap}px`;
  grid.style.setProperty('--icon-size', `${Math.round(Math.min(40, Math.max(20, cell * 0.3)))}px`);

  // Crosshairs where the gaps between keys cross, and ticks at the outer corners.
  marks.style.width = `${width}px`;
  marks.style.height = `${height}px`;
  const crosses: HTMLElement[] = [];
  for (let c = 0; c <= size.columns; c++) {
    for (let r = 0; r <= size.rows; r++) {
      const x =
        c === 0 ? -gap / 2 : c === size.columns ? width + gap / 2 : c * (cell + gap) - gap / 2;
      const y =
        r === 0 ? -gap / 2 : r === size.rows ? height + gap / 2 : r * (cell + gap) - gap / 2;
      const cross = el('span', 'cross');
      cross.style.transform = `translate(${x}px, ${y}px)`;
      crosses.push(cross);
    }
  }
  marks.replaceChildren(...crosses);
}

// ---------------------------------------------------------------- pressing

function attachPress(button: HTMLElement, key: PhoneKey): void {
  const release = () => button.removeAttribute('data-pressed');
  button.addEventListener('pointerdown', (event) => {
    if (event.button !== 0) return;
    event.preventDefault();
    void press(button, key);
  });
  button.addEventListener('pointerup', release);
  button.addEventListener('pointercancel', release);
  button.addEventListener('pointerleave', release);
  // Keyboard and switch access: Enter and Space.
  button.addEventListener('click', (event) => {
    if (event.detail === 0) void press(button, key);
  });
  button.addEventListener('contextmenu', (event) => event.preventDefault());
}

async function press(button: HTMLElement, key: PhoneKey): Promise<void> {
  button.setAttribute('data-pressed', '');
  navigator.vibrate?.(8);

  if (state.states[key.id]?.disabled) {
    shake(button);
    announce(state.states[key.id]?.reason ?? `${key.label} isn't available right now`);
    return;
  }

  // Pages and folders change at once; the PC is told but not waited for.
  if (key.kind === 'page' || key.kind === 'folder' || key.kind === 'back') {
    void connection?.press(key.id);
    navigate(key);
    return;
  }

  const pendingTimer = window.setTimeout(
    () => button.setAttribute('data-pending', ''),
    PENDING_AFTER_MS,
  );
  const result = (await connection?.press(key.id)) ?? { ok: false, offline: true };
  window.clearTimeout(pendingTimer);
  button.removeAttribute('data-pending');
  if (!result.ok) {
    navigator.vibrate?.([30, 40, 30]);
    shake(button);
    if (result.offline) announce(`${key.label}: not connected to your PC`);
    else if (result.error) announce(`${key.label}: ${result.error}`);
  }
}

function navigate(key: PhoneKey): void {
  if (key.kind === 'back') {
    if (state.stack.length > 1) state.stack.pop();
  } else if (key.target && state.deck?.pages.some((p) => p.id === key.target)) {
    if (key.kind === 'folder') state.stack.push(key.target);
    else state.stack = [key.target];
  }
  renderDeck();
}

function shake(button: HTMLElement): void {
  button.removeAttribute('data-shake');
  void button.offsetWidth;
  button.setAttribute('data-shake', '');
  window.setTimeout(() => button.removeAttribute('data-shake'), 400);
}

// ---------------------------------------------------------------- status

function updateStatusChip(): void {
  const chip = document.getElementById('status-chip');
  if (!chip) return;
  const s = state.status;
  const name = state.pc?.name ?? 'PC';
  const kind = s?.kind === 'ready' ? 'ok' : s?.kind === 'connecting' ? 'warn' : 'bad';
  const label = s?.kind === 'ready' ? name : s?.kind === 'connecting' ? 'Reconnecting' : 'Offline';
  chip.dataset.kind = kind;
  chip.replaceChildren(el('span', 'chip__dot'), text('span', 'chip__text', label));
  root.querySelector('.deck')?.toggleAttribute('data-offline', s?.kind !== 'ready');
}

function announce(message: string): void {
  live.textContent = '';
  window.setTimeout(() => (live.textContent = message), 30);
}

// ---------------------------------------------------------------- full screens

function screen(
  label: string,
  title: [string, string],
  body: (HTMLElement | string)[],
  actions: HTMLElement[] = [],
): HTMLElement {
  const wrap = el('section', 'screen');
  const card = el('div', 'screen__card');
  const h = el('h1', 'screen__title');
  h.append(text('span', '', title[0]), ' ', text('span', 'dim', title[1]));
  card.append(text('p', 'td-label', label), h, ...body);
  if (actions.length) {
    const row = el('div', 'screen__actions');
    row.append(...actions);
    card.append(row);
  }
  wrap.append(card);
  return wrap;
}

function steps(items: string[]): HTMLElement {
  const list = el('ol', 'steps');
  items.forEach((item, i) => {
    const li = el('li', 'steps__item');
    li.append(text('span', 'steps__num', pad(i + 1)), text('span', '', item));
    list.append(li);
  });
  return list;
}

function showScan(): void {
  root.replaceChildren(
    screen(
      'Tapdeck · not paired',
      ['Scan the QR code', 'on your PC.'],
      [
        text(
          'p',
          'screen__lead',
          'This phone becomes a deck of buttons for your PC. Pair it once; it reconnects by itself after that.',
        ),
        steps([
          'On your PC, click the Tapdeck icon in the system tray.',
          'Choose "Connect a phone".',
          'Point this phone’s camera at the QR code and open the link.',
        ]),
        text(
          'p',
          'screen__note',
          'Your phone and PC need to be on the same Wi-Fi. Nothing is installed on this phone.',
        ),
      ],
    ),
  );
}

function renderConnecting(pairing: boolean): void {
  root.replaceChildren(
    screen(
      pairing ? 'Pairing' : 'Connecting',
      pairing ? ['Pairing', 'with your PC…'] : ['Connecting', 'to your PC…'],
      [spinner()],
    ),
  );
}

function showUnreachable(): void {
  const name = state.pc?.name ?? 'your PC';
  const retry = button('Try now', 'primary', () => {
    connection?.retryNow();
    hideOverlay();
  });
  showOverlay(
    screen(
      'Still trying · every 2 s',
      [`Can’t reach ${name}.`, 'Keys are paused.'],
      [
        steps([
          'Is the PC awake, with Tapdeck running in the tray?',
          `Is this phone on the same Wi-Fi as the PC? Office and café Wi-Fi often block it.`,
          'Did the PC’s address change? Scan the QR code in Tapdeck again.',
        ]),
      ],
      [retry],
    ),
  );
}

function showDenied(message: string, reload: boolean): void {
  hideOverlay();
  root.replaceChildren(
    screen(
      'Not connected',
      reload ? ['Tapdeck was updated.', 'Reload to continue.'] : ['Couldn’t pair', 'this phone.'],
      [text('p', 'screen__lead', message)],
      reload ? [button('Reload', 'primary', () => location.reload())] : [],
    ),
  );
}

function showRevoked(): void {
  hideOverlay();
  root.replaceChildren(
    screen(
      'Removed',
      ['This phone was removed', 'from the PC.'],
      [
        text(
          'p',
          'screen__lead',
          'Someone removed it in Tapdeck on the PC. To use it again, scan the QR code in Tapdeck.',
        ),
      ],
    ),
  );
}

function showOverlay(content: HTMLElement): void {
  hideOverlay();
  const overlay = el('div', 'overlay');
  overlay.id = 'overlay';
  overlay.setAttribute('role', 'alertdialog');
  overlay.setAttribute('aria-modal', 'true');
  overlay.append(content);
  document.body.append(overlay);
  overlay.querySelector<HTMLElement>('button')?.focus();
}

function hideOverlay(): void {
  document.getElementById('overlay')?.remove();
}

// ---------------------------------------------------------------- home screen hint

function renderHomeHint(): HTMLElement {
  const hint = el('aside', 'hint');
  hint.setAttribute('aria-label', 'Add to home screen');
  const how = isIOS(navigator)
    ? 'Tap Share, then “Add to Home Screen”. It opens full screen, like an app.'
    : 'Open the browser menu (⋮), then “Add to Home screen”.';
  const close = el('button', 'iconbtn hint__close');
  close.setAttribute('aria-label', 'Dismiss');
  close.append(createIcon('plus', 16) ?? '');
  close.addEventListener('click', () => {
    storage.setItem('tapdeck.homeHintDone', '1');
    hint.remove();
  });
  hint.append(text('p', 'td-label', 'Tip'), text('p', 'hint__text', how), close);
  return hint;
}

// ---------------------------------------------------------------- settings sheet

function openSheet(): void {
  const backdrop = el('div', 'sheet-backdrop');
  const sheet = el('div', 'sheet');
  sheet.setAttribute('role', 'dialog');
  sheet.setAttribute('aria-modal', 'true');
  sheet.setAttribute('aria-label', 'Deck settings');
  const close = () => {
    backdrop.remove();
    document.removeEventListener('keydown', onKey);
    (document.querySelector('[aria-label="Deck settings"].iconbtn') as HTMLElement | null)?.focus();
  };
  const onKey = (e: KeyboardEvent) => {
    if (e.key === 'Escape') close();
  };
  document.addEventListener('keydown', onKey);
  backdrop.addEventListener('click', (e) => {
    if (e.target === backdrop) close();
  });

  const head = el('div', 'sheet__head');
  head.append(text('p', 'td-label', 'Settings'), button('Done', 'ghost', close));

  // Connection test
  const result = text(
    'p',
    'sheet__result',
    'Measures 100 round trips to your PC. Takes about 5 seconds.',
  );
  const test = button('Test connection', 'secondary', async () => {
    test.setAttribute('disabled', '');
    result.textContent = 'Testing…';
    const rtts: number[] = [];
    for (let i = 0; i < 100; i++) {
      const rtt = (await connection?.measure()) ?? -1;
      if (rtt < 0) break;
      rtts.push(rtt);
      result.textContent = `Testing… ${i + 1}/100`;
      // Stay under the PC's flood limit (30 messages a second).
      await new Promise((r) => window.setTimeout(r, 40));
    }
    test.removeAttribute('disabled');
    if (rtts.length < 100) {
      result.textContent = 'The PC stopped answering. Check the connection and try again.';
      return;
    }
    rtts.sort((a, b) => a - b);
    const p50 = rtts[49] as number;
    const p95 = rtts[94] as number;
    const verdict =
      p95 < 50
        ? 'Fast. Taps feel instant.'
        : p95 < 100
          ? 'OK. Some taps may lag.'
          : 'Slow Wi-Fi. Move closer to the router, or put the PC on a cable.';
    result.textContent = `p50 ${p50.toFixed(0)} ms · p95 ${p95.toFixed(0)} ms. ${verdict}`;
  });

  // Keep awake
  const awake = toggle(
    'Keep the screen on',
    storage.getItem('tapdeck.keepAwake') !== 'off',
    (on) => {
      storage.setItem('tapdeck.keepAwake', on ? 'on' : 'off');
      if (on) keepAwake.enable();
      else keepAwake.disable();
    },
  );
  const awakeNote = text(
    'p',
    'sheet__note',
    keepAwake.native
      ? 'Uses the screen wake lock.'
      : 'Uses a silent video, because this page isn’t HTTPS. If your screen still turns off, set Auto-Lock to Never while you use Tapdeck.',
  );

  // Theme
  const themes = el('div', 'segmented');
  themes.setAttribute('role', 'radiogroup');
  themes.setAttribute('aria-label', 'Theme');
  const current = storage.getItem('tapdeck.theme') ?? 'dark';
  for (const [value, label] of [
    ['dark', 'Dark'],
    ['light', 'Light'],
    ['system', 'System'],
  ] as const) {
    const option = el('button', 'segmented__option');
    option.setAttribute('role', 'radio');
    option.setAttribute('aria-checked', String(value === current));
    option.textContent = label;
    option.addEventListener('click', () => {
      storage.setItem('tapdeck.theme', value);
      applyTheme(value);
      themes
        .querySelectorAll('[role="radio"]')
        .forEach((o) => o.setAttribute('aria-checked', String(o === option)));
    });
    themes.append(option);
  }

  const rows: HTMLElement[] = [
    section('01', 'Connection', [
      kv('PC', state.pc?.name ?? '—'),
      kv('Address', location.host),
      test,
      result,
    ]),
    section('02', 'Screen', [awake, awakeNote, themes]),
  ];

  if (document.fullscreenEnabled && !isStandalone()) {
    rows[1]?.append(
      button('Full screen', 'secondary', () => {
        void document.documentElement.requestFullscreen?.().catch(() => undefined);
        close();
      }),
    );
  }

  let armed = false;
  const forget = button('Forget this PC', 'danger', () => {
    if (!armed) {
      armed = true;
      forget.textContent = 'Tap again to forget';
      window.setTimeout(() => {
        armed = false;
        forget.textContent = 'Forget this PC';
      }, 4000);
      return;
    }
    connection?.stop();
    clearCredentials(storage);
    history.replaceState(null, '', location.pathname);
    close();
    showScan();
  });
  rows.push(
    section('03', 'This phone', [
      text(
        'p',
        'sheet__note',
        'Forgetting removes the pairing from this phone. Remove it on the PC too, in Tapdeck.',
      ),
      forget,
    ]),
  );

  sheet.append(head, ...rows);
  backdrop.append(sheet);
  document.body.append(backdrop);
  sheet.querySelector<HTMLElement>('button')?.focus();
}

function section(num: string, title: string, children: HTMLElement[]): HTMLElement {
  const s = el('section', 'sheet__section');
  const h = el('h2', 'sheet__heading');
  h.append(text('span', 'td-label', num), text('span', '', title));
  s.append(h, ...children);
  return s;
}

function kv(label: string, value: string): HTMLElement {
  const row = el('div', 'kv');
  row.append(text('span', 'td-label', label), text('span', 'kv__value', value));
  return row;
}

function toggle(label: string, on: boolean, change: (on: boolean) => void): HTMLElement {
  const wrap = el('label', 'toggle');
  const input = document.createElement('input');
  input.type = 'checkbox';
  input.checked = on;
  input.setAttribute('role', 'switch');
  input.addEventListener('change', () => change(input.checked));
  wrap.append(input, el('span', 'toggle__track'), text('span', '', label));
  return wrap;
}

// ---------------------------------------------------------------- helpers

function applyTheme(value: string): void {
  const theme = value === 'light' || value === 'system' ? value : 'dark';
  if (theme === 'dark') delete document.documentElement.dataset.theme;
  else document.documentElement.dataset.theme = theme;
  const light =
    theme === 'light' ||
    (theme === 'system' && window.matchMedia?.('(prefers-color-scheme: light)').matches === true);
  document
    .querySelector('meta[name="theme-color"]')
    ?.setAttribute('content', light ? '#fafafa' : '#050505');
}

function el<K extends keyof HTMLElementTagNameMap>(
  tag: K,
  className = '',
): HTMLElementTagNameMap[K] {
  const node = document.createElement(tag);
  if (className) node.className = className;
  return node;
}

function text<K extends keyof HTMLElementTagNameMap>(
  tag: K,
  className: string,
  value: string,
): HTMLElementTagNameMap[K] {
  const node = el(tag, className);
  node.textContent = value;
  return node;
}

function button(
  label: string,
  variant: 'primary' | 'secondary' | 'ghost' | 'danger',
  onClick: () => void,
): HTMLButtonElement {
  const b = el('button', `btn btn--${variant}`);
  b.type = 'button';
  b.textContent = label;
  b.addEventListener('click', onClick);
  return b;
}

function spinner(): HTMLElement {
  const s = el('div', 'spinner');
  s.setAttribute('role', 'progressbar');
  s.setAttribute('aria-label', 'Working');
  return s;
}

function pad(n: number): string {
  return n < 10 ? `0${n}` : String(n);
}
