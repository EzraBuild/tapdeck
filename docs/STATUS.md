# Status

Updated 2026-12-13.

## Done

- Competition check: `docs/COMPETITION.md`. Nothing does exactly this well; the "no app" pitch is crowded.
- Private repo, `v1` milestone and issues #1 to #13.
- #1 Repo, CI, checks and `scripts/merge`.
- #2 Spike: latency and reconnecting. Go. Software path p95 7 ms; PC Wi-Fi is the risk, fixed with a keep-awake. See `docs/spikes/01-latency-reconnect.md`.

## Not done

Issues #3 to #13. Spike #3 (firewall, adapters, elevated windows, memory) is next.

## Risks

- Several open-source projects already pitch "scan a QR code, no app". We must win on measured setup time, latency, memory, live state and design.
- Plain HTTP on a local IP is not a secure context: no service worker, no native Wake Lock, no installable PWA. Wake Lock falls back to a looping video; the home-screen icon survives IP changes only when the phone resolves `.local`.

## What Ezra must do

- Later, on your phones: run the deck's "Test connection" (p95 must be under 50 ms), lock and unlock, and check the screen stays on. Listed in `docs/spikes/01-latency-reconnect.md`.
