import { spawn, type ChildProcessWithoutNullStreams } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { createInterface } from 'node:readline';

/** Where `dotnet build` puts Tapdeck.exe. Override with TAPDECK_EXE. */
const EXE =
  process.env.TAPDECK_EXE ??
  resolve(
    import.meta.dirname,
    '../../src/Tapdeck.App/bin',
    process.env.TAPDECK_CONFIG ?? 'Debug',
    'net8.0-windows10.0.19041.0/Tapdeck.exe',
  );

/** A real Tapdeck process in headless mode, with its own data folder. */
export class TapdeckApp {
  private constructor(
    private readonly proc: ChildProcessWithoutNullStreams,
    private readonly dataDir: string,
    private readonly lines: AsyncIterator<string>,
    readonly deckPort: number,
    readonly editorUrl: string,
    public pairingUrl: string,
  ) {}

  /**
   * demo: fixed audio and media state, so screenshots never show what really plays on this PC.
   * dataDir: reuse a data folder (to restart "the same PC").
   */
  static async start(
    deckPort: number,
    options: { demo?: boolean; dataDir?: string } = {},
  ): Promise<TapdeckApp> {
    const dataDir = options.dataDir ?? mkdtempSync(join(tmpdir(), 'tapdeck-e2e-'));
    const args = ['--headless', '--data-dir', dataDir, '--deck-port', String(deckPort)];
    if (options.demo) args.push('--demo');
    const proc = spawn(EXE, args);
    const lines = createInterface({ input: proc.stdout })[Symbol.asyncIterator]();
    const values: Record<string, string> = {};
    const deadline = Date.now() + 30_000;
    while (Date.now() < deadline) {
      const next = await lines.next();
      if (next.done) throw new Error('Tapdeck exited before it was ready');
      const line = next.value.trim();
      if (line === 'ready') break;
      const eq = line.indexOf('=');
      if (eq > 0) values[line.slice(0, eq)] = line.slice(eq + 1);
    }
    if (!values['pairing-url'] || !values['editor-url']) {
      proc.kill();
      throw new Error(`Tapdeck did not print its URLs: ${JSON.stringify(values)}`);
    }
    return new TapdeckApp(
      proc,
      dataDir,
      lines,
      deckPort,
      values['editor-url'],
      values['pairing-url'],
    );
  }

  /** Pairing codes are single use: ask the app for the current one. */
  async freshPairingUrl(): Promise<string> {
    this.proc.stdin.write('pairing-url\n');
    for (;;) {
      const next = await this.lines.next();
      if (next.done) throw new Error('Tapdeck exited');
      if (next.value.startsWith('pairing-url=')) {
        this.pairingUrl = next.value.slice('pairing-url='.length).trim();
        return this.pairingUrl;
      }
    }
  }

  get dataFolder(): string {
    return this.dataDir;
  }

  async stop(options: { keepData?: boolean } = {}): Promise<void> {
    this.proc.stdin.end();
    await new Promise<void>((done) => {
      const timer = setTimeout(() => {
        this.proc.kill();
        done();
      }, 5000);
      this.proc.on('exit', () => {
        clearTimeout(timer);
        done();
      });
    });
    if (!options.keepData) rmSync(this.dataDir, { recursive: true, force: true });
  }
}
