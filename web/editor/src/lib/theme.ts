export type Theme = 'dark' | 'light' | 'system';

const KEY = 'tapdeck.editor.theme';

export function currentTheme(): Theme {
  const value = localStorage.getItem(KEY);
  return value === 'light' || value === 'system' ? value : 'dark';
}

/** Dark by default, as the brand; light or the OS setting when chosen. */
export function applyTheme(theme: Theme = currentTheme()): void {
  localStorage.setItem(KEY, theme);
  if (theme === 'dark') delete document.documentElement.dataset.theme;
  else document.documentElement.dataset.theme = theme;
}
