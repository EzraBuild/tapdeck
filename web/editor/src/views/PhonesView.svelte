<script lang="ts">
  import Qr from '../components/Qr.svelte';
  import { api, type DeviceView } from '../lib/api';
  import { store } from '../lib/store.svelte';

  let now = $state(Date.now());
  let busy = $state(false);
  let error = $state<string | null>(null);
  let removing = $state<string | null>(null);
  let renamingId = $state<string | null>(null);
  let copied = $state(false);

  $effect(() => {
    const timer = window.setInterval(() => (now = Date.now()), 1000);
    return () => window.clearInterval(timer);
  });

  const status = $derived(store.status);
  const expiresIn = $derived(
    status ? Math.max(0, Math.round((Date.parse(status.pairing.expiresAt) - now) / 1000)) : 0,
  );

  $effect(() => {
    // An expired code is replaced on the PC; fetch the new one.
    if (status && expiresIn === 0) void store.refreshStatus();
  });

  async function run(task: () => Promise<unknown>) {
    busy = true;
    error = null;
    try {
      await task();
      await store.refreshStatus();
    } catch (e) {
      error = e instanceof Error ? e.message : String(e);
    } finally {
      busy = false;
    }
  }

  function seen(d: DeviceView): string {
    if (d.connected)
      return d.visible ? 'Connected, deck on screen' : 'Connected, in the background';
    if (!d.lastSeenAt) return 'Never connected';
    const minutes = Math.round((now - Date.parse(d.lastSeenAt)) / 60000);
    if (minutes < 1) return 'Seen just now';
    if (minutes < 60) return `Seen ${minutes} min ago`;
    const hours = Math.round(minutes / 60);
    return hours < 48 ? `Seen ${hours} h ago` : `Seen ${Math.round(hours / 24)} days ago`;
  }
</script>

