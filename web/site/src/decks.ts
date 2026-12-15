import type { KeyState, PhoneKey } from '@tapdeck/shared';

/** What a demo key does when tapped, so the page can show what the PC would do. */
export type Behaviour =
  | { type: 'toggle'; on: string; off: string }
  | { type: 'scene'; group: string; scene: string }
  | { type: 'play' }
  | { type: 'volume'; by?: number; set?: number }
  | { type: 'log'; text: string };

export interface DemoKey extends PhoneKey {
  does: Behaviour;
  /** Badge shown while lit, as on the real deck: LIVE, MUTED, REC. */
  badge?: string;
}

export interface DemoDeck {
  id: string;
  /** Tab label, and the page name in the phone's top bar. */
  name: string;
  /** The template this deck comes from, and one line about it. */
  template: string;
  blurb: string;
  keys: DemoKey[];
  initial: Record<string, KeyState>;
}

const RED = '#e5484d';
const playing: KeyState = { label: 'Night Drive', sub: 'Tapdeck Demo' };

// The first nine keys of each built-in template (src/Tapdeck.Core/Templates/TemplateCatalog.cs).
export const DECKS: DemoDeck[] = [
  {
    id: 'stream',
    name: 'Stream',
    template: 'Streamer',
    blurb: 'Go live, record, switch scenes and mute sources. Keys follow OBS.',
    keys: [
      {
        id: 'live',
        label: 'Go live',
        icon: 'builtin:live',
        color: RED,
        kind: 'action',
        badge: 'Live',
        does: { type: 'toggle', on: 'OBS · stream started', off: 'OBS · stream stopped' },
      },
      {
        id: 'mic',
        label: 'Mic',
        icon: 'builtin:mic',
        color: RED,
        kind: 'action',
        badge: 'Muted',
        does: { type: 'toggle', on: 'OBS · Mic/Aux muted', off: 'OBS · Mic/Aux on' },
      },
      {
        id: 'np',
        label: 'Now playing',
        icon: 'builtin:music',
        kind: 'action',
        does: { type: 'log', text: 'media · play/pause' },
      },
      {
        id: 'main',
        label: 'Main',
        icon: 'builtin:scene',
        kind: 'action',
        does: { type: 'scene', group: 'scene', scene: 'Main' },
      },
      {
        id: 'brb',
        label: 'BRB',
        icon: 'builtin:coffee',
        kind: 'action',
        does: { type: 'scene', group: 'scene', scene: 'BRB' },
      },
      {
        id: 'end',
        label: 'Ending',
        icon: 'builtin:door',
        kind: 'action',
        does: { type: 'scene', group: 'scene', scene: 'Ending' },
      },
      {
        id: 'rec',
        label: 'Record',
        icon: 'builtin:record',
        color: RED,
        kind: 'action',
        badge: 'Rec',
        does: { type: 'toggle', on: 'OBS · recording started', off: 'OBS · recording stopped' },
      },
      {
        id: 'cam',
        label: 'Camera',
        icon: 'builtin:camera',
        kind: 'folder',
        target: 'cam',
        does: { type: 'log', text: 'opens the Camera folder' },
      },
      {
        id: 'shot',
        label: 'Screenshot',
        icon: 'builtin:image',
        kind: 'action',
        does: { type: 'log', text: 'hotkey · Win+Shift+S' },
      },
    ],
    initial: { main: { on: true }, np: playing },
  },
  {
    id: 'meet',
    name: 'Meetings',
    template: 'Meetings',
    blurb: 'Mute every app at once, plus Teams, Zoom and Meet folders for camera, hand and leave.',
    keys: [
      {
        id: 'mute',
        label: 'Mute',
        icon: 'builtin:mic',
        color: RED,
        kind: 'action',
        badge: 'Muted',
        does: { type: 'toggle', on: 'every microphone muted', off: 'microphones back on' },
      },
      {
        id: 'sound',
        label: 'Sound',
        icon: 'builtin:speaker',
        kind: 'action',
        badge: 'Off',
        does: { type: 'toggle', on: 'speakers muted', off: 'speakers on' },
      },
      {
        id: 'hand',
        label: 'Call mute',
        icon: 'builtin:hand',
        kind: 'action',
        does: { type: 'log', text: 'hotkey · Win+Alt+K' },
      },
      {
        id: 'teams',
        label: 'Teams',
        icon: 'builtin:chat',
        color: '#a78bfa',
        kind: 'folder',
        target: 'teams',
        does: { type: 'log', text: 'opens the Teams folder' },
      },
      {
        id: 'zoom',
        label: 'Zoom',
        icon: 'builtin:video',
        color: '#4ea8f2',
        kind: 'folder',
        target: 'zoom',
        does: { type: 'log', text: 'opens the Zoom folder' },
      },
      {
        id: 'gmeet',
        label: 'Meet',
        icon: 'builtin:video',
        color: '#3ddc84',
        kind: 'folder',
        target: 'gmeet',
        does: { type: 'log', text: 'opens the Meet folder' },
      },
      {
        id: 'vdown',
        label: 'Volume down',
        icon: 'builtin:volume-down',
        kind: 'action',
        does: { type: 'volume', by: -5 },
      },
      {
        id: 'vup',
        label: 'Volume up',
        icon: 'builtin:volume-up',
        kind: 'action',
        does: { type: 'volume', by: 5 },
      },
      {
        id: 'brb',
        label: 'Be right back',
        icon: 'builtin:type',
        kind: 'action',
        does: { type: 'log', text: 'types "Be right back, 2 minutes."' },
      },
    ],
    initial: {},
  },
  {
    id: 'music',
    name: 'Music',
    template: 'Music',
    blurb: 'Now playing with album art, transport, and volume presets for any player.',
    keys: [
      {
        id: 'np',
        label: 'Now playing',
        icon: 'builtin:music',
        kind: 'action',
        does: { type: 'log', text: 'media · play/pause' },
      },
      {
        id: 'prev',
        label: 'Previous',
        icon: 'builtin:previous',
        kind: 'action',
        does: { type: 'log', text: 'media · previous track' },
      },
      { id: 'play', label: 'Play', icon: 'builtin:play', kind: 'action', does: { type: 'play' } },
      {
        id: 'next',
        label: 'Next',
        icon: 'builtin:next',
        kind: 'action',
        does: { type: 'log', text: 'media · next track' },
      },
      {
        id: 'vdown',
        label: 'Volume down',
        icon: 'builtin:volume-down',
        kind: 'action',
        does: { type: 'volume', by: -5 },
      },
      {
        id: 'vup',
        label: 'Volume up',
        icon: 'builtin:volume-up',
        kind: 'action',
        does: { type: 'volume', by: 5 },
      },
      {
        id: 'mute',
        label: 'Mute',
        icon: 'builtin:speaker',
        kind: 'action',
        badge: 'Muted',
        does: { type: 'toggle', on: 'speakers muted', off: 'speakers on' },
      },
      {
        id: 'quiet',
        label: 'Quiet',
        icon: 'builtin:moon',
        kind: 'action',
        does: { type: 'volume', set: 15 },
      },
      {
        id: 'spotify',
        label: 'Spotify',
        icon: 'builtin:headphones',
        color: '#3ddc84',
        kind: 'action',
        does: { type: 'log', text: 'opens Spotify' },
      },
    ],
    initial: { np: playing, play: { icon: 'builtin:pause', label: 'Pause' } },
  },
  {
    id: 'code',
    name: 'Code',
    template: 'Developer',
    blurb: 'git pull, tests, your editor and terminal, and the shortcuts you use all day.',
    keys: [
      {
        id: 'pull',
        label: 'git pull',
        icon: 'builtin:pull',
        color: '#4ea8f2',
        kind: 'action',
        does: { type: 'log', text: 'runs git pull --ff-only' },
      },
      {
        id: 'status',
        label: 'git status',
        icon: 'builtin:branch',
        kind: 'action',
        does: { type: 'log', text: 'runs git status in a window' },
      },
      {
        id: 'tests',
        label: 'Run tests',
        icon: 'builtin:test',
        color: '#3ddc84',
        kind: 'action',
        does: { type: 'log', text: 'runs npm test' },
      },
      {
        id: 'open',
        label: 'Open repo',
        icon: 'builtin:code',
        kind: 'action',
        does: { type: 'log', text: 'runs code .' },
      },
      {
        id: 'folder',
        label: 'Repo folder',
        icon: 'builtin:folder',
        kind: 'action',
        does: { type: 'log', text: 'opens the repo folder' },
      },
      {
        id: 'term',
        label: 'Terminal',
        icon: 'builtin:terminal',
        kind: 'action',
        does: { type: 'log', text: 'opens Windows Terminal in the repo' },
      },
      {
        id: 'cmds',
        label: 'Commands',
        icon: 'builtin:keyboard',
        kind: 'action',
        does: { type: 'log', text: 'hotkey · Ctrl+Shift+P' },
      },
      {
        id: 'find',
        label: 'Find in files',
        icon: 'builtin:search',
        kind: 'action',
        does: { type: 'log', text: 'hotkey · Ctrl+Shift+F' },
      },
      {
        id: 'fmt',
        label: 'Format',
        icon: 'builtin:sparkles',
        kind: 'action',
        does: { type: 'log', text: 'hotkey · Shift+Alt+F' },
      },
    ],
    initial: {},
  },
];
