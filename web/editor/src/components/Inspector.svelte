<script lang="ts">
  import { api } from '../lib/api';
  import {
    ACTION_LABELS,
    defaultAction,
    newId,
    type ActionSpec,
    type ActionType,
    type Key,
    type Page,
  } from '../lib/model';
  import ActionFields from './ActionFields.svelte';
  import IconPicker from './IconPicker.svelte';

  interface Props {
    key: Key | null;
    slot: number;
    pages: Page[];
    onchange: (key: Key | null) => void;
    onmove: (delta: number) => void;
  }

  let { key, slot, pages, onchange, onmove }: Props = $props();
  let testResult = $state<{ ok: boolean; text: string } | null>(null);
  let testing = $state(false);
  let confirmDelete = $state(false);

  const COLORS = [
    '#f5f5f5',
    '#c6f24e',
    '#3ddc84',
    '#4ea8f2',
    '#a78bfa',
    '#f472b6',
    '#e5484d',
    '#f5a524',
  ];
  const QUICK: ActionType[] = [
    'hotkey',
    'open',
    'audio',
    'media',
    'obs',
    'script',
    'text',
    'macro',
  ];

  $effect(() => {
    // A different key was selected: forget the last test result and any pending delete.
    void key?.id;
    testResult = null;
    confirmDelete = false;
  });

  function create(type: ActionType) {
    onchange({
      id: newId(),
      label: ACTION_LABELS[type],
      icon: null,
      color: null,
      action: defaultAction(type),
    });
  }

  function update(patch: Partial<Key>) {
    if (key) onchange({ ...key, ...patch });
  }

  async function test() {
    if (!key) return;
    testing = true;
    testResult = null;
    try {
      const r = await api.testKey(key.id);
      testResult = r.ok
        ? { ok: true, text: 'Ran on this PC.' }
        : { ok: false, text: r.error ?? 'Failed.' };
    } catch (e) {
      testResult = { ok: false, text: e instanceof Error ? e.message : String(e) };
    } finally {
      testing = false;
    }
  }
</script>

<aside class="inspector" aria-label="Key settings">
  {#if !key}
    <header class="head">
      <span class="td-label">Slot {String(slot + 1).padStart(2, '0')}</span>
      <h2 class="title">Add a key</h2>
    </header>
    <div class="quick">
      {#each QUICK as type (type)}
        <button type="button" class="btn quick__btn" onclick={() => create(type)}>
          {ACTION_LABELS[type]}
        </button>
      {/each}
    </div>
    <p class="hint">Or drag a key here from another slot.</p>
  {:else}
    <header class="head">
      <span class="td-label">Key · slot {String(slot + 1).padStart(2, '0')}</span>
      <h2 class="title">{key.label || 'Unnamed key'}</h2>
    </header>

    <section class="section">
      <label class="field">
        <span class="td-label">Label</span>
        <input
          class="input"
          maxlength="40"
          value={key.label}
          oninput={(e) => update({ label: (e.currentTarget as HTMLInputElement).value })}
        />
      </label>

      <div class="field">
        <span class="td-label" id="color-label">Colour</span>
        <div class="colors" role="radiogroup" aria-labelledby="color-label">
          <button
            type="button"
            class="swatch swatch--none"
            role="radio"
            aria-checked={!key.color}
            aria-label="Default colour"
            onclick={() => update({ color: null })}
          ></button>
          {#each COLORS as c (c)}
            <button
              type="button"
              class="swatch"
              role="radio"
              aria-checked={key.color === c}
              aria-label={`Colour ${c}`}
              style:background={c}
              onclick={() => update({ color: c })}
            ></button>
          {/each}
          <label class="swatch swatch--custom" title="Custom colour">
            <span class="sr-only">Custom colour</span>
            <input
              type="color"
              value={key.color ?? '#c6f24e'}
              oninput={(e) => update({ color: (e.currentTarget as HTMLInputElement).value })}
            />
          </label>
        </div>
      </div>

      <div class="field">
        <span class="td-label">Icon</span>
        <IconPicker
          value={key.icon}
          appPath={key.action.type === 'open' ? key.action.target : undefined}
          onchange={(icon) => update({ icon })}
        />
      </div>
    </section>

    <section class="section">
      <ActionFields
        action={key.action}
        {pages}
        idPrefix={`key-${key.id}`}
        onchange={(action: ActionSpec) => update({ action })}
      />
    </section>

    <section class="section actions">
      <div class="move" role="group" aria-label="Move key">
        <button
          type="button"
          class="btn btn--small"
          onclick={() => onmove(-1)}
          aria-label="Move left"
        >
          ←
        </button>
        <button
          type="button"
          class="btn btn--small"
          onclick={() => onmove(1)}
          aria-label="Move right"
        >
          →
        </button>
      </div>
      <button
        type="button"
        class="btn"
        onclick={test}
        disabled={testing || ['page', 'folder', 'back', 'none'].includes(key.action.type)}
      >
        {testing ? 'Running…' : 'Test on this PC'}
      </button>
      <button
        type="button"
        class="btn btn--danger"
        onclick={() => {
          if (confirmDelete) onchange(null);
          else confirmDelete = true;
        }}
      >
        {confirmDelete ? 'Click again to delete' : 'Delete key'}
      </button>
    </section>
    {#if testResult}
      <p class={testResult.ok ? 'ok' : 'error'} role="status">{testResult.text}</p>
    {/if}
  {/if}
</aside>

<style>
  .inspector {
    display: grid;
    align-content: start;
    gap: 0;
  }

  .head {
    padding: 18px 20px 14px;
    border-bottom: 1px solid var(--line);
  }

  .title {
    margin: 6px 0 0;
    font-size: 20px;
    font-weight: 600;
    letter-spacing: -0.02em;
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  .section {
    display: grid;
    gap: 14px;
    padding: 16px 20px;
    border-bottom: 1px solid var(--line);
  }

  .quick {
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 6px;
    padding: 16px 20px 8px;
  }

  .quick__btn {
    justify-content: flex-start;
  }

  .inspector > .hint {
    padding: 0 20px;
  }

  .colors {
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
  }

  .swatch {
    position: relative;
    width: 26px;
    height: 26px;
    padding: 0;
    border: 1px solid var(--line-strong);
    cursor: pointer;
  }

  .swatch[aria-checked='true'] {
    outline: 2px solid var(--text);
    outline-offset: 2px;
  }

  .swatch--none {
    background: repeating-linear-gradient(135deg, var(--line-strong) 0 1px, transparent 1px 5px);
  }

  .swatch--custom {
    background: conic-gradient(
      #e5484d,
      #f5a524,
      #c6f24e,
      #3ddc84,
      #4ea8f2,
      #a78bfa,
      #f472b6,
      #e5484d
    );
  }

  .swatch--custom input {
    position: absolute;
    inset: 0;
    opacity: 0;
    cursor: pointer;
  }

  .swatch--custom:focus-within {
    outline: 2px solid var(--focus);
    outline-offset: 2px;
  }

  .actions {
    grid-template-columns: auto 1fr auto;
    align-items: center;
  }

  .move {
    display: flex;
    gap: 4px;
  }

  .ok,
  .error {
    margin: 12px 20px;
    font-family: var(--font-mono);
    font-size: 12px;
  }

  .ok {
    color: var(--ok);
  }
</style>
