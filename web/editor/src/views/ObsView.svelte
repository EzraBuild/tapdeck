<script lang="ts">
  import { api } from '../lib/api';
  import { store } from '../lib/store.svelte';

  let url = $state('');
  let password = $state('');
  let busy = $state(false);
  let error = $state<string | null>(null);
  let loadedUrl = $state(false);

  $effect(() => {
    if (store.obs && !loadedUrl) {
      url = store.obs.url;
      loadedUrl = true;
    }
  });

  const obs = $derived(store.obs);
  const label = $derived(
    !obs
      ? ''
      : obs.connection === 'Connected'
        ? 'Connected'
        : obs.connection === 'Off'
          ? 'Not in use'
          : obs.connection === 'Connecting'
            ? 'Connecting'
            : 'Not connected',
  );

  async function save(body: { url?: string; password?: string; clearPassword?: boolean }) {
    busy = true;
    error = null;
    try {
      store.obs = await api.saveObs(body);
      password = '';
    } catch (e) {
      error = e instanceof Error ? e.message : String(e);
    } finally {
      busy = false;
    }
  }
</script>

{#if obs}
  <div class="obs">
    <header class="head">
      <span class="td-label">03 · OBS Studio</span>
      <h1 class="headline">Switch scenes and go live <span class="dim">from your phone.</span></h1>
      <div class="state">
        <span
          class="dot"
          data-kind={obs.connection === 'Connected'
            ? 'ok'
            : obs.connection === 'Off'
              ? 'off'
              : 'bad'}
          aria-hidden="true"
        ></span>
        <span class="mono">{label}</span>
        {#if obs.connection === 'Connected'}
          <span class="mono dim">
            · {obs.streaming ? 'Live' : 'Not live'} · {obs.recording
              ? 'Recording'
              : 'Not recording'}{obs.currentScene ? ` · ${obs.currentScene}` : ''}
          </span>
        {/if}
      </div>
      {#if obs.problem && obs.connection !== 'Off'}<p class="problem">{obs.problem}</p>{/if}
      {#if !obs.usedByDeck}
        <p class="hint">
          Tapdeck connects to OBS only when your deck has OBS keys. Add one from the deck, or use
          the Streamer template.
        </p>
      {/if}
    </header>

    <form
      class="form"
      onsubmit={(e) => {
        e.preventDefault();
        void save({ url, password: password || undefined });
      }}
    >
      <ol class="steps">
        <li><span class="num">01</span> In OBS, open Tools › WebSocket Server Settings.</li>
        <li>
          <span class="num">02</span> Tick "Enable WebSocket server", then "Show Connect Info".
        </li>
        <li><span class="num">03</span> Copy the port and password here.</li>
      </ol>
      <label class="field">
        <span class="td-label">Address</span>
        <input
          class="input mono"
          bind:value={url}
          spellcheck="false"
          required
          pattern="wss?://.+"
        />
      </label>
      <label class="field">
        <span class="td-label">Password {obs.hasPassword ? '(saved, encrypted)' : ''}</span>
        <input
          class="input mono"
          type="password"
          bind:value={password}
          autocomplete="off"
          placeholder={obs.hasPassword ? 'Leave empty to keep it' : 'From "Show Connect Info"'}
        />
      </label>
      <div class="buttons">
        <button type="submit" class="btn btn--primary" disabled={busy}>Save and connect</button>
        {#if obs.hasPassword}
          <button
            type="button"
            class="btn btn--ghost"
            disabled={busy}
            onclick={() => save({ clearPassword: true })}
          >
            Forget password
          </button>
        {/if}
      </div>
      {#if error}<p class="error" role="alert">{error}</p>{/if}
    </form>
  </div>
{/if}

<style>
  .obs {
    display: grid;
    align-content: start;
  }

  .head {
    padding: 32px;
    border-bottom: 1px solid var(--line);
  }

  .headline {
    margin: 10px 0 16px;
    font-size: 34px;
    font-weight: 600;
    line-height: 1.08;
    letter-spacing: -0.03em;
    max-width: 640px;
  }

  .state {
    display: flex;
    align-items: center;
    gap: 8px;
    flex-wrap: wrap;
    font-size: 13px;
  }

  .dot {
    width: 7px;
    height: 7px;
    background: var(--faint);
  }

  .dot[data-kind='ok'] {
    background: var(--ok);
  }

  .dot[data-kind='bad'] {
    background: var(--danger);
  }

  .problem {
    margin: 12px 0 0;
    color: var(--warn);
    line-height: 1.5;
  }

  .form {
    display: grid;
    gap: 14px;
    max-width: 560px;
    padding: 24px 32px;
  }

  .steps {
    margin: 0 0 6px;
    padding: 0;
    list-style: none;
    border-top: 1px solid var(--line);
  }

  .steps li {
    display: flex;
    gap: 14px;
    padding: 10px 0;
    border-bottom: 1px solid var(--line);
  }

  .num {
    font-family: var(--font-mono);
    font-size: 12px;
    color: var(--faint);
    padding-top: 2px;
  }

  .buttons {
    display: flex;
    gap: 8px;
  }

  @media (max-width: 760px) {
    .head,
    .form {
      padding: 20px;
    }

    .headline {
      font-size: 28px;
    }
  }
</style>
