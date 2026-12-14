import { beforeEach, describe, expect, it } from 'vitest';
import {
  BACKOFF_MS,
  DeckConnection,
  PING_DEAD_MS,
  PING_EVERY_MS,
  type Clock,
  type SocketLike,
  type Status,
} from './connection';

class FakeClock implements Clock {
  t = 0;
  private timers = new Map<number, { at: number; fn: () => void }>();
  private next = 1;
  now = () => this.t;
  setTimeout = (fn: () => void, ms: number) => {
    const id = this.next++;
    this.timers.set(id, { at: this.t + ms, fn });
    return id;
  };
  clearTimeout = (id: number) => {
    this.timers.delete(id);
  };
  advance(ms: number) {
    const end = this.t + ms;
    for (;;) {
      const due = [...this.timers.entries()]
        .filter(([, v]) => v.at <= end)
        .sort((a, b) => a[1].at - b[1].at)[0];
      if (!due) break;
      this.timers.delete(due[0]);
      this.t = due[1].at;
      due[1].fn();
    }
    this.t = end;
  }
}

class FakeSocket implements SocketLike {
  readyState = 0;
  sent: Record<string, unknown>[] = [];
  onopen: ((ev: Event) => void) | null = null;
  onclose: ((ev: CloseEvent) => void) | null = null;
  onerror: ((ev: Event) => void) | null = null;
  onmessage: ((ev: MessageEvent) => void) | null = null;
  open() {
    this.readyState = 1;
    this.onopen?.(new Event('open'));
  }
  receive(message: object) {
    this.onmessage?.({ data: JSON.stringify(message) } as MessageEvent);
  }
  send(data: string) {
    this.sent.push(JSON.parse(data) as Record<string, unknown>);
  }
  close() {
    if (this.readyState === 3) return;
    this.readyState = 3;
    this.onclose?.({} as CloseEvent);
  }
  last(type: string) {
    return [...this.sent].reverse().find((m) => m.t === type);
  }
}

const welcome = {
  t: 'welcome',
  v: 1,
  device: 'dev1',
  deck: { columns: 3, rows: 4, pages: [] },
  states: {},
  pc: { name: 'PC', port: 47800 },
};