{#if status}
  <div class="phones">
    <section class="pair" aria-labelledby="pair-title">
      <div class="pair__text">
        <span class="td-label">01 · Connect a phone</span>
        <h1 id="pair-title" class="headline">
          Scan with your phone's camera. <span class="dim">No app to install.</span>
        </h1>
        <ol class="steps">
          <li><span class="num">01</span> Put the phone on the same Wi-Fi as this PC.</li>
          <li><span class="num">02</span> Point its camera at the code and open the link.</li>
          <li><span class="num">03</span> Add it to the home screen for full screen.</li>
        </ol>

        {#if status.firewall && status.firewall.verdict === 'Blocked'}
          <div class="callout callout--warn" role="alert">
            <span class="td-label">Windows Firewall</span>
            <p>Your phone will be blocked: {status.firewall.reason}</p>
            {#if status.firewall.canFix}
              <button
                type="button"
                class="btn btn--primary"
                disabled={busy}
                onclick={() => run(() => api.allowFirewall())}
              >
                Allow phones on this network
              </button>
              <p class="hint">
                Windows asks once for permission. The rule only lets in devices on your local
                network.
              </p>
            {/if}
          </div>
        {/if}

        <div class="network">
          <label class="field">
            <span class="td-label">Network</span>
            <select
              class="input"
              value={status.networks.find((n) => n.selected)?.adapterId ?? ''}
              onchange={(e) =>
                run(() => api.selectNetwork((e.currentTarget as HTMLSelectElement).value || null))}
              disabled={busy || status.networks.length === 0}
            >
              {#each status.networks as n (n.adapterId + n.address)}
                <option value={n.adapterId}>
                  {n.address} · {n.name}{n.likelyVirtual ? ' (virtual)' : ''}
                </option>
              {/each}
            </select>
          </label>
          <p class="hint">
            If your phone can't connect, pick the network your phone is on. VPN and virtual-machine
            adapters won't work.
          </p>
        </div>
      </div>

      <div class="pair__code">
        {#if status.pairing.url}
          <div class="card">
            <span class="corner corner--tl" aria-hidden="true"></span>
            <span class="corner corner--br" aria-hidden="true"></span>
            <Qr rows={status.pairing.qr} label="QR code to pair a phone" />
          </div>
          <div class="meta">
            <span class="td-label">
              {expiresIn > 0
                ? `Works once · ${Math.floor(expiresIn / 60)}:${String(expiresIn % 60).padStart(2, '0')} left`
                : 'Getting a new code…'}
            </span>
            <button
              type="button"
              class="btn btn--small btn--ghost"
              disabled={busy}
              onclick={() => run(() => api.newCode())}
            >
              New code
            </button>
          </div>
          <button
            type="button"
            class="url mono"
            title="Copy the link"
            onclick={async () => {
              await navigator.clipboard?.writeText(status.pairing.url ?? '');
              copied = true;
              window.setTimeout(() => (copied = false), 1500);
            }}
          >
            {copied ? 'Copied' : status.pairing.url.replace(/#.*/, '#pair=…')}
          </button>
        {:else}
          <div class="callout callout--warn" role="alert">
            <span class="td-label">No network</span>
            <p>
              This PC isn't connected to a network a phone could reach. Connect to Wi-Fi or
              Ethernet.
            </p>
          </div>
        {/if}
      </div>
    </section>

    <section class="devices" aria-labelledby="devices-title">
      <header class="devices__head">
        <span class="td-label">02 · Paired phones</span>
        <h2 id="devices-title" class="h2">
          {status.devices.length}
          {status.devices.length === 1 ? 'phone' : 'phones'}
        </h2>
      </header>
      {#if status.devices.length === 0}
        <p class="hint pad">No phones yet. Scan the code above with one.</p>
      {:else}
        <ul class="list">
          {#each status.devices as d (d.id)}
            <li class="device">
              <span class="dot" class:on={d.connected} aria-hidden="true"></span>
              <div class="device__text">
                {#if renamingId === d.id}
                  <input
                    class="input"
                    value={d.name}
                    maxlength="40"
                    aria-label="Phone name"
                    onkeydown={(e) => {
                      if (e.key === 'Enter') {
                        const name = (e.currentTarget as HTMLInputElement).value;
                        renamingId = null;
                        void run(() => api.renameDevice(d.id, name));
                      } else if (e.key === 'Escape') renamingId = null;
                    }}
                  />
                {:else}
                  <strong>{d.name}</strong>
                {/if}
                <span class="mono small">
                  {seen(d)}{d.lastAddress ? ` · ${d.lastAddress}` : ''}
                </span>
              </div>
              <button
                type="button"
                class="btn btn--small btn--ghost"
                onclick={() => (renamingId = renamingId === d.id ? null : d.id)}
              >
                Rename
              </button>
              <button
                type="button"
                class="btn btn--small btn--danger"
                disabled={busy}
                onclick={() => {
                  if (removing === d.id) {
                    removing = null;
                    void run(() => api.removeDevice(d.id));
                  } else removing = d.id;
                }}
              >
                {removing === d.id ? 'Click again to remove' : 'Remove'}
              </button>
            </li>
          {/each}
        </ul>
        <p class="hint pad">
          Removing a phone disconnects it at once. It can pair again only by scanning a new code
          here.
        </p>
      {/if}
    </section>
    {#if error}<p class="error pad" role="alert">{error}</p>{/if}
  </div>
{/if}

<style>
  .phones {
    display: grid;
    align-content: start;
  }

  .pair {
    display: grid;
    grid-template-columns: minmax(0, 1fr) minmax(260px, 340px);
    gap: 40px;
    padding: 32px;
    border-bottom: 1px solid var(--line);
  }

  .headline {
    margin: 10px 0 20px;
    font-size: 34px;
    font-weight: 600;
    line-height: 1.08;
    letter-spacing: -0.03em;
    max-width: 560px;
  }

  .steps {
    margin: 0 0 24px;
    padding: 0;
    list-style: none;
    border-top: 1px solid var(--line);
    max-width: 520px;
  }

  .steps li {
    display: flex;
    gap: 14px;
    padding: 11px 0;
    border-bottom: 1px solid var(--line);
  }

  .num {
    font-family: var(--font-mono);
    font-size: 12px;
    color: var(--faint);
    padding-top: 2px;
  }

  .network {
    display: grid;
    gap: 6px;
    max-width: 520px;
  }

  .card {
    position: relative;
    padding: 14px;
    border: 1px solid var(--line);
    background: #ffffff;
  }

  .corner {
    position: absolute;
    width: 12px;
    height: 12px;
    border: 1px solid var(--line-strong);
  }

  .corner--tl {
    top: -6px;
    left: -6px;
    border-right: 0;
    border-bottom: 0;
  }

  .corner--br {
    right: -6px;
    bottom: -6px;
    border-left: 0;
    border-top: 0;
  }

  .meta {
    display: flex;
    justify-content: space-between;
    align-items: center;
    margin-top: 10px;
  }

  .url {
    display: block;
    width: 100%;
    margin-top: 6px;
    padding: 8px 10px;
    border: 1px solid var(--line);
    background: transparent;
    color: var(--dim);
    font-size: 12px;
    text-align: left;
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
    cursor: pointer;
  }

  .callout {
    display: grid;
    gap: 8px;
    margin-bottom: 20px;
    padding: 14px 16px;
    border: 1px solid var(--line-strong);
    max-width: 520px;
  }

  .callout p {
    margin: 0;
    line-height: 1.5;
  }

  .callout--warn {
    border-color: var(--warn);
  }

  .devices__head {
    padding: 24px 32px 12px;
  }

  .h2 {
    margin: 6px 0 0;
    font-size: 20px;
    font-weight: 600;
    letter-spacing: -0.02em;
  }

  .list {
    margin: 0;
    padding: 0;
    list-style: none;
    border-top: 1px solid var(--line);
  }

  .device {
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 12px 32px;
    border-bottom: 1px solid var(--line);
  }

  .device__text {
    flex: 1;
    display: grid;
    gap: 2px;
    min-width: 0;
  }

  .small {
    font-size: 12px;
    color: var(--dim);
  }

  .dot {
    width: 7px;
    height: 7px;
    background: var(--faint);
  }

  .dot.on {
    background: var(--ok);
  }

  .pad {
    padding: 0 32px;
  }

  @media (max-width: 860px) {
    .pair {
      grid-template-columns: 1fr;
      padding: 20px;
      gap: 24px;
    }

    .pair__code {
      max-width: 340px;
    }

    .headline {
      font-size: 28px;
    }

    .device,
    .devices__head,
    .pad {
      padding-left: 20px;
      padding-right: 20px;
    }

    .device {
      flex-wrap: wrap;
    }
  }
</style>
