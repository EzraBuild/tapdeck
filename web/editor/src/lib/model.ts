// The full deck as the PC stores it (mirrors src/Tapdeck.Core/Model/Deck.cs, camelCase JSON).

export type ActionType =
  | 'none'
  | 'hotkey'
  | 'open'
  | 'media'
  | 'audio'
  | 'text'
  | 'script'
  | 'macro'
  | 'page'
  | 'folder'
  | 'back'
  | 'obs'
  | 'nowplaying';

export interface ActionSpec {
  type: ActionType;
  keys?: string;
  target?: string;
  args?: string;
  media?: 'playpause' | 'next' | 'previous' | 'stop';
  device?: 'mic' | 'speaker';
  op?: string;
  step?: number;
  level?: number;
  text?: string;
  command?: string;
  shell?: 'cmd' | 'powershell';
  workingDir?: string;
  timeoutSec?: number;
  steps?: MacroStep[];
  pageId?: string;
  scene?: string;
  source?: string;
  mode?: string;
}

export interface MacroStep {
  delayMs: number;
  action?: ActionSpec;
}

export interface Key {
  id: string;
  label: string;
  icon?: string | null;
  color?: string | null;
  action: ActionSpec;
}

export interface Page {
  id: string;
  name: string;
  isFolder?: boolean;
  keys: (Key | null)[];
}

export interface Deck {
  version: number;
  columns: number;
  rows: number;
  pages: Page[];
}

export const GRID_COLUMNS = [3, 4, 5] as const;
export const GRID_ROWS = [3, 4, 5, 6] as const;

/** A short random ID that passes the PC's ID rules ([A-Za-z0-9_-]{1,64}). */
export function newId(prefix = 'k'): string {
  const bytes = new Uint8Array(6);
  crypto.getRandomValues(bytes);
  return (
    prefix +
    Array.from(bytes, (b) => b.toString(36).padStart(2, '0'))
      .join('')
      .slice(0, 10)
  );
}

/** Keeps every page at exactly columns x rows slots. */
export function resize(deck: Deck, columns: number, rows: number): Deck {
  const slots = columns * rows;
  return {
    ...deck,
    columns,
    rows,
    pages: deck.pages.map((p) => {
      const keys = p.keys.slice(0, slots);
      // Keys that no longer fit move into free slots rather than disappearing.
      const overflow = p.keys.slice(slots).filter((k): k is Key => k !== null);
      while (keys.length < slots) keys.push(null);
      for (const key of overflow) {
        const free = keys.indexOf(null);
        if (free >= 0) keys[free] = key;
      }
      return { ...p, keys };
    }),
  };
}

/** How many keys a resize would drop because there's no free slot left. */
export function keysLostByResize(deck: Deck, columns: number, rows: number): number {
  const slots = columns * rows;
  return deck.pages.reduce((lost, p) => {
    const count = p.keys.filter((k) => k !== null).length;
    return lost + Math.max(0, count - slots);
  }, 0);
}

export function defaultAction(type: ActionType): ActionSpec {
  switch (type) {
    case 'hotkey':
      return { type, keys: '' };
    case 'open':
      return { type, target: '' };
    case 'media':
      return { type, media: 'playpause' };
    case 'audio':
      return { type, device: 'mic', op: 'toggle' };
    case 'text':
      return { type, text: '' };
    case 'script':
      return { type, command: '', shell: 'cmd' };
    case 'macro':
      return { type, steps: [{ delayMs: 0, action: { type: 'hotkey', keys: '' } }] };
    case 'obs':
      return { type, op: 'scene', scene: '' };
    default:
      return { type };
  }
}

export const ACTION_LABELS: Record<ActionType, string> = {
  none: 'Nothing',
  hotkey: 'Hotkey',
  open: 'Open app, file or link',
  media: 'Media key',
  audio: 'Mic or speakers',
  text: 'Type text',
  script: 'Run a command',
  macro: 'Macro',
  page: 'Go to page',
  folder: 'Open folder',
  back: 'Back',
  obs: 'OBS',
  nowplaying: 'Now playing',
};
