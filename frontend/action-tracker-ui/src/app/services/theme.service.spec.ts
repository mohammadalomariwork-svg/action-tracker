import { TestBed } from '@angular/core/testing';

import { ThemeService } from './theme.service';

describe('ThemeService', () => {
  let theme: ThemeService;
  let savedStorage: string | null;
  let savedAttr: string | null;
  const shown = () => document.documentElement.getAttribute('data-theme');

  beforeEach(() => {
    savedStorage = localStorage.getItem('ku-theme');
    savedAttr = shown();
    theme = TestBed.inject(ThemeService);
  });

  afterEach(() => {
    if (savedStorage === null) localStorage.removeItem('ku-theme'); else localStorage.setItem('ku-theme', savedStorage);
    if (savedAttr === null) document.documentElement.removeAttribute('data-theme');
    else document.documentElement.setAttribute('data-theme', savedAttr);
  });

  it('a chosen theme is shown and saved', () => {
    theme.setTheme('light');
    expect(shown()).toBe('light');
    expect(localStorage.getItem('ku-theme')).toBe('light');
    theme.toggleTheme();
    expect(shown()).toBe('dark');
    expect(theme.currentTheme$.value).toBe('dark');
    expect(localStorage.getItem('ku-theme')).toBe('dark');
  });

  it('WO-2026-12 F-8: showWithoutSaving shows a theme without making it the choice; showChosen returns to the choice', () => {
    theme.setTheme('dark');
    const seen: string[] = [];
    const sub = theme.currentTheme$.subscribe(t => seen.push(t));
    theme.showWithoutSaving('light');
    expect(shown()).toBe('light');
    expect(theme.currentTheme$.value).toBe('light');
    expect(localStorage.getItem('ku-theme')).toBe('dark');
    theme.showWithoutSaving('light');
    expect(seen).withContext('no second emission for the same theme').toEqual(['dark', 'light']);
    theme.showChosen();
    expect(shown()).toBe('dark');
    expect(seen).toEqual(['dark', 'light', 'dark']);
    sub.unsubscribe();
  });

  it('initTheme reads the saved choice, which showChosen then returns to', () => {
    localStorage.setItem('ku-theme', 'light');
    theme.initTheme();
    theme.showWithoutSaving('dark');
    theme.showChosen();
    expect(shown()).toBe('light');
  });
});
