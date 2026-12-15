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
- #6 Action engine: hotkeys (SendInput, Win+L locks the PC), open app/file/folder/URL, media keys, system-wide mic mute (every active mic; unmute restores only the mics Tapdeck muted) and speaker mute and volume (Core Audio), text snippets (Unicode, any language), scripts (cmd or PowerShell, hidden, timeout, last error line on the key), macros with delays. Refuses to type into admin windows and says why. Verified end to end on this PC.
- #7 OBS integration (obs-websocket v5): switch scene, start/stop/toggle stream and recording, mute a source. Reconnects by itself; OBS keys are greyed out with the reason (not running, WebSocket off, wrong or missing password) and lit for live, recording, current scene and muted source. Password stored encrypted (DPAPI). Tapdeck only connects to OBS when the deck has OBS keys. Tested against a fake OBS server that follows the published protocol.
- #8 Live state and now playing: mic and speaker keys light up when muted (changes made anywhere in Windows show at once), volume keys show the level, play/pause shows Pause while playing, the now-playing key shows track, artist and album art (Windows media session, 256 px JPEG). Errors show on keys (#4). `--demo` gives fixed state for screenshots so they never show what plays on the PC.
- #9 Editor UI (Svelte, in its own WebView2 window process, dark title bar; falls back to the browser): numbered rail (Deck, Phones, OBS, Templates, Settings), pages and folders, drag-and-drop grid (Alt+arrows on the keyboard), inspector for label, colour, icon (built-in, upload, or the app's own icon) and every action type, hotkey recorder, macro steps, Test on this PC, autosave with errors shown. Phones: QR code, network picker, firewall check with a one-click fix, paired phones with rename and remove. OBS settings. Settings, including the Wi-Fi keep-awake (spike 01) that now runs while a deck is on screen.
- #10 Templates: Streamer (OBS live, record, scenes, sources, lights follow OBS), Developer (git pull, git status, tests, open repo, editor shortcuts), Meetings (mute every app at once, Teams/Zoom/Meet folders with each app's camera, raise hand and leave), Music (now playing, transport, volume presets). Add as a page or replace the deck. lenso camera folder (start, stop, lens, zoom) through lenso's local API; Hush works with the Mute key because both use the system microphone.
- #11 Installer, auto-update and tray: Velopack installer (per user, no admin, self-contained, 92.7 MB), Start menu shortcut, start with Windows (per-user Run key through Velopack's launcher), updates from GitHub Releases every 6 hours with small delta packages and "Restart to update", tray menu (status, connect, edit, start with Windows, updates, logs, quit), firewall warning at start. Smoke-tested on this PC: install 5.7 s, ready 0.85 s warm (5.1 s first, cold), idle 21.7 MB in Task Manager (108 MB working set including shared runtime DLLs), 0.1.0 → 0.1.1 update via a 151 kB delta, clean uninstall. Not code-signed: SmartScreen warning documented in `docs/INSTALL.md`.
- #12 Tests and measured budgets: end-to-end tests for pairing (pair, press, one-time QR link, remove a phone from the editor, reconnect after the PC app restarts) and a budgets test that measures setup, page load and 200 real tap-to-action presses. Numbers in `docs/MEASUREMENTS.md`: tap to action p95 4.6–5.1 ms on the PC, page load 57–83 ms, idle 21.7 MB. Totals: 193 .NET tests, 26 web unit tests, 11 end-to-end tests.

## Not done

Issue #13. Next: #13 landing page, README and launch kit drafts. Until #6 lands, every press answers "Actions aren't available in this build yet."

## Risks

- Updates come from GitHub Releases of EzraBuild/tapdeck. The repo is private, so installed copies can't see updates until it's public (they fail quietly and retry).
- The installer is 92.7 MB: the .NET runtime is bundled (with WPF, which can't be stripped safely) plus the Windows SDK projection for now playing.

- The deck is tested in Edge with phone emulation, not yet on a real iPhone or Android phone. iOS 15 is targeted at build time (Safari 15 syntax) but unverified on a device.

- Several open-source projects already pitch "scan a QR code, no app". We must win on measured setup time, latency, memory, live state and design.
- Plain HTTP on a local IP is not a secure context: no service worker, no native Wake Lock, no installable PWA. Wake Lock falls back to a looping video; the home-screen icon survives IP changes only when the phone resolves `.local`.

## What Ezra must do

- Code signing: buy a certificate (or set up Azure Artifact Signing) when you want to remove the SmartScreen warning; `scripts/package` signs when `SIGN_PARAMS` is set (`docs/INSTALL.md`).
- Making the repo public (and publishing a release) is your call; updates start working for installed copies then.

- Templates point at default names: OBS scenes Main, BRB, Ending and sources Mic/Aux, Desktop Audio; the Developer repo path is %USERPROFILE%\code\my-project. Each template says so when added.
- Hush's own hotkey isn't in a template because it's set by the user. If you want one, add a Hotkey key with it.
- When OBS is installed: in OBS, Tools > WebSocket Server Settings > Enable, then put the password in Tapdeck (editor, issue #9). OBS isn't installed on this PC, so it was tested against a protocol-accurate fake, not real OBS.

- Later, on your phones: run the deck's "Test connection" (p95 must be under 50 ms), lock and unlock, and check the screen stays on. Listed in `docs/spikes/01-latency-reconnect.md`.
