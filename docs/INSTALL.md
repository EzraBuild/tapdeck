# Installing Tapdeck

## Install

1. Download `Tapdeck-win-Setup.exe`.
2. Run it. It installs for your user only (no admin), into `%LocalAppData%\Tapdeck`, and adds Tapdeck to the Start menu.
3. Tapdeck starts in the system tray. Click its icon and scan the QR code with your phone.

Requirements: Windows 10 (2004) or Windows 11, 64-bit. Nothing else: the .NET runtime is included.

### "Windows protected your PC"

The installer isn't code-signed yet, so Microsoft Defender SmartScreen shows a blue warning the first time. To continue: **More info → Run anyway**. Signing needs a certificate (see "Signing" below); until then every new release shows this once per PC.

### Windows Firewall

Phones must reach Tapdeck on TCP port 47800. If Windows Firewall would block them, Tapdeck says so in a notification and on the "Connect a phone" screen, with one button: **Allow phones on this network**. Windows asks once for permission, and the rule only lets in devices on your local network.

If your Wi-Fi is marked **Public** in Windows, the usual "allow access" prompt only opens Private networks. Use Tapdeck's button instead, or mark the network Private in Settings → Network & internet → Wi-Fi.

## Start with Windows

On by default for the installed app. Change it from the tray menu: **Start with Windows**.

## Updates

Tapdeck checks for updates when it starts and every 6 hours, downloads them in the background (usually a small delta), and offers **Restart to update** in the tray. If you don't restart, the update is installed the next time Tapdeck starts.

## Uninstall

Settings → Apps → Installed apps → Tapdeck → Uninstall. This removes the app, its shortcut and the start-with-Windows entry. Your deck and paired phones stay in `%AppData%\Tapdeck`, so a reinstall picks up where you left off. Delete that folder to remove everything.

## For developers

```bash
scripts/package 0.2.0            # builds releases/Tapdeck-win-Setup.exe and the update packages
TAPDECK_UPDATE_URL=C:\path\to\releases   # point an installed copy at a local feed to test updates
```

### Signing

`scripts/package` signs every file when `SIGN_PARAMS` holds signtool arguments, for example:

```bash
SIGN_PARAMS='/fd sha256 /f C:\certs\tapdeck.pfx /p <password> /tr http://timestamp.digicert.com /td sha256' scripts/package 0.2.0
```

Keep the certificate and password out of the repo (see `.env.example`). An EV certificate or Azure Artifact Signing builds SmartScreen reputation fastest.
