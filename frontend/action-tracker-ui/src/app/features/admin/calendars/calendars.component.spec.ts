import { Component, input } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';

import { CalendarsComponent } from './calendars.component';
import { PlanningPeriodsComponent } from './planning-periods/planning-periods.component';
import { WorkCalendarService } from '../../../services/work-calendar.service';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { ToastService } from '../../../core/services/toast.service';
import { WorkCalendar } from '../../../models/work-calendar.model';

@Component({ selector: 'app-planning-periods', standalone: true, template: '' })
class StubPlanningPeriodsComponent {
  readonly calendars = input<WorkCalendar[]>([]);
}

const CALENDARS = [
  { id: 'K1', name: 'KU Standard', isDefault: true, isActive: true, isDeleted: false, timeZoneId: 'Asia/Dubai', days: [], exceptions: [] },
  { id: 'K2', name: 'Old', isDefault: false, isActive: true, isDeleted: true, timeZoneId: 'Asia/Dubai', days: [], exceptions: [] },
] as unknown as WorkCalendar[];

// WO-2026-12 F-4: the Calendars page has two tabs — Calendars and Planning periods (?tab=periods).
describe('CalendarsComponent tabs (WO-2026-12 F-4)', () => {
  let fixture: ComponentFixture<CalendarsComponent>;
  let query: BehaviorSubject<ReturnType<typeof convertToParamMap>>;
  let el: HTMLElement;

  async function render(tab: string | null): Promise<void> {
    query = new BehaviorSubject(convertToParamMap(tab ? { tab } : {}));
    const svc = jasmine.createSpyObj<WorkCalendarService>('WorkCalendarService', ['getAll', 'getUsage']);
    svc.getAll.and.returnValue(of({ success: true, data: CALENDARS } as any));
    svc.getUsage.and.returnValue(of({ success: true, data: { workspaces: [], hiddenWorkspaceCount: 0, inheritingWorkspaceCount: 0, isDefault: true } } as any));
    await TestBed.configureTestingModule({
      imports: [CalendarsComponent],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { queryParamMap: query.asObservable(), snapshot: { queryParamMap: query.value } } },
        { provide: WorkCalendarService, useValue: svc },
        { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['success', 'error']) },
        { provide: PermissionStateService, useValue: { permissions$: new BehaviorSubject<unknown[]>([]), hasPermission: () => true } },
      ],
    })
      .overrideComponent(CalendarsComponent, {
        remove: { imports: [PlanningPeriodsComponent] },
        add: { imports: [StubPlanningPeriodsComponent] },
      })
      .compileComponents();
    fixture = TestBed.createComponent(CalendarsComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    el = fixture.nativeElement as HTMLElement;
  }

  const tabs = () => Array.from(el.querySelectorAll<HTMLAnchorElement>('.cal-tabs a'));

  it('opens on the calendars, as before, with the tab bar above', async () => {
    await render(null);
    expect(tabs().map(a => (a.textContent ?? '').trim())).toEqual(['Calendars', 'Planning periods']);
    expect(tabs()[0].getAttribute('aria-current')).toBe('page');
    expect(tabs()[1].getAttribute('aria-current')).toBeNull();
    expect(el.querySelector('.cal-table')).not.toBeNull();
    expect(el.querySelector('#cal-new')).not.toBeNull();
    expect(el.querySelector('app-planning-periods')).toBeNull();
    expect(tabs()[1].getAttribute('href')).toContain('tab=periods');
  });

  it('?tab=periods shows the planning periods with the live calendars, and hides the calendar buttons', async () => {
    await render('periods');
    expect(tabs()[1].getAttribute('aria-current')).toBe('page');
    expect(el.querySelector('.cal-table')).toBeNull();
    expect(el.querySelector('#cal-new')).toBeNull();
    const periods = fixture.debugElement.query(d => d.componentInstance instanceof StubPlanningPeriodsComponent).componentInstance as StubPlanningPeriodsComponent;
    expect(periods.calendars().map(c => c.id)).toEqual(['K1']);
  });

  it('follows the address when it changes', async () => {
    await render(null);
    query.next(convertToParamMap({ tab: 'periods' }));
    fixture.detectChanges();
    expect(el.querySelector('app-planning-periods')).not.toBeNull();
    query.next(convertToParamMap({ tab: 'nonsense' }));
    fixture.detectChanges();
    expect(el.querySelector('app-planning-periods')).toBeNull();
    expect(el.querySelector('.cal-table')).not.toBeNull();
  });
});
