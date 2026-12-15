import { expect, test } from '@playwright/test';
import { TapdeckApp } from '../support/app';
import { editorApi, putDeck } from '../support/editor';

// The performance budgets from docs/PROJECT.md, measured on the real app. Numbers print as MEASURE lines
// and are recorded in docs/MEASUREMENTS.md. Phone Wi-Fi isn't part of this run: it's the same PC.

test('setup, page load and tap-to-action stay inside the budgets', async ({ browser }) => {
  // Setup, the part a machine can time: start Tapdeck, then "scan" (open the QR link) until the deck shows.
  const started = Date.now();
  const app = await TapdeckApp.start(47985, { demo: true });
  const listening = Date.now();
  try {
    const api = await editorApi(app.editorUrl);
    const deck = await (await api.get('/api/deck')).json();
    // F24 does nothing in any app, so 200 presses are harmless; each one really goes through SendInput.
    deck.pages[0].keys[9] = { id: 'f24', label: 'F24', action: { type: 'hotkey', keys: 'f24' } };
    await putDeck(api, deck);
    await api.dispose();

    const context = await browser.newContext({
      viewport: { width: 390, height: 844 },
      isMobile: true,
      hasTouch: true,
    });
    const phone = await context.newPage();
    const scanned = Date.now();
    await phone.goto(await app.freshPairingUrl());
    await expect(phone.locator('#status-chip')).toHaveAttribute('data-kind', 'ok');
    const paired = Date.now();
    console.log(`MEASURE app-start-to-listening ${listening - started} ms`);
    console.log(`MEASURE open-link-to-deck ${paired - scanned} ms`);
    await expect(phone.locator('html[data-settled]')).toBeAttached();

    // Page load: the deck HTML, script, styles and fonts over the network address.
    await phone.reload();
    await expect(phone.locator('#status-chip')).toHaveAttribute('data-kind', 'ok');
    const load = await phone.evaluate(() => {
      const nav = performance.getEntriesByType('navigation')[0] as PerformanceNavigationTiming;
      return {
        domContentLoaded: nav.domContentLoadedEventEnd,
        load: nav.loadEventEnd,
        bytes: nav.transferSize,
      };
    });
    console.log(
      `MEASURE page-load ${Math.round(load.load)} ms (DOMContentLoaded ${Math.round(load.domContentLoaded)} ms)`,
    );
    expect(load.load).toBeLessThan(1000);

    // Tap to action: press -> PC runs SendInput -> ack, 200 times, from the phone's browser.
    const rtts = await phone.evaluate(async () => {
      const credentials = JSON.parse(localStorage.getItem('tapdeck.credentials.v1') ?? '{}');
      const ws = new WebSocket(`ws://${location.host}/ws`);
      await new Promise((resolve) => (ws.onopen = resolve));
      const waitFor = (type: string) =>
        new Promise<Record<string, unknown>>((resolve) => {
          const handler = (e: MessageEvent) => {
            const m = JSON.parse(String(e.data));
            if (m.t === type) {
              ws.removeEventListener('message', handler);
              resolve(m);
            }
          };
          ws.addEventListener('message', handler);
        });
      ws.send(
        JSON.stringify({ t: 'hello', v: 1, device: credentials.device, key: credentials.key }),
      );
      await waitFor('welcome');
      const out: number[] = [];
      for (let s = 1; s <= 200; s++) {
        const t0 = performance.now();
        const ack = waitFor('ack');
        ws.send(JSON.stringify({ t: 'press', k: 'f24', s }));
        const m = await ack;
        if (!m.ok) throw new Error(String(m.error));
        out.push(performance.now() - t0);
        // Stay under the server's flood limit (30 messages a second).
        await new Promise((r) => setTimeout(r, 40));
      }
      ws.close();
      return out;
    });
    rtts.sort((a, b) => a - b);
    const pct = (q: number) =>
      rtts[Math.min(rtts.length - 1, Math.ceil(q * rtts.length) - 1)] as number;
    console.log(
      `MEASURE tap-to-ack p50 ${pct(0.5).toFixed(1)} ms, p95 ${pct(0.95).toFixed(1)} ms, p99 ${pct(0.99).toFixed(1)} ms, n=${rtts.length}`,
    );
    expect(pct(0.95)).toBeLessThan(50);
    await context.close();
  } finally {
    await app.stop();
  }
});
