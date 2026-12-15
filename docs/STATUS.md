# Status

Updated 2026-12-15. **v1 is built.** All 13 issues in the `v1` milestone are closed.

## Done

- Competition check: `docs/COMPETITION.md`. Nothing does exactly this well; the "no app" pitch is crowded.
- Private repo, CI on every PR (web, .NET, end-to-end in Edge, installer build and smoke test), `scripts/merge`.
- #2 Spike: latency and reconnecting. Go. See `docs/spikes/01-latency-reconnect.md`.
- #3 Spike: setup friction, elevated windows and memory. Go. See `docs/spikes/02-setup-elevation.md`.
- #4 PC server and pairing: one-time QR codes, a hashed key per phone, revoke, pairing notification, rate limits, Host and Origin checks, deck backups with recovery. Protocol in `docs/PROTOCOL.md`.
- #5 Phone deck: pages and folders, press feedback and Android haptics, keep-awake fallback on HTTP, reconnect with heartbeat, `.local` move so home-screen icons survive IP changes, connection test, dark and light themes, every state designed.
- #6 Action engine: hotkeys, open app/file/folder/URL, media keys, system-wide mic mute and speaker mute/volume, text snippets, scripts (defined on the PC only), macros with delays. Refuses to type into admin windows and says why.
- #7 OBS (obs-websocket 5): scenes, stream, record, mute sources; greyed out with the reason when OBS is away; password stored with DPAPI.
- #8 Live state: mic and speaker mute, volume level, OBS live/recording/scene/source, now playing with album art, errors on the key.
- #9 Editor (Svelte in its own WebView2 window): drag-and-drop grid, pages and folders, icons (built-in, upload, the app's own), every action, test on this PC, autosave; Phones (QR, network picker, firewall fix, paired phones), OBS and Settings views; Wi-Fi keep-awake.
- #10 Templates: Streamer, Developer, Meetings, Music; lenso camera folder; Hush works with Mute.
- #11 Installer (Velopack, per user, self-contained), start with Windows, auto-update with small deltas, tray menu, firewall warning. Install guide: `docs/INSTALL.md`.
- #12 Tests and measured budgets: `docs/MEASUREMENTS.md`. 193 .NET tests, 26 web unit tests, 12 end-to-end tests.
- #13 Landing page (`web/site`, shows the real deck), README, launch kit drafts (`docs/launch/`).
- #35 Landing page rebuilt in the house design: live deck with Stream/Meetings/Music/Code tabs and a log of what the PC does, an isometric desk for How it works (Install, Scan, Tap), works-with strip, key cards, the four templates, measured numbers (22 ms from a real phone), the wire format, FAQ. Direct download of the latest installer.

## Definition of done

| Item | Status |
| --- | --- |
| Setup in 10 s or less (measured) | Machine part 0.9 s (app ready + open the link → deck); install 5.7 s once. A stopwatch run with a real phone is still owed. |
| Latency budget | Met on a real phone over Wi-Fi: p50 6 ms, p95 22 ms (target 50 ms). 4.6–5.1 ms on the PC itself. |
| All v1 actions work | Yes, end to end on this PC; OBS against a protocol-accurate fake (OBS isn't installed here). |
| Templates ship | Yes. |
| Installer signed, or SmartScreen explained | Explained (`docs/INSTALL.md`); signing hook ready. |
| Tests pass | Yes, in CI on every PR. |
| `docs/STATUS.md` current | Yes. |

## Not done (out of v1 scope, or needs Ezra)

- macOS and Linux, remote access, per-app profiles, plugin marketplace (v1.5 / v2 per the brief).
- Real-OBS verification and the second phone type (below).
- Public since 2026-12-15 under the MIT license: the repo, and release v0.1.0 on GitHub Releases (installer, portable zip, update feed). The landing page is live at https://tapdeck-one.vercel.app (Vercel Hobby, deploys from `main`; PRs get preview builds). Nothing has been posted.

## Risks

- Tested on one real phone (installed app: pairing, media keys, p95 22 ms, works right away after unlock). Not yet on the other phone type, and iOS 15 specifically is unverified; keeping the screen awake over plain HTTP relies on a video fallback.
- Several open-source projects already pitch "scan a QR code, no app" (PocketDeck, OmniPanel, WebDeck); Macro Deck 3 is strong. We must win on measured setup time, latency, memory, live state and design.
- Ezra's own PC runs a 0.1.1 test build from the installer smoke test, so it ignores 0.1.0 and updates from the next release. Give the next release a version above 0.1.1 (Version in `Directory.Build.props`, the CI smoke test and `scripts/package`).
- Installer is 92.7 MB (bundled .NET runtime incl. WPF, plus the Windows SDK projection for now playing).
- The firewall "blocked" path is unit-tested only: Windows Firewall is off on this PC.

## What Ezra must do

1. **Phones:** done on one phone (2026-12-15). Still nice to have: the other phone type, a check that the screen stays on, and a stopwatch first run.
2. **With OBS installed:** OBS → Tools → WebSocket Server Settings → Enable, paste the password in Tapdeck (03 · OBS), add the Streamer template, rename scenes to yours, try Go live and BRB.
3. **On a PC with Windows Firewall on:** check that the "Phones can't reach this PC yet" warning and the "Allow phones on this network" button work.
4. **Decide:** buy a code-signing certificate (or Azure Artifact Signing) to drop the SmartScreen warning; optionally a custom domain for the landing page (now on tapdeck-one.vercel.app).
5. **Before posting:** confirm each subreddit's rules on its sidebar and message the mods where `docs/launch/reddit.md` says so.
6. Templates use default names (OBS scenes Main, BRB, Ending; sources Mic/Aux, Desktop Audio; repo `%USERPROFILE%\code\my-project`). Hush's own hotkey isn't in a template; add a Hotkey key with it if you want one.
