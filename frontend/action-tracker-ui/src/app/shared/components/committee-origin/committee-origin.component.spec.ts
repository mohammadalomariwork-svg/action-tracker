import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { environment } from '../../../../environments/environment';
import { errorInterceptor } from '../../../core/interceptors/error.interceptor';
import { ActionSourceName } from '../../../core/models/action-item.model';
import { ToastService } from '../../../core/services/toast.service';
import { cm2 } from '../../testing/cm2-fixtures';
import { CommitteeOriginComponent } from './committee-origin.component';

@Component({
  standalone: true,
  imports: [CommitteeOriginComponent],
  template: `<app-committee-origin [actionItemId]="id()" [source]="source()" />`,
})
class HostComponent {
  readonly id = signal<string | null>(cm2().ids.item);
  readonly source = signal<ActionSourceName>('meeting');
}

describe('CommitteeOriginComponent (WO-2026-15 CM-2) — "From committee" on the action item page', () => {
  const url = (id: string) => `${environment.apiBaseUrl}/action-items/${id}/committee-origin`;
  let f: ComponentFixture<HostComponent>;
  let http: HttpTestingController;
  let toast: jasmine.SpyObj<ToastService>;

  beforeEach(() => {
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error', 'warning', 'info']);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        { provide: ToastService, useValue: toast },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => { f.destroy(); http.verify(); });

  function render(source: ActionSourceName = 'meeting', id: string | null = cm2().ids.item): void {
    f = TestBed.createComponent(HostComponent);
    f.componentInstance.source.set(source);
    f.componentInstance.id.set(id);
    f.detectChanges();
  }
  const line = () => (f.nativeElement as HTMLElement).querySelector<HTMLElement>('.co');
  const text = () => line()?.textContent?.replace(/\s+/g, ' ').trim() ?? null;

  it('asks once for a Meeting item and names the committee, the meeting, its date and the action', () => {
    render();
    http.expectOne(url(cm2().ids.item)).flush(cm2().origin);
    f.detectChanges();
    expect(text()).toBe('From committee — IT Steering Committee (ITC), Meeting 12, Dec 8, 2026, Action 3');
  });

  it('their words as text, each with dir="auto"', () => {
    render();
    http.expectOne(url(cm2().ids.item)).flush(cm2().originArabic);
    f.detectChanges();
    expect(text()).toBe('From committee — لجنة الشؤون الأكاديمية (AAC), Meeting 4, Jan 5, 2027, Action 7');
    expect([...line()!.querySelectorAll('span[dir="auto"]')].map(s => s.textContent)).toEqual(
      ['لجنة الشؤون الأكاديمية', 'AAC', 'Meeting 4', 'Action 7']);
  });

  it('leaves out a meeting or action number the committees system did not send', () => {
    render();
    http.expectOne(url(cm2().ids.item)).flush(cm2().originBare);
    f.detectChanges();
    expect(text()).toBe('From committee — Finance Committee (FC), Nov 30, 2026');
  });

  it('asks nothing for an item of any other source (the server answers 404 for them)', () => {
    for (const source of ['manual', 'email', 'projectMilestone'] as const) {
      render(source);
      http.expectNone(r => r.url.endsWith('/committee-origin'));
      expect(line()).withContext(source).toBeNull();
      f.destroy();
    }
    render('meeting', null);
    http.expectNone(r => r.url.endsWith('/committee-origin'));
  });

  it('a 404 (not from the inbox) or a failure draws nothing and is not toasted', async () => {
    render();
    http.expectOne(url(cm2().ids.item)).flush(cm2().originNone, { status: 404, statusText: 'Not Found' });
    await new Promise(r => setTimeout(r));
    f.detectChanges();
    expect(line()).toBeNull();
    f.destroy();
    render();
    http.expectOne(url(cm2().ids.item)).flush(null, { status: 500, statusText: 'Error' });
    await new Promise(r => setTimeout(r));
    f.detectChanges();
    expect(line()).toBeNull();
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('another item: the old line goes at once and the new item is asked for', () => {
    render();
    http.expectOne(url(cm2().ids.item)).flush(cm2().origin);
    f.detectChanges();
    f.componentInstance.id.set('other-id');
    f.detectChanges();
    expect(line()).toBeNull();
    http.expectOne(url('other-id')).flush(cm2().originBare);
    f.detectChanges();
    expect(text()).toContain('Finance Committee');
  });
});
