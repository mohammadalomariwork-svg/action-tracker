import { Component, input, output } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { BehaviorSubject, of, throwError } from 'rxjs';

import { PlanningPeriodsComponent } from './planning-periods.component';
import { PlanningPeriodService } from '../../../../services/planning-period.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { ToastService } from '../../../../core/services/toast.service';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { isShownHere } from '../../../../core/http/server-reason';
import { PlanningPeriod } from '../../../../models/planning-period.model';
import { WorkCalendar } from '../../../../models/work-calendar.model';
import { PLANNING_PERIOD_DATES_REQUIRED, PLANNING_PERIOD_NAME_REQUIRED } from '../../../../shared/utils/planning-period-rules.util';
// Generated from the DTOs with the API's JSON options (apishape F4Fixtures) — not written by hand.
import F4 from '../../../projects/components/project-dependencies/testing/api-fixtures-f4.json';

@Component({ selector: 'app-confirm-dialog', standalone: true, template: '' })
class StubConfirmDialogComponent {
  readonly title = input('');
  readonly message = input('');
  readonly confirmLabel = input('');
  readonly cancelLabel = input('');
  readonly danger = input(false);
  readonly confirmed = output<boolean>();
  opened = 0;
  open(): void { this.opened++; }
}

const clone = <T>(v: unknown): T => JSON.parse(JSON.stringify(v)) as T;
const adminPeriods = () => clone<PlanningPeriod[]>(F4.adminPeriods);
const deletedPeriod = () => clone<PlanningPeriod>(F4.deletedPeriod);
const createdPeriod = () => clone<PlanningPeriod>(F4.createdPeriod);
const ID = (n: number) => `f4000000-2222-4000-8000-00000000000${n}`;

const cal = (id: string, name: string, over: Partial<WorkCalendar> = {}) =>
  ({ id, name, isActive: true, isDeleted: false, isDefault: false, days: [], exceptions: [], ...over } as unknown as WorkCalendar);
const CALENDARS = [
  cal('f4000000-3333-4000-8000-000000000001', 'KU Standard', { isDefault: true }),
  cal('f4000000-3333-4000-8000-000000000003', 'Old hours', { isActive: false }),
];

