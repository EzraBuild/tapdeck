import { describe, expect, it } from 'vitest';
import { parseServerMessage } from './protocol';

describe('parseServerMessage', () => {
  it('parses known messages', () => {
    expect(parseServerMessage('{"t":"ack","s":3,"ok":true}')).toEqual({ t: 'ack', s: 3, ok: true });
    expect(parseServerMessage('{"t":"revoked"}')).toEqual({ t: 'revoked' });
  });

  it('rejects junk', () => {
    expect(parseServerMessage('not json')).toBeNull();
    expect(parseServerMessage('{"t":"exec","cmd":"rm"}')).toBeNull();
    expect(parseServerMessage('[]')).toBeNull();
    expect(parseServerMessage('null')).toBeNull();
    expect(parseServerMessage(42)).toBeNull();
  });
});
