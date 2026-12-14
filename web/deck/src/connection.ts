import {
  PROTOCOL_VERSION,
  parseServerMessage,
  type DeniedReason,
  type PhoneMessage,
  type ServerMessage,
} from '@tapdeck/shared';

/** The minimum of WebSocket the connection needs, so tests can pass a fake. */
export interface SocketLike {
  readonly readyState: number;
  onopen: ((ev: Event) => void) | null;
  onclose: ((ev: CloseEvent) => void) | null;
  onerror: ((ev: Event) => void) | null;
  onmessage: ((ev: MessageEvent) => void) | null;
  send(data: string): void;
  close(code?: number, reason?: string): void;
}

export interface Clock {
  now(): number;
  setTimeout(fn: () => void, ms: number): number;
  clearTimeout(id: number): void;
}

export type Auth =
  { kind: 'pair'; code: string; name: string } | { kind: 'hello'; device: string; key: string };

export type Status =
  | { kind: 'connecting'; attempt: number; since: number }
  | { kind: 'ready'; device: string }
  | { kind: 'denied'; reason: DeniedReason; message: string }
  | { kind: 'revoked' }
  | { kind: 'stopped' };

export interface PressResult {
  ok: boolean;
  error?: string;
  /** True when the press never reached the PC. */
  offline?: boolean;
}

export interface ConnectionEvents {
  status(status: Status): void;
  message(message: ServerMessage): void;
  paired(device: string, key: string): void;
}

/** Retry delays while the deck is on screen (spike 01): at once, then back off to every 2 s. */
export const BACKOFF_MS = [0, 250, 500, 1000, 2000];
export const PING_EVERY_MS = 2000;
/** A ping with no pong after this long means the socket is dead. */
export const PING_DEAD_MS = 3000;
/** When the deck comes back on screen, the PC must answer this fast or we reconnect. */
export const WAKE_PROBE_MS = 1000;
/** Longest a press may wait for its ack. Long enough for a macro with delays. */
export const PRESS_TIMEOUT_MS = 75_000;

const OPEN = 1;

export class DeckConnection {
  private socket: SocketLike | null = null;
  private auth: Auth;
  private status: Status = { kind: 'stopped' };
  private attempt = 0;
  private seq = 0;
  private visible = true;
  private retryTimer: number | null = null;
  private heartbeatTimer: number | null = null;
  private probeTimer: number | null = null;
  private readonly unanswered = new Map<number, number>();
  private readonly pending = new Map<number, (r: PressResult) => void>();
  private readonly pingWaiters = new Map<number, (rtt: number) => void>();

  constructor(
    private readonly url: string,
    auth: Auth,
    private readonly events: ConnectionEvents,
    private readonly createSocket: (url: string) => SocketLike = (u) => new WebSocket(u),
    private readonly clock: Clock = {
      now: () => performance.now(),
      setTimeout: (fn, ms) => window.setTimeout(fn, ms),
      clearTimeout: (id) => window.clearTimeout(id),
    },
  ) {
    this.auth = auth;
  }

  get current(): Status {
    return this.status;
  }

  start(): void {
    if (this.status.kind !== 'stopped') return;
    this.attempt = 0;
    this.open();
  }

  stop(): void {
    this.clearTimers();
    this.setStatus({ kind: 'stopped' });
    const socket = this.socket;
    this.socket = null;
    socket?.close(1000, 'stopped');
    this.failPending('Not connected');
  }

  /** Sends a press. Resolves when the PC has run the action, or at once when offline. */
  press(keyId: string): Promise<PressResult> {
    if (this.status.kind !== 'ready' || !this.socket || this.socket.readyState !== OPEN) {
      return Promise.resolve({ ok: false, offline: true, error: 'Offline' });
    }
    const s = ++this.seq;
    return new Promise((resolve) => {
      // A safety net: macros can run for a while, but a press must never wait forever.
      const timer = this.clock.setTimeout(() => {
        if (this.pending.delete(s)) resolve({ ok: false, error: 'No answer from the PC' });
      }, PRESS_TIMEOUT_MS);
      this.pending.set(s, (result) => {
        this.clock.clearTimeout(timer);
        resolve(result);
      });
      this.send({ t: 'press', k: keyId, s });
    });
  }

