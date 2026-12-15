<script lang="ts">
  import { renderKey, type PhoneKey } from '@tapdeck/shared';
  import { api, type TemplateView } from '../lib/api';
  import { store } from '../lib/store.svelte';

  let templates = $state<TemplateView[]>([]);
  let error = $state<string | null>(null);
  let busy = $state<string | null>(null);
  let confirmReplace = $state<string | null>(null);
  let done = $state<{ name: string; note?: string | null } | null>(null);

  $effect(() => {
    api
      .templates()
      .then((t) => (templates = t))
      .catch((e) => (error = e instanceof Error ? e.message : String(e)));
  });

  function key(node: HTMLElement, value: PhoneKey | null) {
    renderKey(node, value);
    return { update: (next: PhoneKey | null) => renderKey(node, next) };
  }

  async function apply(t: TemplateView, replace: boolean) {
    if (replace && confirmReplace !== t.id) {
      confirmReplace = t.id;
      return;
    }
    confirmReplace = null;
    busy = t.id;
    error = null;
    try {
      // Save pending edits first so nothing is lost.
      await store.flush();
      const result = await api.applyTemplate(t.id, replace);
      await store.load();
      if (result.pageId) store.openPage(result.pageId);
      done = { name: t.name, note: result.setupNote };
    } catch (e) {
      error = e instanceof Error ? e.message : String(e);
    } finally {
      busy = null;
    }
  }
</script>

<div class="templates">
  <header class="head">
    <span class="td-label">04 · Templates</span>
    <h1 class="headline">
      Start from a deck <span class="dim">someone already thought through.</span>
    </h1>
    <p class="lead">
      "Add as a page" keeps everything you have. Every key can be changed afterwards.
    </p>
  </header>

  {#if done}
    <div class="notice" role="status">
      <p><strong>{done.name} added.</strong> {done.note ?? ''}</p>
      <a class="btn btn--small" href="#deck">Open it</a>
    </div>
  {/if}
  {#if error}<p class="error pad" role="alert">{error}</p>{/if}

  <div class="grid">
    {#each templates as t, i (t.id)}
      {@const page = t.pages.find((p) => !p.folder)}
      <article class="card" aria-labelledby={`t-${t.id}`}>
        <span class="td-label">{String(i + 1).padStart(2, '0')}</span>
        <h2 id={`t-${t.id}`} class="name">{t.name}</h2>
        <p class="desc">{t.description}</p>
        {#if page}
          <div class="preview" aria-hidden="true">
            {#each page.keys.slice(0, 12) as k, index (index)}
              <span class="slot" use:key={k}></span>
            {/each}
          </div>
        {/if}
        {#if t.pages.length > 1}
          <p class="hint">
            + {t.pages.length - 1}
            {t.pages.length - 1 === 1 ? 'folder' : 'folders'}: {t.pages
              .filter((p) => p.folder)
              .map((p) => p.name)
              .join(', ')}
          </p>
        {/if}
        <div class="buttons">
          <button
            type="button"
            class="btn btn--primary"
            disabled={busy !== null}
            onclick={() => apply(t, false)}
          >
            {busy === t.id ? 'Adding…' : 'Add as a page'}
          </button>
          <button
            type="button"
            class="btn btn--ghost"
            disabled={busy !== null}
            onclick={() => apply(t, true)}
          >
            {confirmReplace === t.id ? 'Click again: replace my deck' : 'Replace my deck'}
          </button>
        </div>
      </article>
    {/each}
  </div>
</div>

<style>
  .templates {
    display: grid;
    align-content: start;
  }

  .head {
    padding: 32px 32px 20px;
    border-bottom: 1px solid var(--line);
  }

  .headline {
    margin: 10px 0 10px;
    font-size: 34px;
    font-weight: 600;
    line-height: 1.08;
    letter-spacing: -0.03em;
    max-width: 680px;
  }

  .lead {
    margin: 0;
    color: var(--dim);
  }

  .grid {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(300px, 1fr));
    border-bottom: 1px solid var(--line);
  }

  .card {
    display: grid;
    gap: 10px;
    align-content: start;
    padding: 24px;
    border-right: 1px solid var(--line);
    border-bottom: 1px solid var(--line);
  }

  .name {
    margin: 0;
    font-size: 20px;
    font-weight: 600;
    letter-spacing: -0.02em;
  }

  .desc {
    margin: 0;
    color: var(--dim);
    line-height: 1.5;
    min-height: 3em;
  }

  .preview {
    display: grid;
    grid-template-columns: repeat(3, 1fr);
    gap: 6px;
    max-width: 240px;
    padding: 12px 0;
    --icon-size: 18px;
  }

  .preview .slot {
    aspect-ratio: 1;
  }

  .preview :global(.td-key) {
    gap: 3px;
    padding: 4px;
    cursor: default;
  }

  .preview :global(.td-key__label) {
    font-size: 9.5px;
  }

  .buttons {
    display: flex;
    flex-wrap: wrap;
    gap: 8px;
  }

  .notice {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 16px;
    margin: 16px 32px 0;
    padding: 12px 16px;
    border: 1px solid var(--accent);
  }

  .notice p {
    margin: 0;
    line-height: 1.5;
  }

  .pad {
    padding: 12px 32px 0;
  }

  @media (max-width: 760px) {
    .head {
      padding: 20px;
    }

    .headline {
      font-size: 28px;
    }

    .card {
      border-right: 0;
    }
  }
</style>
