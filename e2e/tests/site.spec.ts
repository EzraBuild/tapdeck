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
    // Scroll through once so lazy images load before the full-page shot.
    await page.evaluate(async () => {
      for (let y = 0; y < document.body.scrollHeight; y += 600) {
        window.scrollTo(0, y);
        await new Promise((r) => setTimeout(r, 40));
      }
      window.scrollTo(0, 0);
    });
    await page.screenshot({ path: resolve(SHOTS, `site-${width}.png`), fullPage: width !== 1440 });
  }

  // Download goes straight to the installer of the latest release.
  await page.setViewportSize({ width: 1440, height: 900 });
  await expect(page.getByRole('link', { name: /Download for Windows/ }).first()).toHaveAttribute(
    'href',
    'https://github.com/EzraBuild/tapdeck/releases/latest/download/Tapdeck-win-Setup.exe',
  );

  // The hero deck is live: tapping Mic mutes it, as on a phone, and the log says what the PC did.
  const deck = page.locator('#demo');
  const mic = deck.getByRole('button', { name: /^Mic/ });
  await mic.dispatchEvent('pointerdown');
  await expect(mic).toHaveAttribute('aria-pressed', 'true');
  await expect(mic).toContainText('Muted');
  await expect(page.locator('#log li').first()).toContainText('OBS · Mic/Aux muted');

  // Template tabs swap the deck.
  await page.getByRole('tab', { name: 'Meetings' }).click();
  await expect(deck.getByRole('button', { name: /^Teams/ })).toBeVisible();
  await page.getByRole('tab', { name: 'Stream' }).focus();
  await page.keyboard.press('ArrowRight');
  await expect(page.getByRole('tab', { name: 'Meetings' })).toBeFocused();

  // How it works: the steps drive the desk scene; clicking the phone mutes and unmutes.
  await page.getByRole('tab', { name: 'Tap' }).click();
  await expect(page.locator('#step-line')).toHaveAttribute('aria-label', /^tap Mic/);
  await expect(page.locator('#scene-status')).toHaveText('mic · muted');
  await page.locator('#scene').click();
  await expect(page.locator('#scene-status')).toHaveText('mic · on');
  await page.locator('#how').screenshot({ path: resolve(SHOTS, 'site-how-1440.png') });

  await page.getByRole('button', { name: 'Switch to the light theme' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'light');
  await page.evaluate(() => window.scrollTo(0, 0));
  await page.screenshot({ path: resolve(SHOTS, 'site-light-1440.png') });

  expect(problems).toEqual([]);
});
