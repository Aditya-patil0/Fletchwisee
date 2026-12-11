export type Theme = 'dark' | 'light';

const THEME_KEY = 'fletchwise_theme_v1';

/** Dark unless the user chose light earlier in this browser. Only the dashboard can be light. */
export function loadTheme(): Theme {
  try {
    return window.localStorage.getItem(THEME_KEY) === 'light' ? 'light' : 'dark';
  } catch {
    return 'dark';
  }
}

export function saveTheme(theme: Theme): void {
  try {
    window.localStorage.setItem(THEME_KEY, theme);
  } catch {
    // Storage blocked: the choice lasts until the page is closed.
  }
}
