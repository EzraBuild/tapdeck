# Tapdeck: your phone is now a Stream Deck

> **Kickoff prompt (paste into Claude Code, opened in this folder):**
> Read CLAUDE.md and PROJECT.md fully. First, check the competition listed in PROJECT.md and write docs/COMPETITION.md. If something already does exactly this well, stop and tell me. Otherwise, set up the private repo and CI as CLAUDE.md says, turn the v1 scope into GitHub issues, and do the risk spikes first. If a spike shows the idea can't work well, stop and tell me. If not, build v1 issue by issue, following every rule. When v1 is done, give me a short report.

## The idea

1. Install Tapdeck on Windows. It lives in the system tray and shows a QR code.
2. Scan the QR code with any phone, old or new. A grid of big buttons opens in the browser; add it to the home screen.
3. Tap a button and something happens on the PC instantly: mute your mic, switch an OBS scene, open an app, run a shortcut, play or pause music.

The buttons show live state, for example a red mic when you're muted.

## Who it's for and the pain

Streamers, developers, designers, people in lots of meetings, anyone with an old phone in a drawer. A Stream Deck costs about $150. Phone apps that do this ask for subscriptions or installs, or look dated.

## The hook (one tweet)

"Turn your old phone into a free Stream Deck in 10 seconds. No app, just scan a QR code."

## Competition (check first and write docs/COMPETITION.md)

These need checking:
- Elgato Stream Deck Mobile (subscription model?)
- Touch Portal (freemium, needs an app)
- Macro Deck (open source)
- Deckboard
- UP Deck
- KDE Connect

**Our angle:** no phone app, 10-second setup, a beautiful UI, live state on buttons, and very low latency.

## v1 scope

1. **Pairing.** The QR code holds the PC's local IP, port and a pairing token. Only paired devices can connect. Each device can be revoked. When a new device pairs, the PC shows a notification.
2. **Phone deck (web app).**
   - A big-button grid (3x4 to 5x6) with pages and folders.
   - Visual press feedback, plus haptics on Android.
   - Keep the screen awake (Wake Lock). Reconnect automatically.
   - Works on iOS 15+ and Android 9+.
3. **Actions.**
   - Hotkey.
   - Open an app, file, folder or URL.
   - Media keys and volume.
   - System-wide mic mute (Core Audio) and speaker mute.
   - Type a text snippet.
   - Run a script or command (only defined on the PC; the phone sends a button ID, never a command).
   - Multi-step macros with delays.
   - Switch page.
   - OBS: switch scene, start or stop streaming and recording, mute a source (obs-websocket v5).
   - Now playing: track name and album art on the button (Windows media session API).
4. **Live state on buttons:** mic muted, OBS live or recording, now playing, and errors shown on the button.
5. **Editor on the PC.** A drag-and-drop grid. Pick an action, icon (built-in set, upload or extracted from the app), label and colour. Changes appear live on the phone.
6. **Templates:** Streamer, Developer (git pull, run tests, open repo), Meetings (mute, camera, leave) and Music.
7. **Installer** with auto-update, starting with Windows, plus a tray menu.

## Not in v1

macOS and Linux versions (v2), remote access over the internet, profiles that switch automatically with the active app (v1.5), and a plugin marketplace.

## Stack (suggested; check current docs)

- **PC app:** C# .NET 8, matching Ebb and Tidal's UI stack (WinUI 3 or WPF). Use Tauri instead if the spike shows it's clearly better.
- **Inside the PC app:**
  - an embedded Kestrel server for the web app and a WebSocket;
  - SendInput for hotkeys;
  - NAudio or the Core Audio API for audio;
  - the media session API for now playing;
  - an obs-websocket client.
- **Phone side:** a tiny Svelte or vanilla web app that loads instantly. Plain HTTP on the local network is fine, since there's no camera.
- **Installer:** Velopack or MSIX.

## Hard parts (spike these first)

1. **Latency:** tap to action under 50 ms (p95) on the local network.
2. **Reconnecting:** when the phone sleeps or wakes, or the PC's IP changes.
3. **Setup friction:** the Windows Firewall prompt on first run, and PCs with several network adapters (pick the right IP, or show a list).
4. **Elevated windows:** SendInput can't reach apps running as administrator unless Tapdeck is elevated too. Detect this and explain it.

## States and edge cases

- The PC is asleep.
- The phone is on a different network.
- Two phones on the same deck.
- An action fails (show it on the phone's button).
- The target app isn't installed.
- OBS isn't running (grey out the button and explain why).
- The deck config is corrupted (back it up automatically).

## Privacy and security

- Local network only.
- Pairing tokens, with revoke.
- Actions are defined only on the PC.
- Rate limiting.
- No telemetry by default.

## Performance budgets

- Tap to action under 50 ms (p95).
- The PC app uses under 80 MB of RAM and near-zero CPU when idle.
- The phone page loads in under 1 second on the local network.

## Launch kit (drafts only, in docs/launch/)

- A 15-second video: an old phone becomes a Stream Deck and switches OBS scenes.
- A Show HN post.
- Reddit posts for r/Twitch, r/obs, r/streaming and r/Windows11. Check each subreddit's rules.
- Product Hunt copy and an X post.

## Definition of done

- Setup takes 10 seconds or less (measured).
- Latency budget met.
- All v1 actions work.
- Templates ship.
- The installer is signed, or docs explain the SmartScreen warning.
- Tests pass: unit tests for the action engine and protocol, end-to-end tests for pairing.
- docs/STATUS.md current.

## Works well with

Hush (meeting controls) and lenso (camera controls). Plan buttons for both.

## Suggested v1 issues (in order)

1. Repo, CI, checks and `scripts/merge`.
2. Spike: latency and reconnecting.
3. PC server and pairing protocol.
4. Phone deck web app.
5. Action engine (hotkey, open, media, audio, snippet, script, macro).
6. OBS integration.
7. Live state and now playing.
8. Editor UI.
9. Templates.
10. Installer, auto-update and tray.
11. Tests.
12. Landing page, README and launch kit drafts.
