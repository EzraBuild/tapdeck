# Show HN (draft)

**Title:** Show HN: Tapdeck – turn an old phone into a Stream Deck, no app (Windows)

**URL:** the landing page (or the GitHub repo, once public)

**Text:**

I had a drawer of old phones and wanted a Stream Deck without paying $150 or a subscription. Tapdeck is a small Windows tray app: scan its QR code with any phone and a grid of big buttons opens in the phone's browser. Nothing is installed on the phone.

Keys can press hotkeys, open apps or links, mute every microphone at once (Core Audio, so it works in Zoom, Teams, Meet and Discord), control OBS through obs-websocket 5, type snippets, run commands defined on the PC, and run macros. Keys show live state: the mic key turns red when you're muted, the OBS keys light up when you're live, the now-playing key shows the album art.

Some details that might interest HN:

- The phone only sends a key ID over a WebSocket. Commands never leave the PC. Pairing uses a one-time QR code; each phone gets its own key that you can revoke.
- It's plain HTTP on the LAN, which isn't a secure context: no Wake Lock API, no service worker. The deck falls back to a muted looping video to keep the screen on, and moves itself to the PC's mDNS name (`pc.local`) when the phone can resolve it, so a home-screen icon survives the PC's IP changing.
- Wi-Fi adapters doze between packets, which added up to 66 ms p95 on my laptop. While a deck is on screen, Tapdeck sends a 1-byte packet to the router every 50 ms, which brought that to 14 ms. Tap to action on the PC itself is about 5 ms p95.
- .NET 8 tray app (about 22 MB idle), Svelte editor in a WebView2 window that runs as its own process so closing it frees everything, vanilla TypeScript deck (21 kB gzipped).

It's Windows only for now. The installer isn't signed yet, so SmartScreen warns once. I'd love feedback on what keys you'd want on day one.
