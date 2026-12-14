# Tapdeck protocol, version 1

How the phone and the PC talk. Source of truth: `src/Tapdeck.Core/Protocol/Messages.cs` and `web/shared/src/protocol.ts`.

## Transport

- The PC listens on **TCP 47800** (or the next free port, then kept) on every adapter.
- The phone loads the deck from `http://<pc>:47800/` and opens a WebSocket to `ws://<pc>:47800/ws`.
- Messages are JSON text frames, at most 4 KB from the phone. Every message has a type in `t`.
- Plain HTTP: the network is local and there is nothing a camera or a login would need a secure context for. See `docs/spikes/01-latency-reconnect.md` for what that costs.

## Rules the server enforces

| Rule | Why |
| --- | --- |
| The `Host` header must be an IP address, `localhost` or this PC's own `<name>.local` | Blocks DNS rebinding from a website the phone visits |
| The WebSocket `Origin` must equal `http://` + `Host` | Only the deck page served by this PC may connect |
| Pairing: 5 attempts a minute per IP. Hello: 20 a minute per IP. Messages: 30 a second per connection (bursts of 60) | Stops guessing and flooding |
| A connection with no message for 30 s is closed | Frees phones that slept without closing |
| Presses before `hello` or `pair` succeed are ignored | Only paired phones can act |
| The phone sends a key ID only | Commands, paths, scripts and snippets never leave the PC |

## Pairing

The QR code holds `http://<pc-ip>:<port>/#pair=<code>`.

- The code is 128 random bits, valid for 10 minutes and **single use**. A new one replaces it after each pairing.
- The fragment (`#...`) never leaves the phone in an HTTP request.

```text
phone                                   PC
  | -- {t:"pair", v:1, code, name} -->   |  check code (constant time), expiry, device limit (20)
  | <-- {t:"paired", device, key} ------ |  key = 256 random bits; the PC stores only SHA-256(key)
  | <-- {t:"welcome", ...} ------------- |  tray notification: "<name> can now control this PC"
```

The phone keeps `device` and `key` in localStorage and in its URL fragment, so a home-screen icon carries them.

Failures come back as `{t:"denied", reason, message}` and the socket closes. `message` is ready to show.

| reason | When |
| --- | --- |
| `code-invalid` | Wrong code, or already used |
| `code-expired` | Older than 10 minutes |
| `too-many` | 20 phones already paired |
| `rate-limited` | Too many attempts |
| `version` | Protocol version mismatch |
| `unknown` | `hello` with a device or key the PC doesn't know (revoked, or data reset) |

## Reconnecting

```text
phone                                         PC
  | -- {t:"hello", v:1, device, key} -->        |
  | <-- {t:"welcome", v, device, deck, states, pc}
```

## Messages from the phone

| t | Fields | Meaning |
| --- | --- | --- |
| `pair` | `v`, `code`, `name` | Pair with the code from the QR code |
| `hello` | `v`, `device`, `key` | Reconnect as a paired phone |
| `press` | `k` (key ID), `s` (sequence) | A key was pressed. Sent on `pointerdown` |
| `ping` | `s` | Heartbeat, every 2 s while the deck is on screen |
| `visible` | `on` | The deck went to the background or came back |

## Messages from the PC

| t | Fields | Meaning |
| --- | --- | --- |
| `welcome` | `v`, `device`, `deck`, `states`, `pc` | Authenticated. Full deck and all key states |
| `paired` | `device`, `key` | Pairing worked. Store these |
| `denied` | `reason`, `message` | Refused. The socket closes |
| `ack` | `s`, `ok`, `error?` | Result of press `s`, sent after the action ran |
| `pong` | `s` | Heartbeat answer |
| `deck` | `deck` | The deck changed in the editor |
| `state` | `states` | Only the keys whose state changed |
| `revoked` | | This phone was removed on the PC. Forget the key |
| `nav` | `page` | Show a page (from a macro) |

### The deck the phone sees

```json
{
  "columns": 3,
  "rows": 4,
  "pages": [
    {
      "id": "home",
      "name": "Home",
      "folder": false,
      "keys": [
        { "id": "mic", "label": "Mic", "icon": "builtin:mic", "color": "#e5484d", "kind": "action" },
        { "id": "tools", "label": "Tools", "icon": "builtin:folder", "kind": "folder", "target": "tools" },
        null
      ]
    }
  ]
}
```

`kind` is `action`, `page`, `folder` or `back`. The phone handles `page`, `folder` and `back` itself and still sends `press`; the PC acks without running anything. Every page has exactly `columns * rows` entries; `null` is an empty slot.

### Key state

Every field is optional; a missing field means "as configured".

| Field | Example |
| --- | --- |
| `on` | Mic muted, OBS live, current scene |
| `disabled` + `reason` | OBS isn't running |
| `label`, `sub` | Track name and artist |
| `image` | `/art/<hash>.jpg`, album art |
| `icon` | `builtin:pause` while music plays |
| `error` | Why the last press failed. Cleared after 8 s or by the next success |

## The editor API

Only on `127.0.0.1:<deck port + 10>`, and only with the cookie set by the URL the tray opens (`/editor/?t=<token>`, a new token every run). Writes from another origin are refused.

| Method and path | Does |
| --- | --- |
| `GET /api/status` | PC name, pairing URL and QR rows, devices (connected or not), networks |
| `POST /api/pairing/refresh` | New pairing code |
| `DELETE /api/devices/{id}` | Revoke a phone. It is disconnected at once |
| `PATCH /api/devices/{id}` | Rename a phone |
| `POST /api/network` | Choose the adapter for the QR code |
| `GET /api/deck`, `PUT /api/deck` | Read or save the full deck. Invalid decks get 422 with the problems |
| `GET /api/events` (WebSocket) | `{t:"changed", topic}` when something changes |
| `POST /api/keys/{id}/test` | Run a key's action now ("Test on this PC") |
| `POST /api/images` | Upload a picture (PNG, JPEG, GIF, BMP; no SVG); stored as a ≤256 px PNG, returns `image:<hash>.png` |
| `POST /api/images/from-app` | Take the icon Windows shows for an app or file |
| `GET /api/obs`, `PUT /api/obs`, `GET /api/obs/scenes`, `GET /api/obs/inputs` | OBS address and password (stored encrypted), status, pickers |
| `POST /api/firewall/allow` | One UAC prompt: allow phones on the local subnet through Windows Firewall |
| `GET /api/settings`, `PATCH /api/settings` | Wi-Fi keep-awake, start with Windows, port, data folder, version |

Key icons: `builtin:<name>` (the shared set), or `image:<sha256 prefix>.png` served at `/img/` (deck port, and the editor port with its cookie). Album art is at `/art/`.
