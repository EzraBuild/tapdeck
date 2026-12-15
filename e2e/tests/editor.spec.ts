import { expect, test, type Page } from '@playwright/test';
import { resolve } from 'node:path';
import { TapdeckApp } from '../support/app';

const SHOTS = resolve(import.meta.dirname, '../../docs/screenshots');
let app: TapdeckApp;

test.beforeAll(async () => {
  app = await TapdeckApp.start(47970, { demo: true });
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

test('a key added in the editor appears on the phone at once', async ({ browser }) => {
  // The phone, paired and showing the deck.
  const phoneContext = await browser.newContext({
    viewport: { width: 390, height: 844 },
    isMobile: true,
    hasTouch: true,
  });
  const phone = await phoneContext.newPage();
  await phone.goto(await app.freshPairingUrl());
  await expect(phone.locator('html[data-settled]')).toBeAttached();
  await expect(phone.locator('#status-chip')).toHaveAttribute('data-kind', 'ok');

  // The editor on the PC.
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  const page = await context.newPage();
  const problems = watchConsole(page);
  await page.goto(app.editorUrl);
  await expect(page.getByRole('heading', { name: 'Home' })).toBeVisible();
  await expect(page.getByRole('button', { name: /^Mic/ }).first()).toBeVisible();

  await page.getByRole('button', { name: 'Empty slot 10, add a key' }).click();
  await page.getByRole('button', { name: 'Hotkey' }).click();
  const label = page.getByRole('textbox', { name: 'Label' });
  await label.fill('Screenshot');
  await page.getByRole('textbox', { name: 'Keys' }).fill('win+shift+s');
  await page.getByRole('radio', { name: 'camera' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Saved' })).toBeVisible();

  await expect(phone.getByRole('button', { name: /^Screenshot/ })).toBeVisible();
  await page.screenshot({ path: resolve(SHOTS, 'editor-deck-1440.png') });

  for (const [width, height] of [
    [1024, 768],
    [390, 844],
  ] as const) {
    await page.setViewportSize({ width, height });
    await page.screenshot({
      path: resolve(SHOTS, `editor-deck-${width}.png`),
      fullPage: width === 390,
    });
  }

  await page.setViewportSize({ width: 1440, height: 900 });
  await page
    .getByRole('link', { name: /Phones/ })
    .first()
    .click();
  await expect(page.getByRole('img', { name: 'QR code to pair a phone' })).toBeVisible();
  await expect(page.getByRole('heading', { name: '1 phone' })).toBeVisible();
  await page.screenshot({ path: resolve(SHOTS, 'editor-phones-1440.png') });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.screenshot({ path: resolve(SHOTS, 'editor-phones-390.png'), fullPage: true });

  await page.setViewportSize({ width: 1440, height: 900 });
  await page.getByRole('link', { name: /OBS/ }).first().click();
  await expect(page.getByRole('heading', { name: /Switch scenes/ })).toBeVisible();
  await page.screenshot({ path: resolve(SHOTS, 'editor-obs-1440.png') });

  await page.getByRole('link', { name: /Settings/ }).click();
  await expect(
    page
      .getByText('Keep this PC\u2019s Wi-Fi awake', { exact: false })
      .or(page.getByText("Keep this PC's Wi-Fi awake", { exact: false })),
  ).toBeVisible();
  await page.getByRole('radio', { name: 'Light' }).click();
  await page.getByRole('link', { name: /Deck/ }).first().click();
  await page.screenshot({ path: resolve(SHOTS, 'editor-deck-light-1440.png') });
  await page.getByRole('link', { name: /Settings/ }).click();
  await page.getByRole('radio', { name: 'Dark' }).click();

  expect(problems).toEqual([]);
  await context.close();
  await phoneContext.close();
});

test('a template added in the editor becomes a page on the phone', async ({ browser }) => {
  const phoneContext = await browser.newContext({
    viewport: { width: 390, height: 844 },
    isMobile: true,
    hasTouch: true,
  });
  const phone = await phoneContext.newPage();
  await phone.goto(await app.freshPairingUrl());
  await expect(phone.locator('html[data-settled]')).toBeAttached();

  const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  const page = await context.newPage();
  const problems = watchConsole(page);
  await page.goto(app.editorUrl + '#templates');
  await expect(page.getByRole('heading', { name: 'Meetings' })).toBeVisible();
  await page.screenshot({ path: resolve(SHOTS, 'editor-templates-1440.png') });

  const meetings = page.getByRole('article', { name: 'Meetings' });
  await meetings.getByRole('button', { name: 'Add as a page' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Meetings added' })).toBeVisible();

  // The phone gets the new page as a numbered tab. Its window went to the background while the
  // editor was in front, so bring it back: the deck checks its connection and reconnects at once.
  await phone.bringToFront();
  await expect(phone.locator('#status-chip')).toHaveAttribute('data-kind', 'ok');
  // Direct events: a second browser window stops this one painting, so Playwright's click would wait forever.
  await phone.getByRole('button', { name: /Meetings/ }).dispatchEvent('click');
  await expect(phone.getByRole('button', { name: /^Mute/ })).toBeVisible();
  await phone
    .getByRole('button', { name: /^Teams/ })
    .dispatchEvent('pointerdown', { button: 0, pointerType: 'touch', isPrimary: true });
  await expect(phone.getByRole('button', { name: /^Raise hand/ })).toBeVisible();
  await phone.screenshot({ path: resolve(SHOTS, 'deck-meetings-folder-390.png') });

  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto(app.editorUrl + '#templates');
  await expect(page.getByRole('heading', { name: 'Music' })).toBeVisible();
  await page.screenshot({ path: resolve(SHOTS, 'editor-templates-390.png'), fullPage: true });

  expect(problems).toEqual([]);
  await context.close();
  await phoneContext.close();
});

test('the editor refuses to load without the token from the tray', async ({ browser }) => {
  const context = await browser.newContext();
  const page = await context.newPage();
  const response = await page.goto(new URL('/editor/', app.editorUrl).toString());
  expect(response?.status()).toBe(401);
  await context.close();
});
