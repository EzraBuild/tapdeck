<script lang="ts">
  import Grid from '../components/Grid.svelte';
  import Inspector from '../components/Inspector.svelte';
  import {
    GRID_COLUMNS,
    GRID_ROWS,
    keysLostByResize,
    newId,
    resize,
    type Key,
    type Page,
  } from '../lib/model';
  import { store } from '../lib/store.svelte';

  let renaming = $state(false);
  let resizeWarning = $state<string | null>(null);

  const page = $derived(store.page);
  const deck = $derived(store.deck);
  const folders = $derived(
    store.trail.map((id) => deck?.pages.find((p) => p.id === id)).filter((p): p is Page => !!p),
  );

  function setKey(index: number, key: Key | null) {
    const current = page;
    if (!current) return;
    store.edit(() => {
      current.keys[index] = key;
    });
    if (key === null && store.selectedSlot === index) store.selectedSlot = index;
  }

  function move(from: number, to: number) {
    const current = page;
    if (!current || from === to) return;
    store.edit(() => {
      const moving = current.keys[from] ?? null;
      current.keys[from] = current.keys[to] ?? null;
      current.keys[to] = moving;
    });
  }

  function addPage() {
    store.edit((d) => {
      const id = newId('p');
      const slots = d.columns * d.rows;
      d.pages.splice(store.topPages.length, 0, {
        id,
        name: `Page ${store.topPages.length + 1}`,
        keys: Array(slots).fill(null),
      });
      store.openPage(id);
    });
  }

  function addFolder() {
    const current = page;
    if (!current || !deck) return;
    const free = current.keys.indexOf(null);
    if (free < 0) return;
    store.edit((d) => {
      const id = newId('f');
      const slots = d.columns * d.rows;
      const back: Key = {
        id: newId(),
        label: 'Back',
        icon: 'builtin:back',
        color: null,
        action: { type: 'back' },
      };
      d.pages.push({
        id,
        name: 'New folder',
        isFolder: true,
        keys: [back, ...Array(slots - 1).fill(null)],
      });
      current.keys[free] = {
        id: newId(),
        label: 'Folder',
        icon: 'builtin:folder',
        color: null,
        action: { type: 'folder', pageId: id },
      };
      store.selectedSlot = free;
    });
  }

  function deletePage() {
    const current = page;
    if (!current || !deck) return;
    if (!current.isFolder && store.topPages.length <= 1) return;
    store.edit((d) => {
      // Keys pointing at this page or folder become empty slots.
      for (const p of d.pages) {
        p.keys = p.keys.map((k) =>
          k &&
          (k.action.type === 'page' || k.action.type === 'folder') &&
          k.action.pageId === current.id
            ? null
            : k,
        );
      }
      d.pages = d.pages.filter((p) => p.id !== current.id);
    });
    if (current.isFolder) store.upFolder(store.trail.length - 1);
    else store.openPage(store.topPages[0]?.id ?? '');
  }

  function changeSize(columns: number, rows: number) {
    if (!deck) return;
    const lost = keysLostByResize(deck, columns, rows);
    if (lost > 0) {
      resizeWarning = `A ${columns} × ${rows} grid is too small for ${lost} of your keys. Remove some first.`;
      return;
    }
    resizeWarning = null;
    store.edit((d) => Object.assign(d, resize(d, columns, rows)));
  }
</script>

