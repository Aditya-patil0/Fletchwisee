export type Theme = 'dark' | 'light';

const THEME_KEY = 'fletchwisee_theme_v1';

/** Dark unless the user chose light earlier in this browser. Only the dashboards can be light. */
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
    : {
        panel:
          'border-white/[0.08] bg-[#1C122E]/78 shadow-[inset_0_1px_0_rgba(255,255,255,0.05),0_12px_30px_-20px_rgba(0,0,0,0.7)]',
        mutedText: 'text-[#A79FBE]',
      };
}

/** The dashboard classes, plus the ones the admin tabs share for controls and borders. */
export function getAdminStyles(theme: Theme) {
  return {
    ...getDashboardStyles(theme),
    ...(theme === 'light'
      ? {
          input: 'border-[#DCD6F5] bg-white text-[#141122] placeholder:text-[#6F688C]',
          button: 'border-[#D9D3F5] bg-white text-[#2F2A47] hover:bg-[#F5F2FE]',
          divider: 'border-[#DFDAFA]',
          divide: 'divide-[#ECE8FA]',
          errorText: 'text-[#E11D48]',
        }
      : {
          input: 'border-white/[0.14] bg-[#160D28] text-white placeholder:text-[#9088AB]',
          button: 'border-white/[0.14] bg-[#1C1230] text-[#DDD6EE] hover:bg-[#2A1D45]',
          divider: 'border-white/[0.08]',
          divide: 'divide-white/[0.07]',
          errorText: 'text-[#FB7185]',
        }),
  };
}
