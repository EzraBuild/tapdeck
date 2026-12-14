import { expect, test, type Page } from '@playwright/test';
import { mkdirSync } from 'node:fs';
import { resolve } from 'node:path';
import { TapdeckApp } from '../support/app';
import { editorApi, putDeck } from '../support/editor';

const SHOTS = resolve(import.meta.dirname, '../../docs/screenshots');
let app: TapdeckApp;

test.beforeAll(async () => {
  mkdirSync(SHOTS, { recursive: true });
  app = await TapdeckApp.start(47950, { demo: true });
  // The default deck, plus one key whose failure is predictable on any PC: an app that isn't installed.
  const api = await editorApi(app.editorUrl);
  const deck = await (await api.get('/api/deck')).json();
  deck.pages[0].keys[9] = {
    id: 'oldapp',
    label: 'Old app',
    icon: 'builtin:app',
    action: { type: 'open', target: 'C:\\Nope\\OldApp.exe' },
  };
  await putDeck(api, deck);
  await api.dispose();
});

test.afterAll(async () => {
  await app?.stop();
});

function watchConsole(page: Page): string[] {
  const problems: string[] = [];
  page.on('console', (m) => {
    if (m.type() === 'error' || m.type() === 'warning') problems.push(`${m.type()}: ${m.text()}`);
  });
  page.on('pageerror', (e) => problems.push(`pageerror: ${e.message}`));
  return problems;
}

test('without a pairing the deck explains how to scan', async ({ browser }) => {
  const context = await browser.newContext({
    viewport: { width: 390, height: 844 },
    isMobile: true,
    hasTouch: true,
  });
  const page = await context.newPage();
  const problems = watchConsole(page);
  await page.goto(new URL('/', app.pairingUrl).toString());
  await expect(page.getByRole('heading', { name: /Scan the QR code/ })).toBeVisible();
  await page.screenshot({ path: resolve(SHOTS, 'deck-not-paired-390.png') });
  expect(problems).toEqual([]);
  await context.close();
});

test('a phone pairs with the QR link, shows the deck and reports errors on the key', async ({
  browser,
}) => {
  for (const [width, height, mobile] of [
    [390, 844, true],
    [1024, 768, false],
    [1440, 900, false],
  ] as const) {
    const context = await browser.newContext({
      viewport: { width, height },
      isMobile: mobile,
      hasTouch: mobile,
    });
    const page = await context.newPage();
    const problems = watchConsole(page);
    await page.goto(await app.freshPairingUrl());

    await expect(page.locator('html[data-settled]')).toBeAttached();
    const mic = page.getByRole('button', { name: /^Mic/ });
    await expect(mic).toBeVisible();
    await expect(page.locator('#status-chip')).toHaveAttribute('data-kind', 'ok');
    // Live state (demo mode): the mic is muted, and the now-playing key shows the track and its art.
    await expect(mic).toHaveAttribute('aria-pressed', 'true');
    await expect(mic).toContainText('Muted');
    const nowPlaying = page.locator('[data-key-id="nowplaying"]');
    await expect(nowPlaying).toContainText('Night Drive');
    await expect(nowPlaying).toHaveAttribute('data-art', '');
    await expect(page.locator('[data-key-id="volup"]')).toContainText('40%');
    // The pairing secret must not linger in the address bar outside iOS.
    expect(new URL(page.url()).hash).toBe('');
    await page.screenshot({ path: resolve(SHOTS, `deck-${width}.png`) });

    const oldApp = page.getByRole('button', { name: /^Old app/ });
    await oldApp.dispatchEvent('pointerdown', { button: 0, pointerType: 'touch', isPrimary: true });
    await expect(oldApp).toHaveAttribute('data-error', '');
    await expect(oldApp).toContainText("Can't find OldApp.exe");
    if (width === 390) await page.screenshot({ path: resolve(SHOTS, 'deck-key-error-390.png') });

    expect(problems).toEqual([]);
    await context.close();
  }
});

test('the deck reconnects by itself after a reload, and the settings sheet opens', async ({
  browser,
}) => {
  const context = await browser.newContext({
    viewport: { width: 390, height: 844 },
    isMobile: true,
    hasTouch: true,
  });
  const page = await context.newPage();
  const problems = watchConsole(page);
  await page.goto(await app.freshPairingUrl());
  await expect(page.locator('html[data-settled]')).toBeAttached();
  await expect(page.locator('#status-chip')).toHaveAttribute('data-kind', 'ok');

  await page.reload();
  await expect(page.locator('#status-chip')).toHaveAttribute('data-kind', 'ok');

  await page.getByRole('button', { name: 'Deck settings' }).click();
  await expect(page.getByRole('dialog', { name: 'Deck settings' })).toBeVisible();
  await page.getByRole('button', { name: 'Test connection' }).click();
  await expect(page.locator('.sheet__result')).toContainText('p95', { timeout: 20_000 });
  await page.screenshot({ path: resolve(SHOTS, 'deck-settings-390.png') });

  // The light theme, chosen in the sheet, survives a reload.
  await page.getByRole('radio', { name: 'Light' }).click();
  await page.getByRole('button', { name: 'Done' }).click();
  await page.reload();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'light');
  await expect(page.locator('#status-chip')).toHaveAttribute('data-kind', 'ok');
  await page.screenshot({ path: resolve(SHOTS, 'deck-light-390.png') });
  expect(problems).toEqual([]);
  await context.close();
});
