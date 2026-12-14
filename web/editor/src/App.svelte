<script lang="ts">
  import { onChanges } from './lib/api';
  import { store } from './lib/store.svelte';
  import DeckView from './views/DeckView.svelte';
  import ObsView from './views/ObsView.svelte';
  import PhonesView from './views/PhonesView.svelte';
  import SettingsView from './views/SettingsView.svelte';
  import TemplatesView from './views/TemplatesView.svelte';

  type View = 'deck' | 'pair' | 'obs' | 'templates' | 'settings';
  const VIEWS: { id: View; num: string; label: string }[] = [
    { id: 'deck', num: '01', label: 'Deck' },
    { id: 'pair', num: '02', label: 'Phones' },
    { id: 'obs', num: '03', label: 'OBS' },
    { id: 'templates', num: '04', label: 'Templates' },
    { id: 'settings', num: '05', label: 'Settings' },
  ];

  const fromHash = (): View => {
    const h = location.hash.replace('#', '');
    return VIEWS.some((v) => v.id === h) ? (h as View) : 'deck';
  };
  let view = $state<View>(fromHash());

  $effect(() => {
    const onHash = () => (view = fromHash());
    window.addEventListener('hashchange', onHash);
    void store.load();
    const stop = onChanges((topic) => {
      if (topic === 'deck') void store.refreshDeck();
      if (topic === 'obs') void store.refreshObs();
      if (['phones', 'devices', 'pairing', 'reconnected'].includes(topic))
        void store.refreshStatus();
      if (topic === 'reconnected') void store.refreshDeck();
    });
    const beforeUnload = () => void store.flush();
    window.addEventListener('beforeunload', beforeUnload);
    return () => {
      window.removeEventListener('hashchange', onHash);
      window.removeEventListener('beforeunload', beforeUnload);
      stop();
    };
  });

  const connected = $derived(store.status?.devices.filter((d) => d.connected).length ?? 0);
  const saveText = $derived(
    store.save.kind === 'saving'
      ? 'Saving…'
      : store.save.kind === 'saved'
        ? 'Saved'
        : store.save.kind === 'error'
          ? 'Not saved'
          : '',
  );
</script>

<div class="shell">
  <header class="top">
    <a class="brand" href="#deck" aria-label="Tapdeck editor">
      <svg width="18" height="18" viewBox="0 0 32 32" aria-hidden="true">
        <rect x="2" y="2" width="13" height="13" rx="2" fill="currentColor" />
        <rect x="17" y="2" width="13" height="13" rx="2" fill="var(--accent)" />
        <rect x="2" y="17" width="13" height="13" rx="2" fill="currentColor" />
        <rect x="17" y="17" width="13" height="13" rx="2" fill="currentColor" />
      </svg>
      <span>Tapdeck</span>
      <span class="td-label">Editor</span>
    </a>
    <div class="status">
      {#if saveText}
        <span class="chip" data-kind={store.save.kind} role="status">{saveText}</span>
      {/if}
      <a class="chip" href="#pair" data-kind={connected > 0 ? 'ok' : 'off'}>
        <span class="chip__dot" aria-hidden="true"></span>
        {connected}
        {connected === 1 ? 'phone' : 'phones'} connected
      </a>
      {#if store.obs?.usedByDeck}
        <a class="chip" href="#obs" data-kind={store.obs.connection === 'Connected' ? 'ok' : 'bad'}>
          <span class="chip__dot" aria-hidden="true"></span> OBS
        </a>
      {/if}
    </div>
    <a class="btn btn--primary btn--small" href="#pair">Connect a phone</a>
  </header>

  <nav class="rail" aria-label="Sections">
    {#each VIEWS as v (v.id)}
      <a class="rail__item" href={`#${v.id}`} aria-current={view === v.id ? 'page' : undefined}>
        <span class="rail__num">{v.num}</span>{v.label}
      </a>
    {/each}
    <div class="rail__foot">
      {#if store.status}
        <span class="td-label">{store.status.pc.name}</span>
        <span class="mono small">{store.status.pc.localName}:{store.status.pc.port}</span>
      {/if}
    </div>
  </nav>

  <main class="content">
    {#if store.loadError}
      <div class="fatal" role="alert">
        <span class="td-label">Can't load</span>
        <p>{store.loadError}</p>
        <button type="button" class="btn" onclick={() => store.load()}>Try again</button>
      </div>
    {:else if !store.deck}
      <div class="fatal" aria-busy="true"><span class="td-label">Loading…</span></div>
    {:else}
      {#if store.status?.deckLoad === 'RecoveredFromBackup' || store.status?.deckLoad === 'CorruptNoBackup'}
        <div class="banner" role="alert">
          {store.status.deckLoad === 'RecoveredFromBackup'
            ? 'Your deck file was damaged, so Tapdeck restored the newest backup.'
            : 'Your deck file was damaged and no backup could be read, so Tapdeck started a new deck.'}
          The damaged file is kept at <span class="mono">{store.status.corruptCopy}</span>.
        </div>
      {/if}
      {#if store.save.kind === 'error'}
        <div class="banner banner--error" role="alert">
          <strong>Not saved.</strong>
          {store.save.errors.length ? store.save.errors.join(' ') : store.save.message}
        </div>
      {/if}
      {#if view === 'deck'}<DeckView />{/if}
      {#if view === 'pair'}<PhonesView />{/if}
      {#if view === 'obs'}<ObsView />{/if}
      {#if view === 'templates'}<TemplatesView />{/if}
      {#if view === 'settings'}<SettingsView />{/if}
    {/if}
  </main>
</div>
