import type { PhonePage } from '@tapdeck/shared';
import type { Deck } from './model';

export interface DeviceView {
  id: string;
  name: string;
  pairedAt: string;
  lastSeenAt?: string | null;
  lastAddress?: string | null;
  connected: boolean;
  visible: boolean;
}

export interface NetworkView {
  adapterId: string;
  name: string;
  kind: string;
  address: string;
  likelyVirtual: boolean;
  selected: boolean;
}

export interface FirewallView {
  verdict: 'Allowed' | 'Blocked' | 'Unknown';
  firewallOn: boolean;
  profiles: string;
  reason: string;
  canFix: boolean;
}

export interface Status {
  pc: { name: string; localName: string; port: number };
  pairing: { url: string | null; expiresAt: string; qr: string[] };
  devices: DeviceView[];
  networks: NetworkView[];
  deckLoad: string;
  corruptCopy?: string | null;
  firewall?: FirewallView | null;
  version?: string;
}

export interface ObsView {
  available: boolean;
  url: string;
  hasPassword: boolean;
  connection: string;
  problem?: string | null;
  streaming: boolean;
  recording: boolean;
  currentScene?: string | null;
  usedByDeck: boolean;
}

export interface SettingsView {
  wifiKeepAwake: boolean;
  startWithWindows: boolean;
  deckPort: number;
  dataDir: string;
  backups: number;
  version: string;
}

export interface TemplateView {
  id: string;
  name: string;
  description: string;
  setupNote?: string | null;
  pages: PhonePage[];
}

export class ApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
    readonly errors: string[] = [],
  ) {
    super(message);
  }
}

async function call<T>(method: string, path: string, body?: unknown): Promise<T> {
  let response: Response;
  try {
    response = await fetch(path, {
      method,
      headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body),
      credentials: 'same-origin',
    });
  } catch {
    throw new ApiError('Tapdeck on this PC isn\u2019t answering. Is it still running?', 0);
  }
  if (response.status === 401) {
    throw new ApiError(
      'This editor session ended. Open the editor again from the Tapdeck tray icon.',
      401,
    );
  }
  const text = await response.text();
  const data = text ? (JSON.parse(text) as unknown) : undefined;
  if (!response.ok) {
    const errors = (data as { errors?: string[] } | undefined)?.errors ?? [];
    throw new ApiError(errors[0] ?? `Request failed (${response.status})`, response.status, errors);
  }
  return data as T;
}

export const api = {
  status: () => call<Status>('GET', '/api/status'),
  newCode: () => call<Status>('POST', '/api/pairing/refresh'),
  removeDevice: (id: string) => call<void>('DELETE', `/api/devices/${encodeURIComponent(id)}`),
  renameDevice: (id: string, name: string) =>
    call<void>('PATCH', `/api/devices/${encodeURIComponent(id)}`, { name }),
  selectNetwork: (adapterId: string | null) => call<Status>('POST', '/api/network', { adapterId }),
  allowFirewall: () => call<Status>('POST', '/api/firewall/allow'),
  deck: () => call<Deck>('GET', '/api/deck'),
  saveDeck: (deck: Deck) => call<{ errors: string[] }>('PUT', '/api/deck', deck),
  testKey: (id: string) =>
    call<{ ok: boolean; error?: string }>('POST', `/api/keys/${encodeURIComponent(id)}/test`),
  obs: () => call<ObsView>('GET', '/api/obs'),
  saveObs: (body: { url?: string; password?: string; clearPassword?: boolean }) =>
    call<ObsView>('PUT', '/api/obs', body),
  obsScenes: () => call<string[]>('GET', '/api/obs/scenes'),
  obsInputs: () => call<string[]>('GET', '/api/obs/inputs'),
  uploadImage: async (file: Blob): Promise<{ icon: string }> => {
    const response = await fetch('/api/images', {
      method: 'POST',
      body: file,
      headers: { 'Content-Type': file.type || 'application/octet-stream' },
    });
    const data = (await response.json()) as { icon?: string; errors?: string[] };
    if (!response.ok || !data.icon)
      throw new ApiError(data.errors?.[0] ?? 'Upload failed', response.status);
    return { icon: data.icon };
  },
  iconFromApp: (path: string) => call<{ icon: string }>('POST', '/api/images/from-app', { path }),
  settings: () => call<SettingsView>('GET', '/api/settings'),
  templates: () => call<TemplateView[]>('GET', '/api/templates'),
  applyTemplate: (id: string, replace: boolean) =>
    call<{ pageId?: string | null; setupNote?: string | null }>(
      'POST',
      `/api/templates/${encodeURIComponent(id)}/apply`,
      { replace },
    ),
  saveSettings: (patch: Partial<SettingsView>) =>
    call<SettingsView>('PATCH', '/api/settings', patch),
};

/** Calls back when the PC says something changed (phones, pairing, deck, OBS). Reconnects itself. */
export function onChanges(handler: (topic: string) => void): () => void {
  let socket: WebSocket | null = null;
  let stopped = false;
  let retry = 0;
  const open = () => {
    socket = new WebSocket(`ws://${location.host}/api/events`);
    socket.onmessage = (e) => {
      try {
        const m = JSON.parse(String(e.data)) as { topic?: string };
        if (m.topic) handler(m.topic);
      } catch {
        // Ignore malformed frames.
      }
    };
    socket.onopen = () => {
      retry = 0;
      handler('reconnected');
    };
    socket.onclose = () => {
      if (!stopped) window.setTimeout(open, Math.min(5000, 250 * 2 ** retry++));
    };
  };
  open();
  return () => {
    stopped = true;
    socket?.close();
  };
}
