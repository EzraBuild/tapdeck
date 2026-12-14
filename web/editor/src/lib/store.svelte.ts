import { api, ApiError, type ObsView, type Status } from './api';
import type { Deck, Key, Page } from './model';

export type SaveState =
  | { kind: 'idle' }
  | { kind: 'saving' }
  | { kind: 'saved'; at: number }
  | { kind: 'error'; message: string; errors: string[] };

/** Everything the editor shows, kept in one place. Edits autosave after a short pause. */
class EditorStore {
  deck = $state<Deck | null>(null);
  status = $state<Status | null>(null);
  obs = $state<ObsView | null>(null);
  pageId = $state<string>('');
  /** Folder trail inside the current page, for breadcrumbs. */
  trail = $state<string[]>([]);
  /** Selected slot on the current page; may be empty. */
  selectedSlot = $state<number | null>(null);
  save = $state<SaveState>({ kind: 'idle' });
  loadError = $state<string | null>(null);
  private saveTimer: number | null = null;
  private dirty = false;

  get page(): Page | null {
    const id = this.trail.length ? this.trail[this.trail.length - 1] : this.pageId;
    return this.deck?.pages.find((p) => p.id === id) ?? null;
  }

  get topPages(): Page[] {
    return this.deck?.pages.filter((p) => !p.isFolder) ?? [];
  }

  get selectedKey(): Key | null {
    const page = this.page;
    return page && this.selectedSlot !== null ? (page.keys[this.selectedSlot] ?? null) : null;
  }

  async load(): Promise<void> {
    try {
      const [deck, status, obs] = await Promise.all([api.deck(), api.status(), api.obs()]);
      this.deck = deck;
      this.status = status;
      this.obs = obs;
      if (!deck.pages.some((p) => p.id === this.pageId)) this.pageId = this.topPages[0]?.id ?? '';
      this.loadError = null;
    } catch (e) {
      this.loadError = e instanceof Error ? e.message : String(e);
    }
  }

  async refreshStatus(): Promise<void> {
    try {
      this.status = await api.status();
    } catch {
      // The next change event retries.
    }
  }

  async refreshObs(): Promise<void> {
    try {
      this.obs = await api.obs();
    } catch {
      // The next change event retries.
    }
  }

  /** Reload the deck from the PC unless there are unsaved edits. */
  async refreshDeck(): Promise<void> {
    if (this.dirty || this.save.kind === 'saving') return;
    try {
      this.deck = await api.deck();
    } catch {
      // Keep what we have.
    }
  }

  /** Apply an edit and schedule a save. */
  edit(change: (deck: Deck) => void): void {
    if (!this.deck) return;
    change(this.deck);
    this.dirty = true;
    if (this.saveTimer !== null) window.clearTimeout(this.saveTimer);
    this.saveTimer = window.setTimeout(() => void this.flush(), 400);
  }

  async flush(): Promise<void> {
    if (!this.deck || !this.dirty) return;
    this.saveTimer = null;
    this.dirty = false;
    this.save = { kind: 'saving' };
    try {
      await api.saveDeck($state.snapshot(this.deck) as Deck);
      this.save = { kind: 'saved', at: Date.now() };
    } catch (e) {
      const errors = e instanceof ApiError ? e.errors : [];
      this.save = {
        kind: 'error',
        message: e instanceof Error ? e.message : String(e),
        errors,
      };
    }
  }

  openPage(id: string): void {
    this.pageId = id;
    this.trail = [];
    this.selectedSlot = null;
  }

  openFolder(id: string): void {
    this.trail = [...this.trail, id];
    this.selectedSlot = null;
  }

  upFolder(toDepth: number): void {
    this.trail = this.trail.slice(0, toDepth);
    this.selectedSlot = null;
  }
}

export const store = new EditorStore();
