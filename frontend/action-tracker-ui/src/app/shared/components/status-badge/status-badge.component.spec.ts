import { TestBed } from '@angular/core/testing';

import { ActionStatus } from '../../../core/models/action-item.model';
import { API_ACTION_ITEMS, API_RECENT_ACTIVITY } from '../../testing/api-fixtures';
import { StatusBadgeComponent } from './status-badge.component';

describe('StatusBadgeComponent', () => {
  const EXPECTED = [
    ['To Do', 'badge--gray'], ['In Progress', 'badge--blue'], ['In Review', 'badge--purple'], ['Done', 'badge--green'],
    ['Overdue', 'badge--red'], ['Deferred', 'badge--amber'], ['Cancelled', 'badge--muted'],
  ];

  function render(status: unknown, code?: unknown): HTMLElement {
    const f = TestBed.createComponent(StatusBadgeComponent);
    f.componentRef.setInput('status', status);
    if (code !== undefined) f.componentRef.setInput('code', code);
    f.detectChanges();
    return f.nativeElement.querySelector('.badge') as HTMLElement;
  }

  it('reads an action item as the API sends it (camelCase string + statusCode)', () => {
    API_ACTION_ITEMS.forEach((item, i) => {
      const badge = render(item['status'], item['statusCode']);
      expect(badge.textContent?.trim()).withContext(String(item['status'])).toBe(EXPECTED[i][0]);
      expect(badge.classList).toContain(EXPECTED[i][1]);
      expect(badge.classList).toContain('badge');
    });
  });

  it('reads the string alone and /management\'s PascalCase recent activity', () => {
    API_ACTION_ITEMS.forEach((item, i) => expect(render(item['status']).textContent?.trim()).toBe(EXPECTED[i][0]));
    API_RECENT_ACTIVITY.forEach((a, i) => expect(render(a['status']).textContent?.trim()).toBe(EXPECTED[i][0]));
  });

  it('reads the numeric enum', () => {
    expect(render(ActionStatus.Overdue).textContent?.trim()).toBe('Overdue');
  });

  it('shows Unknown in grey for anything else', () => {
    for (const v of [undefined, null, 'archived', 42]) {
      const badge = render(v);
      expect(badge.textContent?.trim()).toBe('Unknown');
      expect(badge.classList).toContain('badge--gray');
    }
  });
});
