import { expect, test } from '@playwright/test';
import { TapdeckApp } from '../support/app';
import { editorApi, putDeck } from '../support/editor';

let app: TapdeckApp;

test.beforeAll(async () => {
  app = await TapdeckApp.start(47960);
});

test.afterAll(async () => {
  await app?.stop();
});

const key = (id: string, label: string, action: Record<string, unknown>) => ({ id, label, action });

test('keys run real actions on the PC and show failures on the key', async ({ browser }) => {
  const api = await editorApi(app.editorUrl);
  await putDeck(api, {
    version: 1,
    columns: 3,
    rows: 3,
    pages: [
      {
        id: 'home',
        name: 'Actions',
        keys: [
          // F24 does nothing in any app, so sending it is harmless; the ack proves SendInput ran.
          key('f24', 'F24', { type: 'hotkey', keys: 'f24' }),
          key('ok', 'Echo', { type: 'script', command: 'echo ok' }),
          key('fail', 'Fails', { type: 'script', command: 'echo broke 1>&2 & exit 5' }),
          key('missing', 'Missing app', { type: 'open', target: 'C:\\Nope\\missing.exe' }),
          key('mic', 'Mic', { type: 'audio', device: 'mic', op: 'toggle' }),
          key('badkey', 'Bad', { type: 'hotkey', keys: 'ctrl+banana' }),
          null,
          null,
          null,
        ],
      },
    ],
  });

  const context = await browser.newContext({
    viewport: { width: 390, height: 844 },
    isMobile: true,
    hasTouch: true,
  });
  const page = await context.newPage();
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  await page.goto(await app.freshPairingUrl());
  await expect(page.locator('html[data-settled]')).toBeAttached();
  await expect(page.locator('#status-chip')).toHaveAttribute('data-kind', 'ok');

  const press = async (name: RegExp) => {
    const k = page.getByRole('button', { name });
    await k.dispatchEvent('pointerdown', { button: 0, pointerType: 'touch', isPrimary: true });
    await k.dispatchEvent('pointerup', { button: 0, pointerType: 'touch', isPrimary: true });
    return k;
  };

  const f24 = await press(/^F24/);
  const echo = await press(/^Echo/);
  await expect(page.locator('[data-key-id="ok"][data-pending]')).toHaveCount(0);
  await page.waitForTimeout(1500);
  await expect(f24).not.toHaveAttribute('data-error', '');
  await expect(echo).not.toHaveAttribute('data-error', '');

  await expect(await press(/^Fails/)).toContainText('Exited with code 5: broke');
  await expect(await press(/^Missing app/)).toContainText("Can't find missing.exe");
  await expect(await press(/^Bad/)).toContainText('Unknown key "banana"');

  // Toggle the mic twice so it ends as it started. On a PC with no microphone both say so.
  const mic = await press(/^Mic/);
  await page.waitForTimeout(800);
  const first = await mic.getAttribute('data-error');
  await press(/^Mic/);
  await page.waitForTimeout(800);
  const second = await mic.getAttribute('data-error');
  expect(first === null).toBe(second === null);
  if (first !== null) await expect(mic).toContainText('No microphone found');

  expect(errors).toEqual([]);
  await context.close();
  await api.dispose();
});
