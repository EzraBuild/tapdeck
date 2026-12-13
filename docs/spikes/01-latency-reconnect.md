# Spike 01: latency and reconnecting

Issue #2. Run on 2026-12-13. Harness in `spikes/01-latency/`.

## Verdict: go

The software path is far inside the budget. The network is the only part that can blow it, and only on a PC that is on noisy Wi-Fi. A keep-awake trick brings that back inside the budget. The real phone number still has to be confirmed on Ezra's phone (see the last section).

## Setup

- PC: Windows 11 Pro, .NET 8.0.411, on Wi-Fi (192.168.1.8). Also has two VMware adapters.
- Server: Kestrel `CreateSlimBuilder`, one WebSocket at `/ws`. On `press` it parses the JSON, calls `SendInput` (F24 down and up, a key nothing uses), and replies with an `ack`.
- Clients: Node 24's built-in WebSocket (`rtt.mjs`), and Chrome on the same PC (`index.html`).
- Each run: 1000 taps, one at a time, 5 ms apart.

No phone was available to this session, so the phone's Wi-Fi hop is estimated from the PC's own Wi-Fi measurements.

## Numbers

### Software path (server plus TCP stack), native client

| Path | RTT p50 | RTT p95 | RTT p99 | Server time p50 | Server time p95 |
| --- | --- | --- | --- | --- | --- |
| `ws://192.168.1.8` (LAN address) | 2.4 ms | 7.1 ms | 12.3 ms | 1.5 ms | 6.0 ms |
| `ws://127.0.0.1` | 2.7 ms | 7.9 ms | 15.7 ms | 1.6 ms | 4.4 ms |

Server time is from "message received" to "SendInput returned", and most of it is `SendInput` itself. `SendInput` waits for any low-level keyboard hooks other apps have installed, so this number depends on the PC.

### Chrome on the same PC

| Run | RTT p50 | RTT p95 | RTT p99 | Max |
| --- | --- | --- | --- | --- |
| Background tab | 3.1 ms | 19.1 ms | 52.2 ms | 651 ms |
| Manual taps (pointerdown to handler) | input lag 1.1 to 2.1 ms | | | |

The tab was in a background window, so Chrome throttled it. The tail is the browser being throttled, not the server.

### The network: the PC's Wi-Fi

Ping to the router (192.168.1.1), 150 to 200 pings each:

| Condition | p50 | p95 | p99 | Max |
| --- | --- | --- | --- | --- |
| Idle, run 1 | 4 ms | 66 ms | 123 ms | 348 ms |
| Idle, run 2 | 5 ms | 47 ms | 305 ms | 384 ms |
| 1-byte UDP to the router every 100 ms | 4 ms | 24 ms | 95 ms | 103 ms |
| 1-byte UDP to the router every 50 ms | 2 ms | 14 ms | 34 ms | 53 ms |

The tail comes from the PC's Wi-Fi adapter dozing between packets: the router holds frames for it until it wakes. A little outgoing traffic keeps it awake.

## Budget

Tap to action = phone sends (uplink, not delayed by the phone's power saving) + router to PC + server.

| PC connection | Estimated tap-to-action p95 |
| --- | --- |
| Ethernet | under 15 ms |
| Wi-Fi, keep-awake on | about 20 to 30 ms |
| Wi-Fi, idle | about 50 to 70 ms: over budget |

## Decisions

1. **Act on `pointerdown`**, not `click`. No 300 ms delay, no waiting for the finger to lift. Show press feedback locally at once; never wait for the ack to draw it.
2. **Wi-Fi keep-awake.** While at least one deck is connected and on screen, and the PC's active adapter is Wi-Fi, the PC sends a 1-byte UDP packet to the default gateway every 50 ms. It stops when no deck is visible. Setting to turn it off.
3. **Built-in latency test.** The deck gets a "Test connection" screen that runs 200 pings and shows p50 and p95 with a plain verdict. This is how we verify on real phones, and how users diagnose bad Wi-Fi.
4. **Ack after the action**, with success or failure, so the button can show errors.

## Reconnecting

What the spike showed:

- Server killed: the page sees the close at once. Restarted 3 s later: reconnected 1.1 s after the server came back.
- On Windows, a connection to a closed port takes about 2 s to fail because Windows retries the SYN after a reset. Phones fail at once, so this only affects testing on the PC.
- **Heartbeat false alarms.** A background tab runs timers about once a minute, so "time since the last pong" grew past the limit and the page dropped a healthy socket every minute.
- A tap whose socket closed never got an answer. Pending taps must fail when the socket closes.

The design:

| Situation | What happens |
| --- | --- |
| Socket closes while the deck is on screen | Retry at once, then 250 ms, 500 ms, 1 s, then every 2 s. The deck shows "Reconnecting" after 1 s, not before. |
| Deck goes to the background | Stop the heartbeat and retries. iOS freezes the page anyway. |
| Deck comes back on screen | Send a ping at once. No pong within 1 s, or the socket is not open: reconnect now. |
| Heartbeat | Ping every 2 s while visible. The socket is dead only if a ping sent at least 3 s ago got no pong. Judge from when the ping was sent, never from when the last pong arrived. |
| Server side | Close sockets with no message for 30 s. |
| Tap while disconnected | Never queued for later (a late "mute" is worse than none). The button shakes and says "Offline". |
| Pending taps when the socket closes | Fail at once and show on the button. |

### When the PC's IP address changes

The page itself is served by the PC, and plain HTTP gets no service worker, so a home-screen icon that points at an old IP cannot even load. Findings:

- Windows answers mDNS for its own name: a query for `ibxbit.local` on the Wi-Fi interface returned only `192.168.1.8` (not the VMware addresses). The built-in "mDNS (UDP-In)" firewall rule is on for every profile.
- iOS resolves `.local` names. Older Android versions may not.

So:

1. The QR code uses the IP address, which works on every phone.
2. After the deck loads, it tries `http://<pc-name>.local:<port>/api/ping`. If that answers, the deck moves itself to the `.local` address (carrying its pairing through the URL fragment, which never leaves the phone) **before** the user adds it to the home screen. That icon then survives IP changes.
3. If `.local` doesn't work on that phone, the deck stays on the IP. When the IP changes, the PC shows a new QR code and the docs suggest a DHCP reservation.
4. A fixed default port (47800), so the address stays the same across restarts. If it's taken, pick another and keep it.

## Keeping the screen awake

- Plain HTTP on a local IP is not a secure context: `isSecureContext` is false, `navigator.wakeLock` and `serviceWorker` are missing (checked in Chrome). `navigator.vibrate` is present.
- Plan: use the Wake Lock API when it exists, otherwise fall back to a muted, looping, inline video started on the first tap (the NoSleep technique). It can't be verified here. The deck explains the fallback ("If your screen still turns off, set Auto-Lock to Never while you use Tapdeck").
- Later (v2): HTTPS through a domain that resolves to local IPs (the Plex approach) would unlock Wake Lock, a service worker and a real PWA. It needs a domain, a DNS service and a certificate per user, so it's out of v1.

## Still to verify on a real phone (Ezra)

1. Run the deck's "Test connection" on an iPhone and an Android phone, with the PC on Wi-Fi: p95 must be under 50 ms.
2. Lock the phone for a minute, unlock: the deck must be usable within 1 s.
3. Check that the screen stays on with the video fallback on iOS and Android.
4. Check whether the `.local` move happens on your phones.
