import { describe, expect, it } from 'vitest';
import {
  deviceName,
  fragmentFor,
  loadCredentials,
  parseFragment,
  saveCredentials,
} from './credentials';

describe('parseFragment', () => {
  it('reads a pairing code from the QR link', () => {
    expect(parseFragment('#pair=gywwhiVVeKfe-PVP2XWWeQ')).toEqual({
      kind: 'pair',
      code: 'gywwhiVVeKfe-PVP2XWWeQ',
    });
  });

  it('reads credentials from a home-screen link', () => {
    const credentials = { device: 'AbC123_-x', key: 'secret-KEY_0123456789' };
    expect(parseFragment(fragmentFor(credentials))).toEqual({ kind: 'credentials', credentials });
  });

  it('ignores anything malformed', () => {
    expect(parseFragment('')).toEqual({ kind: 'none' });
    expect(parseFragment('#pair=<script>')).toEqual({ kind: 'none' });
    expect(parseFragment('#k=a.b.c')).toEqual({ kind: 'none' });
    expect(parseFragment('#k=onlyone')).toEqual({ kind: 'none' });
  });
});

describe('credential storage', () => {
  it('round-trips and rejects junk', () => {
    const store = new Map<string, string>();
    const storage = {
      getItem: (k: string) => store.get(k) ?? null,
      setItem: (k: string, v: string) => void store.set(k, v),
      removeItem: (k: string) => void store.delete(k),
    } as unknown as Storage;
    expect(loadCredentials(storage)).toBeNull();
    saveCredentials(storage, { device: 'device01', key: 'key0123456' });
    expect(loadCredentials(storage)).toEqual({ device: 'device01', key: 'key0123456' });
    store.set('tapdeck.credentials.v1', '{"device":1}');
    expect(loadCredentials(storage)).toBeNull();
  });
});

describe('deviceName', () => {
  it('names common phones', () => {
    expect(
      deviceName(
        'Mozilla/5.0 (iPhone; CPU iPhone OS 15_8 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/15.6 Mobile/15E148 Safari/604.1',
      ),
    ).toBe('iPhone · Safari');
    expect(
      deviceName(
        'Mozilla/5.0 (Linux; Android 9; SM-G960F Build/PPR1.180610.011) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Mobile Safari/537.36',
      ),
    ).toBe('SM-G960F · Chrome');
    expect(
      deviceName(
        'Mozilla/5.0 (Linux; Android 14; K) AppleWebKit/537.36 Chrome/131 Mobile Safari/537.36',
      ),
    ).toBe('Android phone · Chrome');
  });
});
