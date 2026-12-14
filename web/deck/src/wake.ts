import NoSleep from 'nosleep.js';

/**
 * Keeps the screen on while the deck is open. The Wake Lock API needs HTTPS, which a local
 * IP doesn't have, so this falls back to a muted looping video (spike 01). Must start from a tap.
 */
export class KeepAwake {
  private readonly noSleep = new NoSleep();
  private wanted = false;

  get native(): boolean {
    return 'wakeLock' in navigator;
  }

  get active(): boolean {
    return this.noSleep.isEnabled;
  }

  /** Call from a user gesture. */
  enable(): void {
    this.wanted = true;
    if (this.noSleep.isEnabled) return;
    this.noSleep.enable().catch(() => {
      // Autoplay refused (low power mode on some phones). The settings sheet explains the fallback.
    });
  }

  disable(): void {
    this.wanted = false;
    if (this.noSleep.isEnabled) this.noSleep.disable();
  }

  /** After the page comes back to the foreground, the video or lock must be started again. */
  resume(): void {
    if (this.wanted && !this.noSleep.isEnabled) this.enable();
  }
}
