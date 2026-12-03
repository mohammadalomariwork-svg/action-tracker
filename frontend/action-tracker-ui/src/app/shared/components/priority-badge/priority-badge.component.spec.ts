import { TestBed } from '@angular/core/testing';

import { ActionPriority } from '../../../core/models/action-item.model';
import { API_ACTION_ITEMS } from '../../testing/api-fixtures';
import { PriorityBadgeComponent } from './priority-badge.component';

describe('PriorityBadgeComponent', () => {
  const EXPECTED: Record<number, [string, string]> = {
    1: ['Low', 'badge--green'], 2: ['Medium', 'badge--yellow'], 3: ['High', 'badge--orange'], 4: ['Critical', 'badge--red'],
  };

  function render(priority: unknown, code?: unknown): HTMLElement {
    const f = TestBed.createComponent(PriorityBadgeComponent);
    f.componentRef.setInput('priority', priority);
    if (code !== undefined) f.componentRef.setInput('code', code);
    f.detectChanges();
    return f.nativeElement.querySelector('.badge') as HTMLElement;
  }

  it('reads an action item as the API sends it (camelCase string + priorityCode)', () => {
    const seen = new Set<string>();
    for (const item of API_ACTION_ITEMS) {
      const [label, cls] = EXPECTED[item['priorityCode'] as number];
      expect(typeof item['priority']).toBe('string');
      const badge = render(item['priority'], item['priorityCode']);
      expect(badge.textContent?.trim()).withContext(String(item['priority'])).toBe(label);
      expect(badge.classList).toContain(cls);
      expect(render(item['priority']).textContent?.trim()).withContext('string alone').toBe(label);
      seen.add(label);
    }
    expect([...seen].sort()).toEqual(['Critical', 'High', 'Low', 'Medium']);
  });

  it('reads the numeric enum; Unknown in grey for anything else', () => {
    expect(render(ActionPriority.High).textContent?.trim()).toBe('High');
    const badge = render('urgent');
    expect(badge.textContent?.trim()).toBe('Unknown');
    expect(badge.classList).toContain('badge--gray');
  });
});
