# Measurements

The budgets from `docs/PROJECT.md`, measured on the dev PC (Windows 11 Pro, Wi-Fi, 2026-12-15) unless noted. Re-run with `pnpm e2e` (the `MEASURE` lines come from `e2e/tests/budgets.spec.ts` and `pairing.spec.ts`) and the installer smoke test in issue #11.

## Summary

| Budget | Target | Measured | Status |
| --- | --- | --- | --- |
| Tap to action, p95 | under 50 ms | 4.6–5.1 ms on the PC itself; **22 ms from a real phone over Wi-Fi** (p50 6 ms) | Met |
| Phone page load | under 1 s | 57–83 ms | Met |
| PC app RAM, idle | under 80 MB | 21.7 MB in Task Manager (private working set); 28 MB private bytes; 108 MB working set incl. shared runtime DLLs | Met (Task Manager measure) |
| PC app CPU, idle | near zero | 0.02 s of CPU per 10 s | Met |
| Setup | 10 s or less | ~5 s from opening Tapdeck to a working deck (machine parts 0.9 s + about 4 s of scanning by a person); +5.7 s for the one-time install | Met after install; **time a real first run** |

## Tap to action

`budgets.spec.ts`: 200 presses of an F24 hotkey key from the deck's browser, over its WebSocket, each one running through `SendInput` on the PC before the ack comes back.

| Run | p50 | p95 | p99 |
| --- | --- | --- | --- |
| 1 | 2.9 ms | 4.6 ms | 5.5 ms |
| 2 | 3.1 ms | 5.1 ms | 6.4 ms |

This includes the browser, the PC's network stack, the server, the action and the reply. It doesn't include Wi-Fi, because the "phone" is a browser on the same PC.

The Wi-Fi hop, from spike 01 (`docs/spikes/01-latency-reconnect.md`), ping from the PC to the router:

| PC Wi-Fi | p50 | p95 | p99 |
| --- | --- | --- | --- |
| Idle | 4–5 ms | 47–66 ms | 123–305 ms |
| Keep-awake on (what Tapdeck does while a deck is on screen) | 2 ms | 14 ms | 34 ms |

So with the keep-awake, tap to action should be roughly 20–30 ms p95 for a PC on Wi-Fi and under 15 ms for a PC on Ethernet.

**Real phone (2026-12-15, installed app, PC on a phone hotspot):** Test connection p50 6 ms, p95 22 ms. Taps felt instant. To re-measure: on the phone, open the deck's settings → Test connection (100 round trips, p50 and p95 shown).

## Reconnecting

| Situation | Time to a working deck |
| --- | --- |
| PC app restarted (e2e, `pairing.spec.ts`) | 0.9–1.9 s after the restart began, app start included |
| Server killed and back 3 s later (spike 01) | 1.1 s after it came back |
| Phone locked for a minute, then unlocked | works right away (real phone, 2026-12-15) |

## Setup

| Step | Time | Source |
| --- | --- | --- |
| Install (`Tapdeck-win-Setup.exe`) | 5.7 s | installer smoke test, #11 |
| Tapdeck ready after launch | 0.85 s warm, 5.1 s the very first time (cold disk, antivirus scanning the new files) | installer smoke test |
| Tapdeck ready after launch (dev build) | 0.52 s | `budgets.spec.ts` |
| Open the QR link → paired, deck on screen | 0.37 s | `budgets.spec.ts` |
| Point the camera, tap the link | about 3–4 s | a person; not machine-timed |

## Size

| What | Size |
| --- | --- |
| Installer | 92.7 MB (self-contained .NET runtime) |
| Update (0.1.0 → 0.1.1) | 151 kB delta |
| Phone deck JavaScript | 21 kB gzipped, plus about 70 kB of fonts |

## Still to measure on real hardware

1. The other phone type: one phone is done (p95 22 ms, unlock works); repeat on the other of iPhone or Android.
2. A stopwatch first run on a clean PC: download → install → scan → first press.
3. The screen stays on for a few minutes while the deck is open.
