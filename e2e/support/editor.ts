import { request, type APIRequestContext } from '@playwright/test';

/** Talks to the editor API the way the editor does: cookie from the tray URL, then JSON. */
export async function editorApi(editorUrl: string): Promise<APIRequestContext> {
  const origin = new URL(editorUrl).origin;
  const api = await request.newContext({ baseURL: origin });
  const login = await api.get(editorUrl, { maxRedirects: 0 });
  if (login.status() !== 302) throw new Error(`Editor login failed: ${login.status()}`);
  return api;
}

export async function putDeck(api: APIRequestContext, deck: unknown): Promise<void> {
  const response = await api.put('/api/deck', { data: deck });
  if (!response.ok()) throw new Error(`Saving the deck failed: ${await response.text()}`);
}