{#if deck && page}
  <div class="deckview">
    <div class="main">
      <nav class="tabs" aria-label="Pages">
        {#each store.topPages as p, i (p.id)}
          <button
            type="button"
            class="tab"
            aria-current={store.pageId === p.id && store.trail.length === 0 ? 'page' : undefined}
            onclick={() => store.openPage(p.id)}
          >
            <span class="tab__num">{String(i + 1).padStart(2, '0')}</span>{p.name}
          </button>
        {/each}
        <button type="button" class="tab tab--add" onclick={addPage}>+ Page</button>
      </nav>

      <div class="toolbar">
        <div class="crumbs">
          {#if folders.length > 0}
            <button type="button" class="link" onclick={() => store.upFolder(0)}>
              {deck.pages.find((p) => p.id === store.pageId)?.name}
            </button>
            {#each folders as f, i (f.id)}
              <span class="sep" aria-hidden="true">/</span>
              {#if i < folders.length - 1}
                <button type="button" class="link" onclick={() => store.upFolder(i + 1)}>
                  {f.name}
                </button>
              {/if}
            {/each}
          {/if}
          {#if renaming}
            <input
              class="input rename"
              value={page.name}
              aria-label="Page name"
              maxlength="40"
              onkeydown={(e) => {
                if (e.key === 'Enter' || e.key === 'Escape') renaming = false;
              }}
              onblur={() => (renaming = false)}
              oninput={(e) => {
                const name = (e.currentTarget as HTMLInputElement).value;
                store.edit(() => (page.name = name));
              }}
            />
          {:else}
            <h1 class="pagename">{page.name}</h1>
            <button
              type="button"
              class="btn btn--small btn--ghost"
              onclick={() => (renaming = true)}
            >
              Rename
            </button>
          {/if}
        </div>
        <div class="tools">
          <label class="size">
            <span class="td-label">Grid</span>
            <select
              class="input"
              aria-label="Grid size"
              value={`${deck.columns}x${deck.rows}`}
              onchange={(e) => {
                const [c, r] = (e.currentTarget as HTMLSelectElement).value.split('x').map(Number);
                changeSize(c as number, r as number);
              }}
            >
              {#each GRID_COLUMNS as c (c)}
                {#each GRID_ROWS as r (r)}
                  <option value={`${c}x${r}`}>{c} × {r}</option>
                {/each}
              {/each}
            </select>
          </label>
          <button
            type="button"
            class="btn btn--small"
            onclick={addFolder}
            disabled={!page.keys.includes(null)}
          >
            New folder
          </button>
          <button
            type="button"
            class="btn btn--small btn--ghost"
            onclick={deletePage}
            disabled={!page.isFolder && store.topPages.length <= 1}
          >
            Delete {page.isFolder ? 'folder' : 'page'}
          </button>
        </div>
      </div>
      {#if resizeWarning}<p class="error" role="alert">{resizeWarning}</p>{/if}

      <div class="canvas">
        <span class="corner corner--tl" aria-hidden="true"></span>
        <span class="corner corner--br" aria-hidden="true"></span>
        <div class="phone" style:max-width={`${deck.columns * 120}px`}>
          <Grid
            keys={page.keys}
            columns={deck.columns}
            rows={deck.rows}
            selected={store.selectedSlot}
            onselect={(i) => (store.selectedSlot = i)}
            onmove={move}
            onopen={(k) => {
              if (k.action.type === 'folder' && k.action.pageId) store.openFolder(k.action.pageId);
            }}
          />
        </div>
        <p class="hint center">
          Changes save by themselves and reach your phone at once. Drag keys to move them;
          double-click a folder to open it.
        </p>
      </div>
    </div>

    <div class="side">
      {#if store.selectedSlot !== null}
        <Inspector
          key={store.selectedKey}
          slot={store.selectedSlot}
          pages={deck.pages}
          onchange={(k) => setKey(store.selectedSlot as number, k)}
          onmove={(delta) => {
            const from = store.selectedSlot as number;
            const to = from + delta;
            if (to >= 0 && to < page.keys.length) {
              move(from, to);
              store.selectedSlot = to;
            }
          }}
        />
      {:else}
        <div class="empty">
          <span class="td-label">Nothing selected</span>
          <p>Pick a key on the left to edit it, or an empty slot to add one.</p>
        </div>
      {/if}
    </div>
  </div>
{/if}

<style>
  .deckview {
    display: grid;
    grid-template-columns: minmax(0, 1fr) 380px;
    min-height: 100%;
  }

  .main {
    display: grid;
    grid-template-rows: auto auto auto 1fr;
    min-width: 0;
    border-right: 1px solid var(--line);
  }

  .side {
    min-width: 0;
    overflow-y: auto;
  }

  .tabs {
    display: flex;
    overflow-x: auto;
    border-bottom: 1px solid var(--line);
  }

  .tab {
    display: flex;
    align-items: center;
    gap: 8px;
    flex: none;
    height: 44px;
    padding: 0 18px;
    border: 0;
    border-right: 1px solid var(--line);
    background: transparent;
    color: var(--dim);
    font-size: 14px;
    cursor: pointer;
  }

  .tab[aria-current='page'] {
    color: var(--text);
    box-shadow: inset 0 -2px 0 var(--text);
  }

  .tab__num {
    font-family: var(--font-mono);
    font-size: 11px;
    color: var(--faint);
  }

  .tab--add {
    font-family: var(--font-mono);
    font-size: 12px;
  }

  .toolbar {
    display: flex;
    align-items: center;
    justify-content: space-between;
    flex-wrap: wrap;
    gap: 12px;
    padding: 16px 24px;
  }

  .crumbs,
  .tools {
    display: flex;
    align-items: center;
    gap: 8px;
    min-width: 0;
  }

  .pagename {
    margin: 0;
    font-size: 22px;
    font-weight: 600;
    letter-spacing: -0.02em;
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
  }

  .rename {
    width: 220px;
  }

  .link {
    border: 0;
    background: none;
    padding: 0;
    color: var(--dim);
    font-size: 14px;
    cursor: pointer;
    text-decoration: underline;
    text-underline-offset: 3px;
  }

  .sep {
    color: var(--faint);
  }

  .size {
    display: flex;
    align-items: center;
    gap: 8px;
  }

  .canvas {
    position: relative;
    display: grid;
    place-items: center;
    align-content: center;
    gap: 18px;
    margin: 0 24px 24px;
    padding: 40px 24px;
    border: 1px solid var(--line);
    background-image:
      linear-gradient(var(--line) 1px, transparent 1px),
      linear-gradient(90deg, var(--line) 1px, transparent 1px);
    background-size: 32px 32px;
  }

  .corner {
    position: absolute;
    width: 12px;
    height: 12px;
    border: 1px solid var(--line-strong);
  }

  .corner--tl {
    top: -1px;
    left: -1px;
    border-right: 0;
    border-bottom: 0;
  }

  .corner--br {
    right: -1px;
    bottom: -1px;
    border-left: 0;
    border-top: 0;
  }

  .phone {
    width: 100%;
  }

  .center {
    text-align: center;
    max-width: 420px;
  }

  .empty {
    padding: 24px 20px;
  }

  .empty p {
    color: var(--dim);
    line-height: 1.5;
  }

  .error {
    margin: 0 24px 12px;
  }

  @media (max-width: 1100px) {
    .deckview {
      grid-template-columns: minmax(0, 1fr) 320px;
    }
  }

  @media (max-width: 760px) {
    .deckview {
      grid-template-columns: 1fr;
    }

    .main {
      border-right: 0;
      border-bottom: 1px solid var(--line);
    }

    .canvas {
      margin: 0 12px 16px;
      padding: 24px 12px;
    }

    .toolbar {
      padding: 12px;
    }
  }
</style>
