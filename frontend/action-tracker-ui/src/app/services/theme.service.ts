import { Injectable } from '@angular/core';
import { BehaviorSubject, Observable } from 'rxjs';
import { map } from 'rxjs/operators';

export type Theme = 'dark' | 'light';
const STORAGE_KEY = 'ku-theme';

@Injectable({ providedIn: 'root' })
export class ThemeService {
  readonly currentTheme$ = new BehaviorSubject<Theme>('dark');
  readonly isDark$: Observable<boolean> = this.currentTheme$.pipe(map(t => t === 'dark'));

  /** The user's choice; differs from the theme shown only while {@link showWithoutSaving} is in force. */
  private chosen: Theme = 'dark';

  initTheme(): void {
    const saved = localStorage.getItem(STORAGE_KEY) as Theme | null;
    this.applyTheme(saved === 'light' || saved === 'dark' ? saved : 'dark');
  }

  toggleTheme(): void {
    this.applyTheme(this.currentTheme$.value === 'dark' ? 'light' : 'dark');
  }

  setTheme(theme: Theme): void {
    this.applyTheme(theme);
  }

  /**
   * WO-2026-12 F-8: shows `theme` without making it the user's choice — the dashboard prints in light colours
   * whatever the theme. {@link showChosen} returns to the choice.
   */
  showWithoutSaving(theme: Theme): void {
    document.documentElement.setAttribute('data-theme', theme);
    if (this.currentTheme$.value !== theme) this.currentTheme$.next(theme);
  }

  /** Back to the user's choice after {@link showWithoutSaving}. */
  showChosen(): void {
    this.showWithoutSaving(this.chosen);
  }

  private applyTheme(theme: Theme): void {
    this.chosen = theme;
    document.documentElement.setAttribute('data-theme', theme);
    localStorage.setItem(STORAGE_KEY, theme);
    this.currentTheme$.next(theme);
  }
}
