/**
 * If the phone can reach the PC by its .local name, move the deck there before the user adds it
 * to the home screen, so the icon keeps working when the PC's IP address changes (spike 01).
 */
export async function localNameWorks(
  localName: string,
  port: number,
  pcName: string,
  timeoutMs = 1500,
): Promise<boolean> {
  const controller = new AbortController();
  const timer = window.setTimeout(() => controller.abort(), timeoutMs);
  try {
    const response = await fetch(`http://${localName}:${port}/api/ping`, {
      cache: 'no-store',
      signal: controller.signal,
    });
    if (!response.ok) return false;
    const body = (await response.json()) as { ok?: boolean; name?: string };
    return body.ok === true && body.name === pcName;
  } catch {
    return false;
  } finally {
    window.clearTimeout(timer);
  }
}

export function isIpAddress(hostname: string): boolean {
  return /^\d{1,3}(\.\d{1,3}){3}$/.test(hostname) || hostname.startsWith('[');
}
