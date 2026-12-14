<script lang="ts">
  import { api } from '../lib/api';
  import {
    ACTION_LABELS,
    defaultAction,
    type ActionSpec,
    type ActionType,
    type Page,
  } from '../lib/model';
  import HotkeyRecorder from './HotkeyRecorder.svelte';
  import ActionFields from './ActionFields.svelte';

  interface Props {
    action: ActionSpec;
    onchange: (action: ActionSpec) => void;
    pages: Page[];
    /** Inside a macro: no nested macros, no navigation. */
    nested?: boolean;
    idPrefix: string;
  }

  let { action, onchange, pages, nested = false, idPrefix }: Props = $props();

  const TYPES: ActionType[] = [
    'hotkey',
    'open',
    'media',
    'audio',
    'text',
    'script',
    'macro',
    'obs',
    'nowplaying',
    'page',
    'folder',
    'back',
    'none',
  ];
  const allowed = $derived(
    nested
      ? TYPES.filter((t) => !['macro', 'page', 'folder', 'back', 'nowplaying'].includes(t))
      : TYPES,
  );
  let scenes = $state<string[]>([]);
  let inputs = $state<string[]>([]);

  $effect(() => {
    if (action.type === 'obs') {
      api
        .obsScenes()
        .then((s) => (scenes = s))
        .catch(() => (scenes = []));
      api
        .obsInputs()
        .then((s) => (inputs = s))
        .catch(() => (inputs = []));
    }
  });

  const set = (patch: Partial<ActionSpec>) => onchange({ ...action, ...patch });
  const id = (name: string) => `${idPrefix}-${name}`;
  const folders = $derived(pages.filter((p) => p.isFolder));
  const topPages = $derived(pages.filter((p) => !p.isFolder));
</script>

