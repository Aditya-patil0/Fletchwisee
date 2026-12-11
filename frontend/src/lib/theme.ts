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

/** Classes shared by the dashboard tabs. */
export function getDashboardStyles(theme: Theme): { panel: string; mutedText: string } {
  return theme === 'light'
    ? {
        panel:
          'border-[#DFDAFA] bg-white/90 shadow-[0_8px_24px_-16px_rgba(67,56,202,0.22)]',
        mutedText: 'text-[#5E5878]',
      }
    : { panel: 'border-white/[0.09] bg-[#1E1432]/82', mutedText: 'text-[#9F96B8]' };
}
