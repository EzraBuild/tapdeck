# Competition

Checked on 2026-12-13. Prices are US list prices from store pages and vendor sites on that date; regional prices differ.

## Verdict

**Nothing already does exactly this well, so we build.** The space is more crowded than the brief assumed, though:

- **Macro Deck 3** is the strongest product. It is free, open source, has a browser client and live button state. Its browser client is the second-class path: you type the PC's address by hand, there is no QR pairing or per-phone approval, installing it as an app needs HTTPS, and the paid native apps are sold as faster.
- **PocketDeck** (GitHub `KevinPratap/TechDeck`) matches our v1 spec almost line for line: Windows tray app, one-time QR code, a revocable key per phone, OBS live state. It is seven weeks old, has one release with 27 downloads, is built on Electron, and has no auto-update, now-playing or system mic mute.
- At least four other open-source projects (WebDeck, OmniPanel, PhoneDeck, BunDeck) use the "no app, just scan" pitch. **The tweet is not unique any more.** We have to win on what we can measure and show: setup time, tap latency, memory, live state and design.

## The products

| Product | Phone side | Price | Setup | Live state | Notes |
| --- | --- | --- | --- | --- | --- |
| Elgato Stream Deck Mobile | Native app (iOS, Android) | Free with 6 keys. Pro: $2.99/month, $24.99/year or $49.99 lifetime, up to 64 keys | Install app, install Stream Deck on PC, pair | Yes, through Elgato plugins | The reference product. Plugin ecosystem is huge. Subscription is the pain point. |
| Touch Portal | Native app | Free tier with page limits. Pro $13.99 once (plugins, unlimited pages). Second device +$6.99 | Install app on both sides | Yes, through plugins and states | Mature, powerful, dated look. Plugins need Pro. |
| Macro Deck 3 | Browser client (free) or native app (one-time purchase after a 7-day trial) | Free, Apache-2.0 | Install host, type `http://<ip>:<port>` on the phone. Network discovery only in the paid app | Yes: state mapping to variables, OBS variables, label templates | v3.1.2 released 2026-12-10, 2.1k stars, 295k release downloads. Tauri + Angular desktop UI, .NET 10 host. Plugins for OBS (websocket 5), Discord, Spotify, Home Assistant. |
| Deckboard | Native app | Free Android app with ads and a 4x3 grid. PRO removes ads, 5x4 grid ($4.99 on iOS) | Install PC server and phone app | Limited | Wi-Fi or USB (Android). |
| UP Deck | Native app | Free with in-app purchase for the full version | Install app, desktop packager | OBS-focused | OBS controller first, general macros second. |
| KDE Connect | Native app | Free, open source | Install on both sides, pair | No deck state | Not a deck. "Run command" on Windows is unreliable (KDE bugs 486817, 483426). |
| WebDeck | Browser | Free, GPL-3.0 | Unzip, run, scan QR from tray | Partial | 964 stars, 7.7k downloads. Last release v1.8.7 on 2024-09-26: stale. Flask app, no pairing auth found. |
| PocketDeck (TechDeck) | Browser | Free, MIT | Installer, scan one-time QR | Yes (OBS, sliders) | Electron 45, nut-js for keys, a PowerShell helper for audio. 1 star, 27 downloads, unsigned, no auto-update. |
| OmniPanel | Browser | Free, MIT | Installer, open URL, type 6-digit code | Yes (OBS, volume) | Alpha (0.1.0-alpha.5), Rust/Tauri, cross-platform, 160 downloads. |
| BunDeck | Browser, or a real Stream Deck | Free, MIT | Installer, open the LAN URL; no pairing | Yes | Beta, 93 releases, ~150 MB install, ~100 MB idle by its own figures. LAN access has no login. |
| PhoneDeck | Browser (PWA) | Free, MIT | `npx phonedeck` (needs Node.js), scan QR in the terminal | Mic only (not on Windows) | Two commits, one week old. Developer tool, not a consumer app. |

## Where Tapdeck can win

1. **Setup in 10 seconds, measured.** Install, scan, tap. Only PocketDeck and WebDeck come close. Macro Deck's browser path needs a typed address.
2. **Latency as a published number.** Nobody publishes tap-to-action latency. Macro Deck says its paid app is faster than its browser client. We publish p95.
3. **Small and native.** A .NET app under 80 MB idle, against Electron (PocketDeck) and BunDeck's own ~100 MB.
4. **Live state that matters:** system-wide mic mute (no browser competitor has it on Windows), OBS live and recording, now playing with album art.
5. **Design.** Every browser competitor looks like a hobby project. Ours should look like a product.
6. **Pairing done right:** a QR code that carries the pairing token, per-phone revoke, and a PC notification on pairing. Only PocketDeck has the equivalent.

## Risks this check found

- **Copycat risk is high.** The idea is cheap to build and several people are building it right now. Our launch has to lead with numbers and polish, not with "no app".
- **Macro Deck could add QR pairing quickly.** Its 3.x release pace is weekly.
- **Browser limits apply to everyone.** Plain HTTP on a local IP is not a secure context: no service worker, no native Wake Lock, no installable PWA. Macro Deck hit the same wall (it needs HTTPS for PWA install). We work around it rather than avoid it.

## Sources

- Elgato Stream Deck Mobile Pro: https://help.elgato.com/hc/en-us/articles/19662381509261-Stream-Deck-Mobile-Pro and https://apps.apple.com/us/app/id1440014184
- Touch Portal: https://touch-portal.com and https://touch-portal.com/blog/post/tutorials/multiple-devices-upgrade-explained.php
- Macro Deck: https://macro-deck.app, https://macro-deck.app/download, https://github.com/Macro-Deck-App/Macro-Deck and https://newreleases.io/project/github/Macro-Deck-App/Macro-Deck/release/v3.0.0
- Deckboard: https://apps.apple.com/us/app/deckboard-pro-macropad-for-pc/id1586383431 and https://obsproject.com/forum/resources/deckboard.704/
- UP Deck: https://apps.apple.com/us/app/up-deck/id1367176672 and https://obsproject.com/forum/resources/up-deck.665/
- KDE Connect: https://userbase.kde.org/KDE_Connect/Tutorials/Useful_commands, https://bugs.kde.org/show_bug.cgi?id=486817 and https://bugs.kde.org/show_bug.cgi?id=483426
- WebDeck: https://github.com/Lenochxd/WebDeck
- PocketDeck: https://github.com/KevinPratap/TechDeck
- OmniPanel: https://github.com/RealDoc06/OmniPanel
- BunDeck: https://github.com/mikelgmh/BunDeck
- PhoneDeck: https://github.com/howcontent/phonedeck
- Repo stars, releases and download counts: GitHub API, 2026-12-13.