<div class="fields">
  <label class="field">
    <span class="td-label">Action</span>
    <select
      class="input"
      value={action.type}
      onchange={(e) =>
        onchange(defaultAction((e.currentTarget as HTMLSelectElement).value as ActionType))}
    >
      {#each allowed as t (t)}
        <option value={t}>{ACTION_LABELS[t]}</option>
      {/each}
    </select>
  </label>

  {#if action.type === 'hotkey'}
    <div class="field">
      <label class="td-label" for={id('keys')}>Keys</label>
      <HotkeyRecorder
        id={id('keys')}
        value={action.keys ?? ''}
        onchange={(keys) => set({ keys })}
      />
    </div>
  {:else if action.type === 'open'}
    <label class="field">
      <span class="td-label">App, file, folder or link</span>
      <input
        class="input mono"
        value={action.target ?? ''}
        placeholder="C:\Program Files\obs-studio\bin\64bit\obs64.exe or https://"
        spellcheck="false"
        oninput={(e) => set({ target: (e.currentTarget as HTMLInputElement).value })}
      />
    </label>
    <label class="field">
      <span class="td-label">Arguments (apps only)</span>
      <input
        class="input mono"
        value={action.args ?? ''}
        spellcheck="false"
        oninput={(e) => set({ args: (e.currentTarget as HTMLInputElement).value || undefined })}
      />
    </label>
  {:else if action.type === 'media'}
    <label class="field">
      <span class="td-label">Media key</span>
      <select
        class="input"
        value={action.media}
        onchange={(e) =>
          set({ media: (e.currentTarget as HTMLSelectElement).value as ActionSpec['media'] })}
      >
        <option value="playpause">Play / pause</option>
        <option value="next">Next track</option>
        <option value="previous">Previous track</option>
        <option value="stop">Stop</option>
      </select>
    </label>
  {:else if action.type === 'audio'}
    <div class="row">
      <label class="field">
        <span class="td-label">Device</span>
        <select
          class="input"
          value={action.device}
          onchange={(e) =>
            set({ device: (e.currentTarget as HTMLSelectElement).value as 'mic' | 'speaker' })}
        >
          <option value="mic">Microphone (all mics)</option>
          <option value="speaker">Speakers</option>
        </select>
      </label>
      <label class="field">
        <span class="td-label">Do</span>
        <select
          class="input"
          value={action.op}
          onchange={(e) => set({ op: (e.currentTarget as HTMLSelectElement).value })}
        >
          <option value="toggle">Mute / unmute</option>
          <option value="mute">Mute</option>
          <option value="unmute">Unmute</option>
          <option value="up">Volume up</option>
          <option value="down">Volume down</option>
          <option value="set">Set volume</option>
        </select>
      </label>
    </div>
    {#if action.op === 'up' || action.op === 'down'}
      <label class="field">
        <span class="td-label">Step, %</span>
        <input
          class="input mono"
          type="number"
          min="1"
          max="50"
          value={action.step ?? 5}
          oninput={(e) => set({ step: Number((e.currentTarget as HTMLInputElement).value) })}
        />
      </label>
    {:else if action.op === 'set'}
      <label class="field">
        <span class="td-label">Volume, %</span>
        <input
          class="input mono"
          type="number"
          min="0"
          max="100"
          value={action.level ?? 50}
          oninput={(e) => set({ level: Number((e.currentTarget as HTMLInputElement).value) })}
        />
      </label>
    {/if}
  {:else if action.type === 'text'}
    <label class="field">
      <span class="td-label">Text to type</span>
      <textarea
        class="input"
        rows="4"
        value={action.text ?? ''}
        oninput={(e) => set({ text: (e.currentTarget as HTMLTextAreaElement).value })}></textarea>
      <span class="hint">
        Typed where the cursor is. Any language works; new lines press Enter.
      </span>
    </label>
  {:else if action.type === 'script'}
    <label class="field">
      <span class="td-label">Command</span>
      <textarea
        class="input mono"
        rows="3"
        value={action.command ?? ''}
        spellcheck="false"
        placeholder="git pull"
        oninput={(e) => set({ command: (e.currentTarget as HTMLTextAreaElement).value })}
      ></textarea>
      <span class="hint">Runs on this PC only. The phone never sees it.</span>
    </label>
    <div class="row">
      <label class="field">
        <span class="td-label">Shell</span>
        <select
          class="input"
          value={action.shell ?? 'cmd'}
          onchange={(e) =>
            set({ shell: (e.currentTarget as HTMLSelectElement).value as 'cmd' | 'powershell' })}
        >
          <option value="cmd">Command Prompt</option>
          <option value="powershell">PowerShell</option>
        </select>
      </label>
      <label class="field">
        <span class="td-label">Window</span>
        <select
          class="input"
          value={action.mode ?? 'hidden'}
          onchange={(e) =>
            set({
              mode:
                (e.currentTarget as HTMLSelectElement).value === 'window' ? 'window' : undefined,
            })}
        >
          <option value="hidden">Hidden, report errors</option>
          <option value="window">Show a window</option>
        </select>
      </label>
    </div>
    <label class="field">
      <span class="td-label">Run in folder</span>
      <input
        class="input mono"
        value={action.workingDir ?? ''}
        placeholder="Your user folder"
        spellcheck="false"
        oninput={(e) =>
          set({ workingDir: (e.currentTarget as HTMLInputElement).value || undefined })}
      />
    </label>
  {:else if action.type === 'macro' && !nested}
    <ol class="steps">
      {#each action.steps ?? [] as step, i (i)}
        <li class="step">
          <div class="step__head">
            <span class="td-label">Step {String(i + 1).padStart(2, '0')}</span>
            <label class="delay">
              <span class="td-label">Wait, ms</span>
              <input
                class="input mono"
                type="number"
                min="0"
                max="60000"
                step="50"
                value={step.delayMs}
                oninput={(e) => {
                  const steps = [...(action.steps ?? [])];
                  steps[i] = {
                    ...step,
                    delayMs: Number((e.currentTarget as HTMLInputElement).value),
                  };
                  set({ steps });
                }}
              />
            </label>
            <button
              type="button"
              class="btn btn--small btn--ghost"
              aria-label={`Remove step ${i + 1}`}
              onclick={() => set({ steps: (action.steps ?? []).filter((_, j) => j !== i) })}
              disabled={(action.steps ?? []).length <= 1}
            >
              Remove
            </button>
          </div>
          <ActionFields
            action={step.action ?? { type: 'none' }}
            {pages}
            nested
            idPrefix={`${idPrefix}-step${i}`}
            onchange={(a) => {
              const steps = [...(action.steps ?? [])];
              steps[i] = { ...step, action: a };
              set({ steps });
            }}
          />
        </li>
      {/each}
    </ol>
    <button
      type="button"
      class="btn btn--small"
      disabled={(action.steps ?? []).length >= 50}
      onclick={() =>
        set({
          steps: [...(action.steps ?? []), { delayMs: 100, action: { type: 'hotkey', keys: '' } }],
        })}
    >
      Add step
    </button>
  {:else if action.type === 'obs'}
    <label class="field">
      <span class="td-label">OBS</span>
      <select
        class="input"
        value={action.op}
        onchange={(e) => set({ op: (e.currentTarget as HTMLSelectElement).value, mode: undefined })}
      >
        <option value="scene">Switch scene</option>
        <option value="stream">Streaming</option>
        <option value="record">Recording</option>
        <option value="mute">Mute a source</option>
      </select>
    </label>
    {#if action.op === 'scene'}
      <label class="field">
        <span class="td-label">Scene</span>
        <input
          class="input"
          list={id('scenes')}
          value={action.scene ?? ''}
          oninput={(e) => set({ scene: (e.currentTarget as HTMLInputElement).value })}
        />
        <datalist id={id('scenes')}>
          {#each scenes as s (s)}<option value={s}></option>{/each}
        </datalist>
        {#if scenes.length === 0}<span class="hint">
            Connect OBS (section 03) to pick from your scenes.
          </span>{/if}
      </label>
    {:else}
      {#if action.op === 'mute'}
        <label class="field">
          <span class="td-label">Audio source</span>
          <input
            class="input"
            list={id('inputs')}
            value={action.source ?? ''}
            oninput={(e) => set({ source: (e.currentTarget as HTMLInputElement).value })}
          />
          <datalist id={id('inputs')}>
            {#each inputs as s (s)}<option value={s}></option>{/each}
          </datalist>
        </label>
      {/if}
      <label class="field">
        <span class="td-label">Do</span>
        <select
          class="input"
          value={action.mode ?? 'toggle'}
          onchange={(e) => set({ mode: (e.currentTarget as HTMLSelectElement).value })}
        >
          <option value="toggle">Toggle</option>
          <option value="start">{action.op === 'mute' ? 'Mute' : 'Start'}</option>
          <option value="stop">{action.op === 'mute' ? 'Unmute' : 'Stop'}</option>
        </select>
      </label>
    {/if}
  {:else if action.type === 'page'}
    <label class="field">
      <span class="td-label">Page</span>
      <select
        class="input"
        value={action.pageId ?? ''}
        onchange={(e) => set({ pageId: (e.currentTarget as HTMLSelectElement).value })}
      >
        <option value="" disabled>Choose a page</option>
        {#each topPages as p (p.id)}<option value={p.id}>{p.name}</option>{/each}
      </select>
    </label>
  {:else if action.type === 'folder'}
    <label class="field">
      <span class="td-label">Folder</span>
      <select
        class="input"
        value={action.pageId ?? ''}
        onchange={(e) => set({ pageId: (e.currentTarget as HTMLSelectElement).value })}
      >
        <option value="" disabled>Choose a folder</option>
        {#each folders as p (p.id)}<option value={p.id}>{p.name}</option>{/each}
      </select>
      {#if folders.length === 0}<span class="hint">
          No folders yet. Use "New folder" above the grid.
        </span>{/if}
    </label>
  {:else if action.type === 'nowplaying'}
    <p class="hint">Shows the track, artist and album art. Pressing it plays or pauses.</p>
  {:else if action.type === 'back'}
    <p class="hint">Goes back out of a folder on the phone.</p>
  {/if}
</div>

<style>
  .fields {
    display: grid;
    gap: 12px;
  }

  .row {
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 10px;
  }

  .steps {
    display: grid;
    gap: 10px;
    margin: 0;
    padding: 0;
    list-style: none;
  }

  .step {
    padding: 10px;
    border: 1px solid var(--line);
    display: grid;
    gap: 10px;
  }

  .step__head {
    display: flex;
    align-items: center;
    gap: 10px;
  }

  .step__head > .td-label {
    flex: 1;
  }

  .delay {
    display: flex;
    align-items: center;
    gap: 6px;
  }

  .delay .input {
    width: 84px;
  }
</style>
