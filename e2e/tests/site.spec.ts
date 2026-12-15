import { expect, test } from '@playwright/test';
import { spawn, type ChildProcess } from 'node:child_process';
import { resolve } from 'node:path';

const SHOTS = resolve(import.meta.dirname, '../../docs/screenshots');
const SITE = resolve(import.meta.dirname, '../../web/site');
const PORT = 4179;
let server: ChildProcess;

test.beforeAll(async () => {
  // Serves the built landing page (pnpm build) exactly as a static host would. Runs Vite with
  // node directly: going through a shell makes Node print a deprecation warning (DEP0190).
  const vite = resolve(SITE, 'node_modules/vite/bin/vite.js');
  server = spawn(process.execPath, [vite, 'preview', '--port', String(PORT), '--strictPort'], {
    cwd: SITE,
  });
  const deadline = Date.now() + 20_000;
  while (Date.now() < deadline) {
    try {
      if ((await fetch(`http://localhost:${PORT}/`)).ok) return;
    } catch {
      // Not up yet.
    }
    await new Promise((r) => setTimeout(r, 200));
  }
  throw new Error('The landing page server did not start');
});

test.afterAll(() => {
  server.kill();
});

test('the landing page shows the real deck, works in both themes and at every width', async ({
  page,
}) => {
  const problems: string[] = [];
  page.on('console', (m) => {
    if (m.type() === 'error' || m.type() === 'warning') problems.push(m.text());
  });
  page.on('pageerror', (e) => problems.push(e.message));

  for (const [width, height] of [
    [1440, 900],
    [1024, 768],
    [390, 844],
  ] as const) {
    await page.setViewportSize({ width, height });
    await page.goto(`http://localhost:${PORT}/`);
    await expect(page.getByRole('heading', { level: 1 })).toContainText('Stream Deck');
    await page.screenshot({ path: resolve(SHOTS, `site-${width}.png`), fullPage: width !== 1440 });
  }

  // The hero deck is live: tapping Mic mutes it, as on a phone.
  await page.setViewportSize({ width: 1440, height: 900 });
  const mic = page.locator('#demo').getByRole('button', { name: /^Mic/ });
  await mic.dispatchEvent('pointerdown');
  await expect(mic).toHaveAttribute('aria-pressed', 'true');
  await expect(mic).toContainText('Muted');

  await page.getByRole('button', { name: 'Switch to the light theme' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'light');
  await page.screenshot({ path: resolve(SHOTS, 'site-light-1440.png') });

  expect(problems).toEqual([]);
});
