import { expect, test, type Browser, type Page } from '@playwright/test';
import { TapdeckApp } from '../support/app';
import { editorApi } from '../support/editor';

let app: TapdeckApp;

test.beforeEach(async () => {
  app = await TapdeckApp.start(47980, { demo: true });
});

test.afterEach(async () => {
  await app?.stop();
});

async function pairedPhone(browser: Browser): Promise<Page> {
  const context = await browser.newContext({
    viewport: { width: 390, height: 844 },
    isMobile: true,
    hasTouch: true,
  });
  const phone = await context.newPage();
  await phone.goto(await app.freshPairingUrl());
  await expect(phone.locator('html[data-settled]')).toBeAttached();
  await expect(phone.locator('#status-chip')).toHaveAttribute('data-kind', 'ok');
  return phone;
}

test('removing a phone in the editor cuts it off and tells the phone', async ({ browser }) => {
  const phone = await pairedPhone(browser);
  const api = await editorApi(app.editorUrl);
  const status = await (await api.get('/api/status')).json();
  expect(status.devices).toHaveLength(1);

  const removed = await api.delete(`/api/devices/${status.devices[0].id}`);
  expect(removed.status()).toBe(204);

  await expect(phone.getByRole('heading', { name: /This phone was removed/ })).toBeVisible();
  // It can't come back by reloading: its key is gone on the PC and forgotten on the phone.
  await phone.reload();
  await expect(phone.getByRole('heading', { name: /Scan the QR code/ })).toBeVisible();
  await api.dispose();
});

test('a QR link works once', async ({ browser }) => {
  const url = await app.freshPairingUrl();
  const first = await (await browser.newContext()).newPage();
  await first.goto(url);
  await expect(first.locator('#status-chip')).toHaveAttribute('data-kind', 'ok');

  const second = await (await browser.newContext()).newPage();
  await second.goto(url);
  await expect(second.getByRole('heading', { name: /Couldn.t pair/ })).toBeVisible();
  await expect(second.getByText(/already used or replaced/)).toBeVisible();
});

test('the phone reconnects by itself when the PC app restarts', async ({ browser }) => {
  const phone = await pairedPhone(browser);
  const dataDir = app.dataFolder;

  await app.stop({ keepData: true });
  await expect(phone.locator('#status-chip')).toHaveAttribute('data-kind', 'warn');

  const restarted = Date.now();
  app = await TapdeckApp.start(47980, { demo: true, dataDir });
  await expect(phone.locator('#status-chip')).toHaveAttribute('data-kind', 'ok', {
    timeout: 15_000,
  });
  const seconds = (Date.now() - restarted) / 1000;
  console.log(`MEASURE reconnect-after-restart ${seconds.toFixed(1)} s (includes app start)`);
  await expect(phone.getByRole('button', { name: /^Mic/ })).toBeVisible();
});
