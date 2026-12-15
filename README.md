# Tapdeck

Your phone becomes a free Stream Deck for your PC. No app to install.

**[tapdeck-one.vercel.app](https://tapdeck-one.vercel.app)** · [Download for Windows](https://github.com/EzraBuild/tapdeck/releases/latest/download/Tapdeck-win-Setup.exe)

1. Install Tapdeck on Windows. It lives in the system tray.
2. Scan the QR code with any phone. A grid of big buttons opens in the browser.
3. Tap. Mute your mic, switch OBS scenes, open apps, run shortcuts. Keys light up when you're muted, live or recording.

![The deck on a phone](docs/screenshots/deck-390.png)

## What it does

- **Keys:** hotkeys, open apps, files, folders and links, media keys, volume, system-wide mic mute, typed text, commands (defined on the PC only), macros with delays, pages and folders.
- **OBS** (obs-websocket 5): switch scenes, stream, record, mute sources. Keys follow OBS.
- **Live state:** mic muted, OBS live and recording, current scene, now playing with album art, errors on the key that failed.
- **Editor** on the PC: drag-and-drop grid, icons (built-in, uploaded, or the app's own), colours, test a key on the PC. Changes reach the phone at once.
- **Templates:** Streamer, Developer, Meetings, Music.
- **Private:** local network only, one-time QR codes, a key per phone you can revoke, no telemetry.

Install and uninstall: [`docs/INSTALL.md`](docs/INSTALL.md). Measured numbers: [`docs/MEASUREMENTS.md`](docs/MEASUREMENTS.md).

## Development

Needs Windows, the .NET 8 SDK, Node 22.12+ and pnpm 10.

```bash
pnpm install
pnpm build                          # phone deck, editor, landing page
dotnet build Tapdeck.sln            # copies the web builds into the app's wwwroot
src/Tapdeck.App/bin/Debug/net8.0-windows10.0.19041.0/Tapdeck.exe
```

Useful flags: `--headless` (no tray, prints URLs; used by the end-to-end tests), `--demo` (fixed audio and media state for screenshots), `--diagnose` (network, firewall, elevation, audio, now playing), `--data-dir <dir>`.

Checks (CI runs all of them on every PR):

```bash
pnpm typecheck && pnpm lint && pnpm format:check && pnpm test
dotnet build Tapdeck.sln -warnaserror && dotnet format Tapdeck.sln --verify-no-changes && dotnet test Tapdeck.sln
pnpm e2e                            # real app + the Edge that ships with Windows
scripts/package 0.2.0               # installer in releases/
scripts/merge                       # wait for checks, squash-merge, clean up
```

## Layout

```text
src/Tapdeck.Core     protocol, pairing, server, action engine, OBS client, live state, templates (platform-neutral)
src/Tapdeck.App      Windows: tray, SendInput, Core Audio, media session, firewall, editor window, installer hooks
tests/Tapdeck.Tests  xUnit
web/shared           protocol types, key renderer, design tokens (used by deck, editor and site)
web/deck             the phone deck (vanilla TypeScript, iOS 15+ and Android 9+)
web/editor           the PC editor (Svelte 5)
web/site             the landing page (Vercel: main deploys to production, PRs get previews)
e2e                  Playwright end-to-end tests
docs                 brief, protocol, spikes, measurements, competition, status, launch drafts
```

Design decisions are recorded in [`docs/spikes/`](docs/spikes) and the protocol in [`docs/PROTOCOL.md`](docs/PROTOCOL.md).

## License

[MIT](LICENSE). "Stream Deck" is a trademark of Elgato; Tapdeck is not affiliated with Elgato.
