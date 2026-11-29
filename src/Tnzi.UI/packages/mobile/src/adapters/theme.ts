/**
 * @tnzi/mobile/adapters/theme
 *
 * Light / dark is the `dark` class on `<html>`: the same class the
 * `@tnzi/ui` theme context writes and the engine's dark styles key on. This
 * adapter writes it for apps that drive the theme through the core
 * `ThemeAdapter` (the stores); an app that uses `@tnzi/ui`'s theme context
 * instead needs nothing here, the shell follows the class whoever writes it.
 */
import type { ThemeAdapter } from '@tnzi/core/adapters/theme';
import type { ThemeMode } from '@tnzi/core/types';
import { engineApp } from '../engine/framework7';

const DARK_CLASS = 'dark';

function prefersDark(): boolean {
  if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') return false;
  return window.matchMedia('(prefers-color-scheme: dark)').matches;
}

export function resolveMobileThemeMode(mode: ThemeMode): 'light' | 'dark' {
  if (mode === 'dark' || mode === 'light') return mode;
  return prefersDark() ? 'dark' : 'light';
}

export function createMobileThemeAdapter(): ThemeAdapter {
  return {
    applyTheme(mode: ThemeMode) {
      if (typeof document === 'undefined') return;
      const resolved = resolveMobileThemeMode(mode);
      const root = document.documentElement;
      root.classList.toggle(DARK_CLASS, resolved === 'dark');
      root.style.colorScheme = resolved;
    },

    getResolvedTheme(): 'light' | 'dark' {
      if (typeof document === 'undefined') return 'light';
      return document.documentElement.classList.contains(DARK_CLASS) ? 'dark' : 'light';
    },

    onSystemThemeChange(callback: (theme: 'light' | 'dark') => void) {
      if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') return () => {};
      const query = window.matchMedia('(prefers-color-scheme: dark)');
      const handler = (event: MediaQueryListEvent) => callback(event.matches ? 'dark' : 'light');
      query.addEventListener('change', handler);
      return () => query.removeEventListener('change', handler);
    },

    setPrimaryColor(color: string) {
      // The engine derives shades and an RGB triplet from the colour; with no
      // shell yet, the CSS token carries the colour alone.
      const app = engineApp();
      if (app?.setColorTheme) app.setColorTheme(color);
      else if (typeof document !== 'undefined') document.documentElement.style.setProperty('--tnzi-mobile-primary', color);
    },
  };
}
