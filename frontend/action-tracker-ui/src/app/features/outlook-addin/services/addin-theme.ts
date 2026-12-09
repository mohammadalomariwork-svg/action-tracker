import { Theme } from '../../../services/theme.service';

/**
 * WO-2026-13 O-3: the app theme that matches Office's — dark when Office's background colour is dark, light when it
 * is light; without one, the system's preference. Applied with `ThemeService.showWithoutSaving`, so the theme a user
 * chose in the web app is never changed by the pane.
 */
export function themeForOffice(background: string | null, prefersDark: boolean): Theme {
  const luminance = background ? relativeLuminance(background) : null;
  if (luminance === null) return prefersDark ? 'dark' : 'light';
  return luminance < 0.4 ? 'dark' : 'light';
}

/** WCAG relative luminance of a `#rgb` / `#rrggbb` colour; null for anything else. */
export function relativeLuminance(colour: string): number | null {
  const hex = colour.trim().replace(/^#/, '');
  const full = /^[0-9a-f]{3}$/i.test(hex) ? hex.split('').map(c => c + c).join('') : hex;
  if (!/^[0-9a-f]{6}$/i.test(full)) return null;
  const [r, g, b] = [0, 2, 4].map(i => {
    const c = parseInt(full.slice(i, i + 2), 16) / 255;
    return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}
