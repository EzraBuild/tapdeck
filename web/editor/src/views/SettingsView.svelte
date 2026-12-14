<script lang="ts">
  import { api, type SettingsView } from '../lib/api';
  import { applyTheme, currentTheme, type Theme } from '../lib/theme';

  let settings = $state<SettingsView | null>(null);
  let error = $state<string | null>(null);
  let theme = $state<Theme>(currentTheme());

  $effect(() => {
    api
      .settings()
      .then((s) => (settings = s))
      .catch((e) => (error = e instanceof Error ? e.message : String(e)));
  });

  async function update(patch: Partial<SettingsView>) {
    error = null;
    try {
      settings = await api.saveSettings(patch);
    } catch (e) {
      error = e instanceof Error ? e.message : String(e);
    }
  }
</script>

<div class="settings">
  <header class="head">
    <span class="td-label">05 · Settings</span>
    <h1 class="headline">Settings</h1>
  </header>

  <section class="section">
    <h2 class="h2"><span class="td-label">01</span> Look</h2>
    <div class="segmented" role="radiogroup" aria-label="Editor theme">
      {#each [['dark', 'Dark'], ['light', 'Light'], ['system', 'System']] as const as [value, label] (value)}
        <button
          type="button"
          role="radio"
          aria-checked={theme === value}
          onclick={() => {
            theme = value;
            applyTheme(value);
          }}
        >
          {label}
        </button>
      {/each}
    </div>
    <p class="hint">The phone has its own theme setting, in the deck's settings sheet.</p>
  </section>

  {#if settings}
    <section class="section">
      <h2 class="h2"><span class="td-label">02</span> Speed</h2>
      <label class="toggle">
        <input
          type="checkbox"
          role="switch"
          checked={settings.wifiKeepAwake}
          onchange={(e) => update({ wifiKeepAwake: (e.currentTarget as HTMLInputElement).checked })}
        />
        <span class="toggle__track" aria-hidden="true"></span>
        <span>Keep this PC's Wi-Fi awake while a deck is on screen</span>
      </label>
      <p class="hint">
        Wi-Fi adapters doze between packets, which can delay a tap by 50 ms or more. While a phone
        shows the deck, Tapdeck sends a tiny packet to your router 20 times a second to keep the
        adapter awake. It stops when no deck is on screen. Has no effect on Ethernet.
      </p>
    </section>

    <section class="section">
      <h2 class="h2"><span class="td-label">03</span> This PC</h2>
      <dl class="kv">
        <dt class="td-label">Phone port</dt>
        <dd class="mono">{settings.deckPort}</dd>
        <dt class="td-label">Data folder</dt>
        <dd class="mono">{settings.dataDir}</dd>
        <dt class="td-label">Deck backups</dt>
        <dd class="mono">{settings.backups} kept, newest first, in the data folder</dd>
        <dt class="td-label">Version</dt>
        <dd class="mono">{settings.version}</dd>
      </dl>
    </section>
  {/if}
  {#if error}<p class="error pad" role="alert">{error}</p>{/if}
</div>

<style>
  .settings {
    display: grid;
    align-content: start;
  }

  .head {
    padding: 32px 32px 20px;
    border-bottom: 1px solid var(--line);
  }

  .headline {
    margin: 10px 0 0;
    font-size: 34px;
    font-weight: 600;
    letter-spacing: -0.03em;
  }

  .section {
    display: grid;
    gap: 12px;
    max-width: 680px;
    padding: 22px 32px;
    border-bottom: 1px solid var(--line);
  }

  .h2 {
    display: flex;
    gap: 10px;
    align-items: baseline;
    margin: 0;
    font-size: 16px;
    font-weight: 600;
  }

  .kv {
    display: grid;
    grid-template-columns: 140px 1fr;
    gap: 10px 16px;
    margin: 0;
  }

  .kv dd {
    margin: 0;
    font-size: 13px;
    word-break: break-all;
  }

  .pad {
    padding: 0 32px;
  }

  @media (max-width: 760px) {
    .head,
    .section {
      padding-left: 20px;
      padding-right: 20px;
    }

    .kv {
      grid-template-columns: 1fr;
    }
  }
</style>
