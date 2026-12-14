<script lang="ts">
  import { createIcon, ICONS } from '@tapdeck/shared';
  import { api } from '../lib/api';

  interface Props {
    value: string | null | undefined;
    /** The app path, when the key opens an .exe: offers "use the app's icon". */
    appPath?: string;
    onchange: (icon: string | null) => void;
  }

  let { value, appPath, onchange }: Props = $props();
  let query = $state('');
  let busy = $state(false);
  let error = $state<string | null>(null);
  const names = Object.keys(ICONS).filter((n) => !n.endsWith('-off'));
  const shown = $derived(
    query ? names.filter((n) => n.includes(query.trim().toLowerCase())) : names,
  );

  function icon(node: HTMLElement, name: string) {
    node.replaceChildren(createIcon(name, 20) ?? '');
    return { update: (n: string) => node.replaceChildren(createIcon(n, 20) ?? '') };
  }

  async function upload(file: File | undefined) {
    if (!file) return;
    error = null;
    busy = true;
    try {
      onchange((await api.uploadImage(file)).icon);
    } catch (e) {
      error = e instanceof Error ? e.message : String(e);
    } finally {
      busy = false;
    }
  }

  async function fromApp() {
    if (!appPath) return;
    error = null;
    busy = true;
    try {
      onchange((await api.iconFromApp(appPath)).icon);
    } catch (e) {
      error = e instanceof Error ? e.message : String(e);
    } finally {
      busy = false;
    }
  }
</script>

<div class="picker">
  <div class="tools">
    <input
      class="input"
      type="search"
      placeholder="Search icons"
      aria-label="Search icons"
      bind:value={query}
    />
    <label class="btn btn--small upload">
      Upload
      <input
        type="file"
        accept="image/png,image/jpeg,image/gif,image/bmp"
        onchange={(e) => upload((e.currentTarget as HTMLInputElement).files?.[0])}
      />
    </label>
    {#if appPath && /\.exe$/i.test(appPath)}
      <button type="button" class="btn btn--small" onclick={fromApp} disabled={busy}>
        App icon
      </button>
    {/if}
    <button
      type="button"
      class="btn btn--small btn--ghost"
      onclick={() => onchange(null)}
      disabled={!value}
    >
      None
    </button>
  </div>
  <div class="icons" role="radiogroup" aria-label="Built-in icons">
    {#each shown as name (name)}
      <button
        type="button"
        class="icon"
        role="radio"
        aria-checked={value === `builtin:${name}`}
        aria-label={name.replace(/-/g, ' ')}
        title={name.replace(/-/g, ' ')}
        onclick={() => onchange(`builtin:${name}`)}
        use:icon={name}
      ></button>
    {/each}
  </div>
  {#if error}<p class="error" role="alert">{error}</p>{/if}
</div>

<style>
  .picker {
    display: grid;
    gap: 8px;
  }

  .tools {
    display: flex;
    gap: 6px;
  }

  .tools .input {
    flex: 1;
    min-width: 0;
  }

  .upload {
    position: relative;
    overflow: hidden;
  }

  .upload input {
    position: absolute;
    inset: 0;
    opacity: 0;
    cursor: pointer;
  }

  .upload:focus-within {
    outline: 2px solid var(--focus);
    outline-offset: 2px;
  }

  .icons {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(36px, 1fr));
    gap: 4px;
    max-height: 168px;
    overflow-y: auto;
    padding: 2px;
  }

  .icon {
    display: grid;
    place-items: center;
    aspect-ratio: 1;
    border: 1px solid transparent;
    background: transparent;
    color: var(--dim);
    cursor: pointer;
  }

  .icon:hover {
    color: var(--text);
    border-color: var(--line);
  }

  .icon[aria-checked='true'] {
    color: var(--accent-ink);
    background: var(--accent);
  }
</style>
