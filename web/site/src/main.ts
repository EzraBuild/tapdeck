import '@fontsource-variable/geist';
import '@fontsource-variable/geist-mono';
import '@tapdeck/shared/tokens.css';
import '@tapdeck/shared/key.css';
import './site.css';
import { renderKey, type KeyState, type PhoneKey } from '@tapdeck/shared';

// The hero deck uses Tapdeck's own key renderer, so it is the real deck, not a picture of one.
const keys: PhoneKey[] = [
  { id: 'live', label: 'Go live', icon: 'builtin:live', color: '#e5484d', kind: 'action' },
  { id: 'mic', label: 'Mic', icon: 'builtin:mic', color: '#e5484d', kind: 'action' },
  { id: 'np', label: 'Now playing', icon: 'builtin:music', kind: 'action' },
  { id: 'main', label: 'Main', icon: 'builtin:scene', kind: 'action' },
  { id: 'brb', label: 'BRB', icon: 'builtin:coffee', kind: 'action' },
  { id: 'end', label: 'Ending', icon: 'builtin:door', kind: 'action' },
  { id: 'rec', label: 'Record', icon: 'builtin:record', color: '#e5484d', kind: 'action' },
  { id: 'cam', label: 'Camera', icon: 'builtin:camera', kind: 'folder', target: 'cam' },
  { id: 'shot', label: 'Screenshot', icon: 'builtin:image', kind: 'action' },
];
const badges: Record<string, string> = { live: 'Live', mic: 'Muted', rec: 'Rec' };
const state: Record<string, KeyState> = {
  main: { on: true },
  np: { label: 'Night Drive', sub: 'Tapdeck Demo' },
};
const scenes = ['main', 'brb', 'end'];

const grid = document.getElementById('demo');
if (grid) {
  for (const key of keys) {
    const button = document.createElement('button');
    button.type = 'button';
    const draw = () => renderKey(button, key, state[key.id], { litBadge: badges[key.id] });
    draw();
    button.addEventListener('pointerdown', () => {
      button.setAttribute('data-pressed', '');
      if (scenes.includes(key.id)) {
        for (const s of scenes) state[s] = { on: s === key.id };
        redrawAll();
      } else if (['live', 'mic', 'rec'].includes(key.id)) {
        state[key.id] = { on: !state[key.id]?.on };
        draw();
      }
    });
    const release = () => button.removeAttribute('data-pressed');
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
}

function redrawAll(): void {
  grid?.querySelectorAll('button').forEach((button, i) => {
    const key = keys[i];
    if (key) renderKey(button, key, state[key.id], { litBadge: badges[key.id] });
  });
}

// Theme: dark by default, as the brand; the button flips to light and remembers it.
const root = document.documentElement;
const saved = localStorage.getItem('tapdeck.site.theme');
if (saved === 'light') root.dataset.theme = 'light';
const toggle = document.getElementById('theme');
const label = () =>
  toggle?.setAttribute(
    'aria-label',
    root.dataset.theme === 'light' ? 'Switch to the dark theme' : 'Switch to the light theme',
  );
label();
toggle?.addEventListener('click', () => {
  if (root.dataset.theme === 'light') delete root.dataset.theme;
  else root.dataset.theme = 'light';
  localStorage.setItem('tapdeck.site.theme', root.dataset.theme ?? 'dark');
  label();
});
