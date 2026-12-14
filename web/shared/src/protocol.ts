// Mirrors src/Tapdeck.Core/Protocol/Messages.cs. See docs/PROTOCOL.md.

export type KeyKind = 'action' | 'page' | 'folder' | 'back';

export interface PhoneKey {
  id: string;
  label: string;
  icon?: string;
  color?: string;
  kind: KeyKind;
  target?: string;
}

export interface PhonePage {
  id: string;
  name: string;
  folder: boolean;
  keys: (PhoneKey | null)[];
}

export interface PhoneDeck {
  columns: number;
  rows: number;
  pages: PhonePage[];
}

export interface KeyState {
  on?: boolean;
  disabled?: boolean;
  reason?: string;
  label?: string;
  sub?: string;
  image?: string;
  icon?: string;
  error?: string;
}

export interface PcInfo {
  name: string;
  localName?: string;
  port: number;
}

export type DeniedReason =
  'code-invalid' | 'code-expired' | 'too-many' | 'rate-limited' | 'version' | 'unknown';

export type ServerMessage =
  | {
      t: 'welcome';
      v: number;
      device: string;
      deck: PhoneDeck;
      states: Record<string, KeyState>;
      pc: PcInfo;
    }
  | { t: 'paired'; device: string; key: string }
  | { t: 'denied'; reason: DeniedReason; message: string }
  | { t: 'ack'; s: number; ok: boolean; error?: string }
  | { t: 'pong'; s: number }
  | { t: 'deck'; deck: PhoneDeck }
  | { t: 'state'; states: Record<string, KeyState> }
  | { t: 'revoked' }
  | { t: 'nav'; page: string };

export type PhoneMessage =
  | { t: 'pair'; v: number; code: string; name: string }
  | { t: 'hello'; v: number; device: string; key: string }
  | { t: 'press'; k: string; s: number }
  | { t: 'ping'; s: number }
  | { t: 'visible'; on: boolean };

const SERVER_TYPES = new Set([
  'welcome',
  'paired',
  'denied',
  'ack',
  'pong',
  'deck',
  'state',
  'revoked',
  'nav',
]);

/** Parses a frame from the PC. Returns null for anything that isn't a known message. */
export function parseServerMessage(data: unknown): ServerMessage | null {
  if (typeof data !== 'string') return null;
  try {
    const value: unknown = JSON.parse(data);
    if (typeof value !== 'object' || value === null) return null;
    const t = (value as { t?: unknown }).t;
    return typeof t === 'string' && SERVER_TYPES.has(t) ? (value as ServerMessage) : null;
  } catch {
    return null;
  }
}