// WO-2026-12 F-4: Admin Panel → Calendars → Planning periods — list, add / edit drawer, delete,
// show deleted + restore; New Calendars.Create, Edit / Restore Calendars.Edit, Delete Calendars.Delete.
describe('PlanningPeriodsComponent (WO-2026-12 F-4)', () => {
  let fixture: ComponentFixture<PlanningPeriodsComponent>;
  let svc: jasmine.SpyObj<PlanningPeriodService>;
  let toast: jasmine.SpyObj<ToastService>;
  let granted: Set<string>;
  let el: HTMLElement;

  beforeEach(() => {
    svc = jasmine.createSpyObj<PlanningPeriodService>('PlanningPeriodService', ['getAll', 'create', 'update', 'delete', 'restore']);
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error', 'info', 'warning']);
    svc.getAll.and.callFake((o: { includeDeleted?: boolean } = {}) =>
      of({ success: true, data: o.includeDeleted ? [...adminPeriods(), deletedPeriod()] : adminPeriods() } as any));
  });

  async function render(perms = ['Calendars.View', 'Calendars.Create', 'Calendars.Edit', 'Calendars.Delete']): Promise<void> {
    granted = new Set(perms);
    await TestBed.configureTestingModule({
      imports: [PlanningPeriodsComponent],
      providers: [
        { provide: PlanningPeriodService, useValue: svc },
        { provide: ToastService, useValue: toast },
        {
          provide: PermissionStateService,
          useValue: {
            permissions$: new BehaviorSubject<unknown[]>([]),
            hasPermission: (area: string, action: string) => granted.has(`${area}.${action}`),
          },
        },
      ],
    })
      .overrideComponent(PlanningPeriodsComponent, {
        remove: { imports: [ConfirmDialogComponent] },
        add: { imports: [StubConfirmDialogComponent] },
      })
      .compileComponents();
    fixture = TestBed.createComponent(PlanningPeriodsComponent);
    fixture.componentRef.setInput('calendars', CALENDARS);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    el = fixture.nativeElement as HTMLElement;
  }

  const text = (node: Element | null | undefined) => (node?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const rows = () => Array.from(el.querySelectorAll<HTMLTableRowElement>('.pp-table tbody tr'));
  const cells = (r: HTMLTableRowElement) => Array.from(r.querySelectorAll('td')).map(text);
  const dialog = () => fixture.debugElement.query(d => d.componentInstance instanceof StubConfirmDialogComponent).componentInstance as StubConfirmDialogComponent;
  const set = (id: string, value: string, event = 'input') => {
    const i = el.querySelector<HTMLInputElement | HTMLSelectElement>(`#${id}`)!;
    i.value = value;
    i.dispatchEvent(new Event(event));
    fixture.detectChanges();
  };
  const submit = () => {
    (el.querySelector('.pp-drawer button[type="submit"]') as HTMLButtonElement).click();
    fixture.detectChanges();
  };

  it('lists the periods with their dates, kind and calendar — a deleted calendar is said', async () => {
    await render();
    expect(svc.getAll).toHaveBeenCalledOnceWith({ includeDeleted: false });
    expect(rows().map(r => cells(r).slice(0, 4))).toEqual([
      ['Year-end freeze', '20 Dec 2026 – 3 Jan 2027 15 days', 'Freeze', 'KU Standard'],
      ['Registration week', '10–14 Jan 2027 5 days', 'Information', 'Every calendar'],
      ['Old freeze', '1–5 Feb 2027 5 days', 'Freeze', 'Ramadan hours Calendar deleted — applies to nothing'],
      ['Paused window Inactive', '1–7 Apr 2027 7 days', 'Freeze', 'Every calendar'],
    ]);
  });

  it('every control follows its permission', async () => {
    await render(['Calendars.View']);
    expect(el.querySelector('#pp-new')).toBeNull();
    expect(el.querySelector('[id^="pp-edit-"]')).toBeNull();
    expect(el.querySelector('[id^="pp-delete-"]')).toBeNull();
    expect(rows().length).toBe(4);
  });

  it('Edit without Delete, Delete without Edit', async () => {
    await render(['Calendars.View', 'Calendars.Edit']);
    expect(el.querySelectorAll('[id^="pp-edit-"]').length).toBe(4);
    expect(el.querySelector('[id^="pp-delete-"]')).toBeNull();
    TestBed.resetTestingModule();
    await render(['Calendars.View', 'Calendars.Delete']);
    expect(el.querySelector('[id^="pp-edit-"]')).toBeNull();
    expect(el.querySelectorAll('[id^="pp-delete-"]').length).toBe(4);
  });

  it('adds a period: every field sent, the calendar list = the active calendars', async () => {
    await render();
    (el.querySelector('#pp-new') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(Array.from(el.querySelector<HTMLSelectElement>('#pp-f-calendar')!.options).map(text)).toEqual(['Every calendar', 'KU Standard']);
    set('pp-f-name', '  New freeze ');
    set('pp-f-start', '2027-08-01', 'change');
    set('pp-f-end', '2027-08-10', 'change');
    set('pp-f-calendar', 'f4000000-3333-4000-8000-000000000001', 'change');
    svc.create.and.returnValue(of({ success: true, data: createdPeriod() } as any));
    submit();
    expect(svc.create).toHaveBeenCalledOnceWith({
      name: 'New freeze', startDate: '2027-08-01', endDate: '2027-08-10', kind: 'freeze',
      workCalendarId: 'f4000000-3333-4000-8000-000000000001', isActive: true,
    });
    expect(toast.success).toHaveBeenCalledWith('"New freeze" added.');
    expect(el.querySelector('.pp-drawer')).toBeNull();
  });

  it('checks the fields before sending (the server\'s messages)', async () => {
    await render();
    (el.querySelector('#pp-new') as HTMLButtonElement).click();
    fixture.detectChanges();
    submit();
    expect(Array.from(el.querySelectorAll('#pp-problems li')).map(text)).toEqual([PLANNING_PERIOD_NAME_REQUIRED, PLANNING_PERIOD_DATES_REQUIRED]);
    expect(svc.create).not.toHaveBeenCalled();
  });

  it('edits a period: its deleted calendar is kept and named; kind and active change', async () => {
    await render();
    (el.querySelector(`#pp-edit-${ID(4)}`) as HTMLButtonElement).click();
    fixture.detectChanges();
    const calendar = el.querySelector<HTMLSelectElement>('#pp-f-calendar')!;
    expect(Array.from(calendar.options).map(text)).toEqual(['Every calendar', 'KU Standard', 'Ramadan hours — deleted — applies to nothing']);
    expect(calendar.value).toBe('f4000000-3333-4000-8000-000000000002');
    (el.querySelector('#pp-f-kind-information') as HTMLInputElement).click();
    (el.querySelector('#pp-f-active') as HTMLInputElement).click();
    fixture.detectChanges();
    svc.update.and.returnValue(of({ success: true, data: adminPeriods()[2] } as any));
    submit();
    expect(svc.update).toHaveBeenCalledOnceWith(ID(4), {
      name: 'Old freeze', startDate: '2027-02-01', endDate: '2027-02-05', kind: 'information',
      workCalendarId: 'f4000000-3333-4000-8000-000000000002', isActive: false,
    });
  });

  it('shows the server\'s refusal in the drawer', async () => {
    await render();
    (el.querySelector(`#pp-edit-${ID(1)}`) as HTMLButtonElement).click();
    fixture.detectChanges();
    const err = new HttpErrorResponse({ status: 400, error: { success: false, message: 'That calendar was not found.' } });
    svc.update.and.returnValue(throwError(() => err));
    submit();
    expect(text(el.querySelector('#pp-form-error'))).toBe('That calendar was not found.');
    expect(isShownHere(err)).toBeTrue();
  });

  it('deletes after asking; Cancel deletes nothing', async () => {
    await render();
    (el.querySelector(`#pp-delete-${ID(1)}`) as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(dialog().opened).toBe(1);
    dialog().confirmed.emit(false);
    expect(svc.delete).not.toHaveBeenCalled();
    (el.querySelector(`#pp-delete-${ID(1)}`) as HTMLButtonElement).click();
    svc.delete.and.returnValue(of(undefined));
    dialog().confirmed.emit(true);
    fixture.detectChanges();
    expect(svc.delete).toHaveBeenCalledOnceWith(ID(1));
    expect(toast.success).toHaveBeenCalledWith('"Year-end freeze" deleted.');
  });

  it('shows the deleted ones on request and restores one (Calendars.Edit)', async () => {
    await render();
    const sw = el.querySelector<HTMLInputElement>('#pp-show-deleted')!;
    sw.checked = true;
    sw.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(svc.getAll).toHaveBeenCalledWith({ includeDeleted: true });
    const deleted = Array.from(el.querySelectorAll('.pp-deleted li'));
    expect(deleted.map(li => text(li.querySelector('.pp-name')))).toEqual(['Deleted window']);
    svc.restore.and.returnValue(of({ success: true, data: { ...deletedPeriod(), isDeleted: false } } as any));
    (deleted[0].querySelector('button') as HTMLButtonElement).click();
    expect(svc.restore).toHaveBeenCalledOnceWith(deletedPeriod().id);
    expect(toast.success).toHaveBeenCalledWith('"Deleted window" restored.');
  });

  it('Restore needs Calendars.Edit', async () => {
    await render(['Calendars.View', 'Calendars.Delete']);
    const sw = el.querySelector<HTMLInputElement>('#pp-show-deleted')!;
    sw.checked = true;
    sw.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelectorAll('.pp-deleted li').length).toBe(1);
    expect(el.querySelector('.pp-deleted li button')).toBeNull();
  });

  it('a failed load offers Try again', async () => {
    svc.getAll.and.returnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    await render();
    expect(text(el.querySelector('.pp-state'))).toContain('could not be loaded');
  });
});