  /** Round trip to the PC in milliseconds, or -1 if it didn't answer within 2 s. */
  measure(): Promise<number> {
    if (this.status.kind !== 'ready') return Promise.resolve(-1);
    const s = ++this.seq;
    const started = this.clock.now();
    return new Promise((resolve) => {
      const timer = this.clock.setTimeout(() => {
        this.pingWaiters.delete(s);
        resolve(-1);
      }, 2000);
      this.pingWaiters.set(s, (at) => {
        this.clock.clearTimeout(timer);
        resolve(at - started);
      });
      this.unanswered.set(s, started);
      this.send({ t: 'ping', s });
    });
  }

  /** The deck went to the background or came back. */
  setVisible(visible: boolean): void {
    if (this.visible === visible) return;
    this.visible = visible;
    if (!visible) {
      this.stopHeartbeat();
      if (this.retryTimer !== null) {
        this.clock.clearTimeout(this.retryTimer);
        this.retryTimer = null;
      }
      if (this.status.kind === 'ready') this.send({ t: 'visible', on: false });
      return;
    }

    if (this.status.kind === 'ready' && this.socket?.readyState === OPEN) {
      // The socket may have died while the phone slept: check now instead of trusting it.
      this.startHeartbeat();
      this.send({ t: 'visible', on: true });
      const s = ++this.seq;
      this.unanswered.set(s, this.clock.now());
      this.send({ t: 'ping', s });
      this.probeTimer = this.clock.setTimeout(() => {
        this.probeTimer = null;
        if (this.unanswered.has(s)) this.reconnectNow();
      }, WAKE_PROBE_MS);
    } else if (this.status.kind === 'connecting') {
      this.attempt = 0;
      this.reconnectNow();
    }
  }

  /** Try again right away (the "Try now" button). */
  retryNow(): void {
    if (this.status.kind === 'connecting') {
      this.attempt = 0;
      this.reconnectNow();
    }
  }

  private open(): void {
    this.clearTimers();
    this.setStatus({
      kind: 'connecting',
      attempt: this.attempt,
      since: this.status.kind === 'connecting' ? this.status.since : this.clock.now(),
    });
    let socket: SocketLike;
    try {
      socket = this.createSocket(this.url);
    } catch {
      this.scheduleRetry();
      return;
    }
    this.socket = socket;
    socket.onopen = () => {
      if (this.socket !== socket) return;
      this.send(
        this.auth.kind === 'pair'
          ? { t: 'pair', v: PROTOCOL_VERSION, code: this.auth.code, name: this.auth.name }
          : { t: 'hello', v: PROTOCOL_VERSION, device: this.auth.device, key: this.auth.key },
      );
    };
    socket.onmessage = (ev) => {
      if (this.socket !== socket) return;
      const message = parseServerMessage(ev.data);
      if (message) this.handle(message);
    };
    socket.onclose = () => {
      if (this.socket !== socket) return;
      this.socket = null;
      this.stopHeartbeat();
      this.failPending('Connection lost');
      if (this.status.kind === 'ready' || this.status.kind === 'connecting') {
        if (this.status.kind === 'ready') this.attempt = 0;
        this.setStatus({
          kind: 'connecting',
          attempt: this.attempt,
          since: this.status.kind === 'connecting' ? this.status.since : this.clock.now(),
        });
        this.scheduleRetry();
      }
    };
    socket.onerror = () => {
      // onclose follows; nothing to do here.
    };
  }

