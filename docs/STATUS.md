# Status

Updated 2026-12-14.

## Done

- Competition check: `docs/COMPETITION.md`. Nothing does exactly this well; the "no app" pitch is crowded.
- Private repo, `v1` milestone and issues #1 to #13.
- #1 Repo, CI, checks and `scripts/merge`.
- #2 Spike: latency and reconnecting. Go. Software path p95 7 ms; PC Wi-Fi is the risk, fixed with a keep-awake. See `docs/spikes/01-latency-reconnect.md`.
- #3 Spike: setup friction, elevated windows and memory. Go. Adapter ranking, firewall check with a one-click fix, elevated-window detection. Tray idles at about 10 MB private. Editor runs in its own process. See `docs/spikes/02-setup-elevation.md`.
- #4 PC server and pairing protocol: Kestrel on the LAN for phones and on 127.0.0.1 for the editor, one-time QR codes, per-phone keys (hashed), revoke, tray notification, rate limits, Host and Origin checks, deck backups with recovery. Protocol in `docs/PROTOCOL.md`.
- #5 Phone deck web app: big-button grid with pages and folders, press feedback and Android haptics, keep-awake (video fallback on HTTP), reconnect with heartbeat, `.local` move so home-screen icons survive IP changes, connection test, dark and light themes, every state designed (not paired, pairing, reconnecting, can't reach the PC, denied, removed). End-to-end tests drive the real app in Edge. Screenshots in `docs/screenshots/`.

## Not done

Issues #6 to #13. Next: #6 action engine. Until #6 lands, every press answers "Actions aren't available in this build yet."

## Risks

- The deck is tested in Edge with phone emulation, not yet on a real iPhone or Android phone. iOS 15 is targeted at build time (Safari 15 syntax) but unverified on a device.

- Several open-source projects already pitch "scan a QR code, no app". We must win on measured setup time, latency, memory, live state and design.
- Plain HTTP on a local IP is not a secure context: no service worker, no native Wake Lock, no installable PWA. Wake Lock falls back to a looping video; the home-screen icon survives IP changes only when the phone resolves `.local`.

## What Ezra must do

- Later, on your phones: run the deck's "Test connection" (p95 must be under 50 ms), lock and unlock, and check the screen stays on. Listed in `docs/spikes/01-latency-reconnect.md`.
