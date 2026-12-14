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

describe('imageFile', () => {
  it('accepts only hashed png names', async () => {
    const { imageFile } = await import('./key');
    expect(imageFile('image:3b8d8494ad3b44ec165aa1ec2e8cf77c.png')).toBe(
      '3b8d8494ad3b44ec165aa1ec2e8cf77c.png',
    );
    expect(imageFile('image:../../secret.png')).toBeNull();
    expect(imageFile('image:x.svg')).toBeNull();
    expect(imageFile('builtin:mic')).toBeNull();
  });
});
