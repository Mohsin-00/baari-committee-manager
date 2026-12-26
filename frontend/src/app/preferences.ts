export type Theme = 'system' | 'light' | 'dark';

const systemDark = matchMedia('(prefers-color-scheme: dark)');
export const readTheme = () => (localStorage.getItem('baari.theme') as Theme | null) ?? 'system';

export function applyTheme() {
  const theme = readTheme();
  document.documentElement.dataset.theme = theme === 'dark' || (theme === 'system' && systemDark.matches) ? 'dark' : 'light';
}

export function saveTheme(theme: Theme) {
  if (theme === 'system') localStorage.removeItem('baari.theme');
  else localStorage.setItem('baari.theme', theme);
  applyTheme();
}

systemDark.addEventListener('change', applyTheme);

/** True once somebody picked a language on this device. Until then their account decides. */
export const languageWasChosen = () => localStorage.getItem('baari.language') !== null;
