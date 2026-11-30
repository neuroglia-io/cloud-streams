export type ColorMode = 'light' | 'dark';

export const getTheme = (): ColorMode => (document.documentElement.dataset.theme === 'light' ? 'light' : 'dark');

export const setTheme = (theme: ColorMode): void => {
  document.documentElement.setAttribute('data-theme', theme);
  localStorage.setItem('theme', theme);
};

/** Binds the theme toggles of the page: a checked toggle selects the light theme */
export const initializeThemeToggle = (): void => {
  document.querySelectorAll<HTMLInputElement>('[data-theme-toggle]').forEach((toggle) => {
    toggle.checked = getTheme() === 'light';
    toggle.addEventListener('change', () => setTheme(toggle.checked ? 'light' : 'dark'));
  });
};
