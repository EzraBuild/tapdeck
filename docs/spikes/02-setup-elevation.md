# Spike 02: setup friction, elevated windows and memory

Issue #3. Run on 2026-12-13 on the dev PC (Windows 11 Pro, Wi-Fi plus two VMware adapters). Code in `src/Tapdeck.Core/Network`, `src/Tapdeck.App/Platform` and `spikes/02-memory`. Run `Tapdeck.exe --diagnose` to see what setup sees on any PC.

## Verdict: go

Each part has a working answer. One finding changes the design: the editor runs in its own process.

## 1. Several network adapters

`NetworkCandidates.Rank` scores every IPv4 address:

| Signal | Score |
| --- | --- |
| Adapter has a default gateway | +100 |
| Wi-Fi or Ethernet | +30 (Ethernet +5 more) |
| Private range (10/8, 172.16/12, 192.168/16) | +20 |
| Name or description looks virtual (VMware, Hyper-V, vEthernet, WSL, Docker, Tailscale, ZeroTier, WireGuard, VPN, ...) | -200 |

Skipped: adapters that are down, loopback, tunnels, link-local (169.254) and IPv6.

On the dev PC:

```text
 150  192.168.1.8     WiFi     gw=192.168.1.1  virtual=False  Wi-Fi (Killer Wi-Fi 6 AX1650i)
-145  192.168.6.1     Ethernet gw=             virtual=True   VMware Network Adapter VMnet1
-145  192.168.234.1   Ethernet gw=             virtual=True   VMware Network Adapter VMnet8
```

**Decision:** the QR code uses the top candidate. The pairing panel has a network picker listing the others, and remembers the choice by adapter ID. Unit tests cover VMware, Hyper-V, Tailscale, Ethernet plus Wi-Fi, and adapters to skip.

## 2. Windows Firewall

What the dev PC showed: Windows Firewall is off for Private and Public (on for Domain), and the Wi-Fi network is marked **Public**. So phones connect here without any rule, and no firewall prompt appeared. The blocked path was tested with unit tests against a fake rule set instead.

How it works:

- `Firewall.Check` reads the active profile, whether the firewall is on, the default inbound action and every rule through the `HNetCfg.FwPolicy2` COM object. No admin rights needed. It took 491 ms on the dev PC, so it runs in the background.
- `Firewall.Evaluate` decides: block rules win, then an allow rule for our exe or port on the active profile, then the profile's default.
- The trap: when Windows shows its own "allow access" prompt, only **Private networks** is ticked. Many home networks are marked Public (the dev PC's is), so the phone stays blocked even after the user clicks Allow. A unit test covers exactly this.

**Decision:**

1. Tapdeck checks the firewall at start and whenever the network changes.
2. If phones would be blocked, the pairing panel says so before the user scans, with one button: **Allow phones on this network**.
3. That button shows one UAC prompt (for Windows' own `netsh`, signed by Microsoft) and adds a rule for `Tapdeck.exe`, TCP 47800, **remote addresses limited to the local subnet**, on Private, Public and Domain. The local-subnet scope is what makes it safe to include Public.
4. A third-party firewall can't be read this way. If the check says "allowed" and the phone still can't connect, the troubleshooting text names third-party firewalls and Wi-Fi client isolation.

## 3. Ports

Finding: another program on the dev PC (a `python.exe`) listens on `127.0.0.1:47801`. Tapdeck's spike bound `0.0.0.0:47801` without any error, and every local connection to `127.0.0.1:47801` went to the other program. Windows lets a specific-address bind sit beside a wildcard bind.

**Decision:**

- The deck server binds `0.0.0.0:47800`. Before binding, Tapdeck checks the active TCP listeners for anyone else on that port (any address) and moves to the next free port if so, then keeps that port.
- The editor API binds `127.0.0.1` on its own port, so it is never reachable from the network. A failed bind there moves to the next port too.

## 4. Elevated windows

`SendInput` gives no error when Windows drops input aimed at a window with a higher integrity level (UIPI).

- `Elevation.GetForegroundTarget()` finds the foreground window's process and reads its integrity level (`OpenProcess` with limited query rights, then `TokenIntegrityLevel`).
- On the dev PC, from a normal (Medium) process: 289 processes Medium, 14 Low, 36 Untrusted, **5 High read successfully**, 175 unreadable (services and protected processes). So an elevated foreground app can be detected.
- A process that can't be queried at all is treated as elevated, unless Tapdeck itself is.

**Decision:** before a hotkey, snippet or macro step, the action engine checks the foreground target. If it's blocked, the action is not sent, and the button shows an error: "<app> runs as administrator. Windows won't let Tapdeck type into it. Run Tapdeck as administrator to control it." The tray menu gets **Restart as administrator**.

## 5. Memory and the PC UI stack

Tray icon (WinForms `NotifyIcon`) plus Kestrel on the LAN, idle for 20 s, workstation GC, concurrent GC off:

| Measure | Value |
| --- | --- |
| Private working set (Task Manager's "Memory") | 8.9 to 10.9 MB |
| Private bytes | 12.7 to 14.1 MB |
| Working set (including shared DLLs) | 52.6 to 55.3 MB |

The budget is under 80 MB: met with room to spare.

With a WebView2 editor window hosted **in the same process**, the working set rose to 72 MB and **did not come back down after the window closed** (the WebView2 and WinForms DLLs stay mapped). That is too close to the budget.

**Decision: the PC UI stack.**

- **Tray process:** WinForms only for the `NotifyIcon` and its menu. No WPF, no WinUI. This keeps it at about 10 MB private.
- **Editor:** a web app (Svelte), served by the tray process on `127.0.0.1`, shown in a **separate process** (`Tapdeck.exe --editor`) that hosts WebView2. Closing the editor ends that process, so it costs nothing when closed. If the WebView2 runtime is missing, the editor opens in the default browser.
- Why not WPF or WinUI 3 (the brief's suggestion): the editor and the phone deck share one renderer, so a key looks identical in both; the editor can be tested in Chrome at every width; WinUI 3 needs the Windows App SDK runtime installed; WPF costs memory in the tray process for no gain.

## Still to verify

- The firewall flow on a PC with Windows Firewall on (the dev PC has it off): Ezra, or CI on a fresh VM in #12.
- Elevated detection against a real admin window (Task Manager "Run as administrator"): needs a UAC click, so it's a manual check in #12.