  private handle(message: ServerMessage): void {
    switch (message.t) {
      case 'paired':
        this.auth = { kind: 'hello', device: message.device, key: message.key };
        this.events.paired(message.device, message.key);
        return;
      case 'welcome':
        this.attempt = 0;
        this.unanswered.clear();
        this.setStatus({ kind: 'ready', device: message.device });
        if (!this.visible) this.send({ t: 'visible', on: false });
        else this.startHeartbeat();
        this.events.message(message);
        return;
      case 'denied':
        this.clearTimers();
        this.setStatus({ kind: 'denied', reason: message.reason, message: message.message });
        this.socket?.close(1000, 'denied');
        this.socket = null;
        return;
      case 'revoked':
        this.clearTimers();
        this.setStatus({ kind: 'revoked' });
        this.socket?.close(1000, 'revoked');
        this.socket = null;
        this.failPending('This phone was removed');
        return;
      case 'pong': {
        this.unanswered.delete(message.s);
        const waiter = this.pingWaiters.get(message.s);
        if (waiter) {
          this.pingWaiters.delete(message.s);
          waiter(this.clock.now());
        }
        return;
      }
      case 'ack': {
        const resolve = this.pending.get(message.s);
        if (resolve) {
          this.pending.delete(message.s);
          resolve({ ok: message.ok, error: message.error });
        }
        return;
      }
      default:
        this.events.message(message);
    }
  }

  private startHeartbeat(): void {
    if (this.heartbeatTimer !== null) this.clock.clearTimeout(this.heartbeatTimer);
    const tick = () => {
      this.heartbeatTimer = null;
      if (this.status.kind !== 'ready' || !this.visible) return;
      const now = this.clock.now();
      // Judge by when each ping was sent: a throttled timer can't fake a dead socket.
      for (const sentAt of this.unanswered.values()) {
        if (now - sentAt > PING_DEAD_MS) {
          this.reconnectNow();
          return;
        }
      }
      const s = ++this.seq;
      this.unanswered.set(s, now);
      this.send({ t: 'ping', s });
      this.heartbeatTimer = this.clock.setTimeout(tick, PING_EVERY_MS);
    };
    this.heartbeatTimer = this.clock.setTimeout(tick, PING_EVERY_MS);
  }

  private stopHeartbeat(): void {
    if (this.heartbeatTimer !== null) {
      this.clock.clearTimeout(this.heartbeatTimer);
      this.heartbeatTimer = null;
    }
    if (this.probeTimer !== null) {
      this.clock.clearTimeout(this.probeTimer);
      this.probeTimer = null;
    }
    this.unanswered.clear();
  }

  private reconnectNow(): void {
    const socket = this.socket;
    this.socket = null;
    this.stopHeartbeat();
    this.failPending('Connection lost');
    socket?.close(4000, 'reconnect');
    if (this.status.kind === 'ready') this.attempt = 0;
    this.open();
  }

  private scheduleRetry(): void {
    if (!this.visible) return; // Resumes when the deck is visible again.
    const delay = BACKOFF_MS[Math.min(this.attempt, BACKOFF_MS.length - 1)] as number;
    this.attempt++;
    if (this.retryTimer !== null) this.clock.clearTimeout(this.retryTimer);
    this.retryTimer = this.clock.setTimeout(() => {
      this.retryTimer = null;
      this.open();
    }, delay);
  }

  private send(message: PhoneMessage): void {
    if (this.socket && this.socket.readyState === OPEN) {
      this.socket.send(JSON.stringify(message));
    }
  }

  private failPending(error: string): void {
    for (const resolve of this.pending.values()) resolve({ ok: false, offline: true, error });
    this.pending.clear();
  }

  private clearTimers(): void {
    this.stopHeartbeat();
    if (this.retryTimer !== null) {
      this.clock.clearTimeout(this.retryTimer);
      this.retryTimer = null;
    }
  }

  private setStatus(status: Status): void {
    this.status = status;
    this.events.status(status);
  }
}
