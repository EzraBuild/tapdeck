import { renderKey, type KeyState, type PhoneKey } from '@tapdeck/shared';
import type { Key } from './model';

/** The phone's view of an editor key, so the preview uses the exact renderer the phone uses. */
export function toPhoneKey(key: Key): PhoneKey {
  const t = key.action.type;
  return {
    id: key.id,
    label: key.label,
    icon: key.icon ?? undefined,
    color: key.color ?? undefined,
    kind: t === 'page' ? 'page' : t === 'folder' ? 'folder' : t === 'back' ? 'back' : 'action',
    target: t === 'page' || t === 'folder' ? key.action.pageId : undefined,
  };
}

interface KeyViewParams {
  key: Key | null;
  state?: KeyState;
  /** In the editor every slot stays reachable, including empty ones. */
  label: string;
  tabindex: number;
}

/** Svelte action: draws a key with the shared renderer and redraws when the key changes. */
export function keyView(node: HTMLElement, params: KeyViewParams) {
  const draw = (p: KeyViewParams) => {
    renderKey(node, p.key ? toPhoneKey(p.key) : null, p.state);
    node.removeAttribute('aria-hidden');
    node.setAttribute('aria-label', p.label);
    node.tabIndex = p.tabindex;
  };
  draw(params);
  return {
    update(next: KeyViewParams) {
      draw(next);
    },
  };
}
