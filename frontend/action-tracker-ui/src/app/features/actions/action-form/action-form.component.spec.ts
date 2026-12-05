import { TestBed } from '@angular/core/testing';

import { API_ACTION_ITEMS } from '../../../shared/testing/api-fixtures';
import { provideApi } from '../../../shared/testing/api-responder';
import { ActionFormComponent } from './action-form.component';

describe('ActionFormComponent — an edit starts from the item\'s own status and priority', () => {
  for (const [index, status, priority] of [[0, 'To Do', 'Low'], [2, 'In Review', 'High'], [5, 'Deferred', 'Medium'], [6, 'Cancelled', 'High']] as const) {
    it(`${status} / ${priority}`, () => {
      const item = API_ACTION_ITEMS[index];
      const api = provideApi({ [`/action-items/${item['id']}`]: item, '/workspaces': [] }, { id: item['id'] as string });
      TestBed.configureTestingModule({ providers: api.providers });
      const f = TestBed.createComponent(ActionFormComponent);
      f.detectChanges();
      f.detectChanges();
      const host = f.nativeElement as HTMLElement;
      const chosen = (id: string) => host.querySelector<HTMLSelectElement>(id)!.selectedOptions[0]?.textContent!.trim();
      expect(chosen('select#status')).toBe(status);
      expect(+f.componentInstance.form.get('status')!.value).toBe(item['statusCode'] as number);
      expect(+f.componentInstance.form.get('priority')!.value).toBe(item['priorityCode'] as number);
      expect(chosen('select#priority')).toContain(priority);
      f.destroy();
    });
  }
});
