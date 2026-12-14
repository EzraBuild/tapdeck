/** How this phone proves it is paired: a device ID and a secret key from the PC. */
export interface Credentials {
  device: string;
  key: string;
}

const STORAGE_KEY = 'tapdeck.credentials.v1';
const TOKEN = /^[A-Za-z0-9_-]{6,128}$/;

export type Fragment =
  | { kind: 'pair'; code: string }
  | { kind: 'credentials'; credentials: Credentials }
  | { kind: 'none' };

/** Reads #pair=<code> (from the QR code) or #k=<device>.<key> (from a home-screen icon or the .local move). */
export function parseFragment(hash: string): Fragment {
  const params = new URLSearchParams(hash.replace(/^#/, ''));
  const code = params.get('pair');
  if (code && TOKEN.test(code)) return { kind: 'pair', code };
  const k = params.get('k');
  if (k) {
    const [device, key, extra] = k.split('.');
    if (device && key && extra === undefined && TOKEN.test(device) && TOKEN.test(key)) {
      return { kind: 'credentials', credentials: { device, key } };
    }
  }
  return { kind: 'none' };
}

export function fragmentFor(credentials: Credentials): string {
  return `#k=${credentials.device}.${credentials.key}`;
}

export function loadCredentials(storage: Storage): Credentials | null {
  try {
    const raw = storage.getItem(STORAGE_KEY);
    if (!raw) return null;
    const value = JSON.parse(raw) as Partial<Credentials>;
    return typeof value.device === 'string' &&
      typeof value.key === 'string' &&
      TOKEN.test(value.device) &&
      TOKEN.test(value.key)
      ? { device: value.device, key: value.key }
      : null;
  } catch {
    return null;
  }
}

export function saveCredentials(storage: Storage, credentials: Credentials): void {
  try {
    storage.setItem(STORAGE_KEY, JSON.stringify(credentials));
  } catch {
    // Private mode or full storage: the URL fragment still carries the key.
  }
}

export function clearCredentials(storage: Storage): void {
  try {
    storage.removeItem(STORAGE_KEY);
  } catch {
    // Nothing stored.
  }
}

/** A readable name for this phone, shown on the PC: "iPhone · Safari". */
export function deviceName(userAgent: string): string {
  const device = /iPad/.test(userAgent)
    ? 'iPad'
    : /iPhone|iPod/.test(userAgent)
      ? 'iPhone'
      : /Android/.test(userAgent)
        ? (/;\s*([^;)]+?)\s+Build\//.exec(userAgent)?.[1] ?? 'Android phone')
        : /Macintosh/.test(userAgent)
          ? 'Mac'
          : /Windows/.test(userAgent)
            ? 'Windows PC'
            : 'Phone';
  const browser = /EdgA?\//.test(userAgent)
    ? 'Edge'
    : /SamsungBrowser/.test(userAgent)
      ? 'Samsung Internet'
      : /Firefox|FxiOS/.test(userAgent)
        ? 'Firefox'
        : /CriOS|Chrome/.test(userAgent)
          ? 'Chrome'
          : /Safari/.test(userAgent)
            ? 'Safari'
            : '';
  return browser ? `${device} · ${browser}` : device;
}

export function isIOS(nav: Navigator): boolean {
  return (
    /iPad|iPhone|iPod/.test(nav.userAgent) ||
    (nav.platform === 'MacIntel' && nav.maxTouchPoints > 1)
  );
}

export function isStandalone(): boolean {
  return (
    window.matchMedia?.('(display-mode: standalone)').matches === true ||
    (navigator as Navigator & { standalone?: boolean }).standalone === true
  );
}
