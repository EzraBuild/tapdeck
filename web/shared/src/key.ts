import { createIcon, iconName } from './icons';
import type { KeyState, PhoneKey } from './protocol';

/** Picks black or white ink for text on a coloured fill, by WCAG relative luminance. */
export function inkFor(hex: string | undefined): 'dark' | 'light' {
  const m = /^#([0-9a-f]{2})([0-9a-f]{2})([0-9a-f]{2})$/i.exec(hex ?? '');
  if (!m) return 'dark';
  const [r, g, b] = [m[1], m[2], m[3]].map((h) => {
    const c = parseInt(h as string, 16) / 255;
    return c <= 0.03928 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4);
  }) as [number, number, number];
  const luminance = 0.2126 * r + 0.7152 * g + 0.0722 * b;
  // Contrast with black: (L + 0.05) / 0.05. With white: 1.05 / (L + 0.05). Pick the higher.
  return (luminance + 0.05) / 0.05 >= 1.05 / (luminance + 0.05) ? 'dark' : 'light';
}

/** "image:<hash>.png" from an upload or an app icon. Only safe file names pass. */
export function imageFile(icon: string | undefined | null): string | null {
  const m = /^image:([a-f0-9]{16,64}\.png)$/.exec(icon ?? '');
  return m ? (m[1] as string) : null;
}

/** What a screen reader says for a key: its label plus its live state. */
export function describeKey(key: PhoneKey, state: KeyState | undefined): string {
  const parts = [state?.label || key.label || 'Unnamed key'];
  if (state?.sub) parts.push(state.sub);
  if (key.kind === 'folder') parts.push('folder');
  if (state?.disabled) parts.push(`unavailable${state.reason ? `: ${state.reason}` : ''}`);
  if (state?.error) parts.push(`error: ${state.error}`);
  return parts.join(', ');
}

export interface RenderOptions {
  /** Badge text when lit, such as LIVE or MUTED. */
  litBadge?: string;
}

/**
 * Draws a key into a button element, replacing its contents. Used by both the phone deck and the
 * editor preview, so a key looks the same in both places.
 */
export function renderKey(
  el: HTMLElement,
  key: PhoneKey | null,
  state?: KeyState,
  options: RenderOptions = {},
): void {
  el.className = 'td-key';
  for (const attr of [
    'data-empty',
    'data-lit',
    'data-disabled',
    'data-error',
    'data-art',
    'data-textonly',
    'data-kind',
  ]) {
    el.removeAttribute(attr);
  }
  el.replaceChildren();
  el.removeAttribute('aria-pressed');

  if (!key) {
    el.setAttribute('data-empty', '');
    el.setAttribute('aria-hidden', 'true');
    el.tabIndex = -1;
    return;
  }

  el.removeAttribute('aria-hidden');
  el.tabIndex = 0;
  el.setAttribute('data-kind', key.kind);
  const color = key.color || undefined;
  if (color) el.style.setProperty('--key-color', color);
  else el.style.removeProperty('--key-color');

  const lit = state?.on === true;
  if (lit) {
    el.setAttribute('data-lit', '');
    // No colour set: lit keys use the accent (lime), which needs dark ink.
    const fill = color ?? '#c6f24e';
    if (!color) el.style.setProperty('--key-color', 'var(--accent)');
    el.style.setProperty('--key-ink', inkFor(fill) === 'dark' ? '#0a0a0a' : '#ffffff');
  } else {
    el.style.removeProperty('--key-ink');
  }
  if (state?.on !== undefined) el.setAttribute('aria-pressed', String(lit));
  if (state?.disabled) el.setAttribute('data-disabled', '');
  if (state?.error) el.setAttribute('data-error', '');

  if (state?.image) {
    el.setAttribute('data-art', '');
    const art = document.createElement('span');
    art.className = 'td-key__art';
    art.style.backgroundImage = `url("${state.image.replace(/"/g, '%22')}")`;
    el.appendChild(art);
  }

  if (lit && options.litBadge) {
    const badge = document.createElement('span');
    badge.className = 'td-key__badge';
    badge.textContent = options.litBadge;
    el.appendChild(badge);
  }

  const iconRef = state?.icon ?? key.icon;
  const name = iconName(iconRef, lit);
  const svg = name ? createIcon(name) : null;
  const picture = imageFile(iconRef);
  if (picture && !state?.image) {
    const img = document.createElement('img');
    img.className = 'td-key__img';
    img.src = `/img/${picture}`;
    img.alt = '';
    img.draggable = false;
    el.appendChild(img);
  } else if (svg) {
    const icon = document.createElement('span');
    icon.className = 'td-key__icon';
    icon.appendChild(svg);
    el.appendChild(icon);
  } else if (!state?.image) {
    el.setAttribute('data-textonly', '');
  }

  const label = document.createElement('span');
  label.className = 'td-key__label';
  label.textContent = state?.label || key.label;
  el.appendChild(label);

  if (state?.sub) {
    const sub = document.createElement('span');
    sub.className = 'td-key__sub';
    sub.textContent = state.sub;
    el.appendChild(sub);
  }

  if (state?.disabled && state.reason) {
    const reason = document.createElement('span');
    reason.className = 'td-key__reason';
    reason.textContent = state.reason;
    el.appendChild(reason);
  }

  if (state?.error) {
    const error = document.createElement('span');
    error.className = 'td-key__error';
    error.setAttribute('role', 'status');
    error.textContent = state.error;
    el.appendChild(error);
  }

  el.setAttribute('aria-label', describeKey(key, state));
}
