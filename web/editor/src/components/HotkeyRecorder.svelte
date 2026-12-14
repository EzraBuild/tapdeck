<script lang="ts">
  interface Props {
    value: string;
    onchange: (value: string) => void;
    id?: string;
  }

  let { value, onchange, id }: Props = $props();
  let recording = $state(false);

  const NAMES: Record<string, string> = {
    ' ': 'space',
    ArrowLeft: 'left',
    ArrowRight: 'right',
    ArrowUp: 'up',
    ArrowDown: 'down',
    Escape: 'esc',
    Enter: 'enter',
    Backspace: 'backspace',
    Delete: 'delete',
    Insert: 'insert',
    Home: 'home',
    End: 'end',
    PageUp: 'pageup',
    PageDown: 'pagedown',
    Tab: 'tab',
    PrintScreen: 'printscreen',
    Pause: 'pause',
    MediaPlayPause: 'playpause',
    MediaTrackNext: 'nexttrack',
    MediaTrackPrevious: 'prevtrack',
    '+': 'plus',
    '-': 'minus',
    '/': 'slash',
    ',': 'comma',
    '.': 'period',
    ';': 'semicolon',
    "'": 'quote',
    '[': 'bracketleft',
    ']': 'bracketright',
    '\\': 'backslash',
    '`': 'backquote',
    '=': 'equals',
  };

  /** Turns a key event into "ctrl+shift+m". Returns null while only modifiers are held. */
  function chord(e: KeyboardEvent): string | null {
    if (['Control', 'Shift', 'Alt', 'Meta', 'OS'].includes(e.key)) return null;
    let key = NAMES[e.key] ?? e.key;
    if (/^Key[A-Z]$/.test(e.code)) key = e.code.slice(3).toLowerCase();
    else if (/^Digit\d$/.test(e.code)) key = e.code.slice(5);
    else if (/^F\d{1,2}$/.test(e.key)) key = e.key.toLowerCase();
    else key = key.toLowerCase();
    const parts = [];
    if (e.ctrlKey) parts.push('ctrl');
    if (e.shiftKey) parts.push('shift');
    if (e.altKey) parts.push('alt');
    if (e.metaKey) parts.push('win');
    parts.push(key);
    return parts.join('+');
  }

  function keydown(e: KeyboardEvent) {
    if (!recording) return;
    // Tab still leaves the field unless a modifier is held, so keyboard users aren't trapped.
    if (e.key === 'Tab' && !e.ctrlKey && !e.altKey && !e.metaKey) {
      recording = false;
      return;
    }
    e.preventDefault();
    if (e.key === 'Escape' && !e.ctrlKey && !e.shiftKey && !e.altKey) {
      recording = false;
      return;
    }
    const value = chord(e);
    if (value) {
      onchange(value);
      recording = false;
    }
  }
</script>

<div class="recorder">
  <input
    {id}
    class="input mono"
    value={recording ? 'Press the keys…' : value}
    readonly={recording}
    placeholder="ctrl+shift+m"
    spellcheck="false"
    autocomplete="off"
    aria-describedby={id ? `${id}-hint` : undefined}
    onkeydown={keydown}
    oninput={(e) => onchange((e.currentTarget as HTMLInputElement).value)}
    onblur={() => (recording = false)}
  />
  <button
    type="button"
    class="btn btn--small"
    class:active={recording}
    onclick={(e) => {
      recording = !recording;
      ((e.currentTarget as HTMLElement).previousElementSibling as HTMLInputElement)?.focus();
    }}
  >
    {recording ? 'Cancel' : 'Record'}
  </button>
</div>
{#if id}
  <p class="hint" id={`${id}-hint`}>
    Type it (ctrl, shift, alt, win, then a key) or press Record and press the keys. Win+L locks the
    PC.
  </p>
{/if}

<style>
  .recorder {
    display: flex;
    gap: 6px;
  }

  .recorder .input {
    flex: 1;
  }

  .active {
    border-color: var(--accent);
    color: var(--accent-text);
  }
</style>
