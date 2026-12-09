import { ElementRef, Injector, Signal, afterNextRender } from '@angular/core';

/**
 * Moves focus to a screen's heading once it is drawn (screen readers then announce the new screen). The app renders
 * on the next animation frame (`eventCoalescing`), so this uses `afterNextRender`, never a timer.
 */
export function focusHeading(heading: Signal<ElementRef<HTMLElement> | undefined>, injector: Injector): void {
  afterNextRender(() => heading()?.nativeElement.focus(), { injector });
}
