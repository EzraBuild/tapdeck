<script lang="ts">
  import { keyView } from '../lib/keyAction';
  import type { Key } from '../lib/model';

  interface Props {
    keys: (Key | null)[];
    columns: number;
    rows: number;
    selected: number | null;
    onselect: (index: number) => void;
    onmove: (from: number, to: number) => void;
    onopen: (key: Key) => void;
  }

  let { keys, columns, rows, selected, onselect, onmove, onopen }: Props = $props();
  let dragFrom = $state<number | null>(null);
  let dragOver = $state<number | null>(null);
  // Roving tab stop: the selected slot, or the first one.
  let focusIndex = $derived(selected ?? 0);

  function keydown(event: KeyboardEvent, index: number) {
    const moves: Record<string, number> = {
      ArrowLeft: -1,
      ArrowRight: 1,
      ArrowUp: -columns,
      ArrowDown: columns,
    };
    const delta = moves[event.key];
    if (delta === undefined) return;
    const target = index + delta;
    if (target < 0 || target >= columns * rows) return;
    event.preventDefault();
    if (event.altKey && keys[index]) {
      // Alt+arrow moves the key: the keyboard way to drag.
      onmove(index, target);
      onselect(target);
    } else {
      onselect(target);
    }
    requestAnimationFrame(() =>
      document.querySelector<HTMLElement>(`[data-slot="${target}"]`)?.focus(),
    );
  }
</script>

<div
  class="grid"
  style:grid-template-columns={`repeat(${columns}, minmax(0, 1fr))`}
  role="group"
  aria-label="Keys on this page. Arrow keys move between slots, Alt+arrow moves a key, Enter edits."
>
  {#each Array.from({ length: columns * rows }, (_, i) => i) as index (index)}
    {@const key = keys[index] ?? null}
    {@const label = key
      ? `${key.label || 'Unnamed key'}, slot ${index + 1}`
      : `Empty slot ${index + 1}, add a key`}
    <div
      class="slot"
      class:selected={index === selected}
      class:over={dragOver === index && dragFrom !== index}
    >
      <button
        type="button"
        data-slot={index}
        draggable={key !== null}
        aria-label={label}
        use:keyView={{ key, label, tabindex: index === focusIndex ? 0 : -1 }}
        onclick={() => onselect(index)}
        ondblclick={() => key && onopen(key)}
        onkeydown={(e) => keydown(e, index)}
        ondragstart={(e) => {
          dragFrom = index;
          e.dataTransfer?.setData('text/plain', String(index));
          if (e.dataTransfer) e.dataTransfer.effectAllowed = 'move';
        }}
        ondragend={() => {
          dragFrom = null;
          dragOver = null;
        }}
        ondragover={(e) => {
          if (dragFrom === null) return;
          e.preventDefault();
          dragOver = index;
        }}
        ondragleave={() => {
          if (dragOver === index) dragOver = null;
        }}
        ondrop={(e) => {
          e.preventDefault();
          if (dragFrom !== null && dragFrom !== index) {
            onmove(dragFrom, index);
            onselect(index);
          }
          dragFrom = null;
          dragOver = null;
        }}
      ></button>
      {#if !key}
        <span class="add" aria-hidden="true">+</span>
      {/if}
    </div>
  {/each}
</div>

<style>
  .grid {
    display: grid;
    gap: 14px;
    width: 100%;
  }

  .slot {
    position: relative;
    aspect-ratio: 1;
    min-width: 0;
  }

  .slot :global(.td-key) {
    --icon-size: clamp(20px, 3vw, 34px);
  }

  .slot :global(.td-key[data-empty]) {
    cursor: pointer;
  }

  .slot :global(.td-key[data-empty]:hover) {
    border-color: var(--line-strong);
    background: var(--raised);
  }

  .add {
    position: absolute;
    inset: 0;
    display: grid;
    place-items: center;
    font-family: var(--font-mono);
    font-size: 20px;
    color: var(--faint);
    pointer-events: none;
  }

  .selected :global(.td-key) {
    outline: 2px solid var(--focus);
    outline-offset: 3px;
  }

  .over :global(.td-key) {
    border-color: var(--accent);
    border-style: solid;
    background: var(--raised);
  }

  .slot :global(.td-key[draggable='true']) {
    cursor: grab;
  }
</style>