describe('DeckConnection', () => {
  let clock: FakeClock;
  let sockets: FakeSocket[];
  let statuses: Status[];
  let paired: [string, string][];
  let conn: DeckConnection;

  const make = (auth: ConstructorParameters<typeof DeckConnection>[1]) =>
    new DeckConnection(
      'ws://pc/ws',
      auth,
      {
        status: (s) => statuses.push(s),
        message: () => {},
        paired: (d, k) => paired.push([d, k]),
      },
      () => {
        const s = new FakeSocket();
        sockets.push(s);
        return s;
      },
      clock,
    );

  const socket = () => sockets[sockets.length - 1] as FakeSocket;

  beforeEach(() => {
    clock = new FakeClock();
    sockets = [];
    statuses = [];
    paired = [];
    conn = make({ kind: 'hello', device: 'dev1', key: 'k1' });
  });

  it('says hello with its key and becomes ready on welcome', () => {
    conn.start();
    socket().open();
    expect(socket().sent[0]).toEqual({ t: 'hello', v: 1, device: 'dev1', key: 'k1' });
    socket().receive(welcome);
    expect(conn.current).toEqual({ kind: 'ready', device: 'dev1' });
  });

  it('pairs, reports the key, then uses hello on reconnect', () => {
    conn = make({ kind: 'pair', code: 'CODE', name: 'Phone' });
    conn.start();
    socket().open();
    expect(socket().sent[0]).toMatchObject({ t: 'pair', code: 'CODE' });
    socket().receive({ t: 'paired', device: 'd2', key: 'k2' });
    socket().receive({ ...welcome, device: 'd2' });
    expect(paired).toEqual([['d2', 'k2']]);

    socket().close();
    clock.advance(BACKOFF_MS[0] as number);
    socket().open();
    expect(socket().sent[0]).toEqual({ t: 'hello', v: 1, device: 'd2', key: 'k2' });
  });

  it('resolves a press with the ack', async () => {
    conn.start();
    socket().open();
    socket().receive(welcome);
    const result = conn.press('mic');
    const sent = socket().last('press') as { s: number; k: string };
    expect(sent.k).toBe('mic');
    socket().receive({ t: 'ack', s: sent.s, ok: false, error: 'OBS is not running' });
    await expect(result).resolves.toEqual({ ok: false, error: 'OBS is not running' });
  });

  it('never queues presses while offline', async () => {
    conn.start();
    await expect(conn.press('mic')).resolves.toMatchObject({ ok: false, offline: true });
    expect(socket().sent).toEqual([]);
  });

  it('fails pending presses when the socket drops', async () => {
    conn.start();
    socket().open();
    socket().receive(welcome);
    const result = conn.press('mic');
    socket().close();
    await expect(result).resolves.toMatchObject({ ok: false, offline: true });
  });

  it('backs off between retries and caps at 2 s', () => {
    conn.start();
    socket().close(); // first attempt fails
    const delays: number[] = [];
    for (let i = 0; i < 6; i++) {
      const before = sockets.length;
      let waited = 0;
      while (sockets.length === before) {
        clock.advance(50);
        waited += 50;
      }
      delays.push(waited);
      socket().close();
    }
    expect(delays[0]).toBeLessThanOrEqual(50);
    expect(delays.slice(1)).toEqual([250, 500, 1000, 2000, 2000]);
  });

  it('reconnects when a ping goes unanswered', () => {
    conn.start();
    socket().open();
    socket().receive(welcome);
    const first = socket();
    clock.advance(PING_EVERY_MS); // sends a ping, no pong comes back
    expect(first.last('ping')).toBeDefined();
    clock.advance(PING_DEAD_MS + PING_EVERY_MS);
    expect(sockets.length).toBe(2);
    expect(first.readyState).toBe(3);
  });

  it('keeps a healthy socket when pongs arrive, however late timers fire', () => {
    conn.start();
    socket().open();
    socket().receive(welcome);
    for (let i = 0; i < 10; i++) {
      clock.advance(PING_EVERY_MS);
      const ping = socket().last('ping') as { s: number };
      socket().receive({ t: 'pong', s: ping.s });
    }
    expect(sockets.length).toBe(1);
  });

  it('pauses while hidden and checks the socket at once when visible again', () => {
    conn.start();
    socket().open();
    socket().receive(welcome);
    conn.setVisible(false);
    expect(socket().last('visible')).toEqual({ t: 'visible', on: false });
    const pingsBefore = socket().sent.filter((m) => m.t === 'ping').length;
    clock.advance(60_000); // asleep for a minute: no heartbeat, no false alarm
    expect(socket().sent.filter((m) => m.t === 'ping').length).toBe(pingsBefore);
    expect(sockets.length).toBe(1);

    conn.setVisible(true);
    expect(socket().last('ping')).toBeDefined();
    clock.advance(1000); // the socket died during sleep: no pong
    expect(sockets.length).toBe(2);
  });

  it('stops on denied and on revoked', async () => {
    conn.start();
    socket().open();
    socket().receive({ t: 'denied', reason: 'unknown', message: 'Not paired' });
    expect(conn.current).toEqual({ kind: 'denied', reason: 'unknown', message: 'Not paired' });
    clock.advance(10_000);
    expect(sockets.length).toBe(1);

    conn = make({ kind: 'hello', device: 'dev1', key: 'k1' });
    conn.start();
    socket().open();
    socket().receive(welcome);
    socket().receive({ t: 'revoked' });
    expect(conn.current).toEqual({ kind: 'revoked' });
    await expect(conn.press('mic')).resolves.toMatchObject({ offline: true });
  });

  it('measures round trips', async () => {
    conn.start();
    socket().open();
    socket().receive(welcome);
    const rtt = conn.measure();
    const ping = socket().last('ping') as { s: number };
    clock.t += 12;
    socket().receive({ t: 'pong', s: ping.s });
    await expect(rtt).resolves.toBe(12);
  });
});

describe('DeckConnection press timeout', () => {
  it('gives up on a press the PC never answers', async () => {
    const clock = new FakeClock();
    let socket: FakeSocket | null = null;
    const conn = new DeckConnection(
      'ws://pc/ws',
      { kind: 'hello', device: 'dev1', key: 'k1' },
      { status: () => {}, message: () => {}, paired: () => {} },
      () => (socket = new FakeSocket()),
      clock,
    );
    conn.start();
    socket!.open();
    socket!.receive(welcome);
    const result = conn.press('macro');
    // The PC stays healthy (answers every ping) but never acks this press.
    for (let elapsed = 0; elapsed < 76_000; elapsed += 1000) {
      clock.advance(1000);
      const ping = socket!.last('ping') as { s: number } | undefined;
      if (ping) socket!.receive({ t: 'pong', s: ping.s });
    }
    await expect(result).resolves.toEqual({ ok: false, error: 'No answer from the PC' });
  });
});
