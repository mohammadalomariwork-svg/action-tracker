import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { BehaviorSubject, of, throwError } from 'rxjs';

import { OfficePerson, OfficeStaffSectionComponent } from './office-staff-section.component';
import { WorkspaceOfficeService } from '../../../../../services/workspace-office.service';
import { PermissionStateService } from '../../../../permissions/services/permission-state.service';
import { WorkspaceOfficeStaff } from '../../../../../models/workspace-office.model';
import { isShownHere } from '../../../../../core/http/server-reason';
import { f6 } from '../../../../../shared/testing/f6-fixtures';

// WO-2026-12 F-6 step 2 (owner decision of 2026-12-08): Workspace Settings → Office staff — the list with whether
// each person counts, adding one of the workspace's admins or members, removing, the server's reason in the section,
// and nothing to change for someone who does not manage the workspace or lacks Workspaces.Edit.
describe('OfficeStaffSectionComponent (WO-2026-12 F-6)', () => {
  let fixture: ComponentFixture<OfficeStaffSectionComponent>;
  let svc: jasmine.SpyObj<WorkspaceOfficeService>;
  let granted: Set<string>;

  const admins: OfficePerson[] = [{ userId: 'u-chief', userName: 'Mariam <Chief> of Staff', email: 'mariam@example.org' }];
  const members: OfficePerson[] = [
    { userId: 'u-member', userName: 'Hamad Member', email: 'hamad@example.org' },
    { userId: 'u-chief', userName: 'Mariam <Chief> of Staff', email: 'mariam@example.org' },
    { userId: 'u-gone', userName: 'Noura Inactive' },
    { userId: 'u-able', userName: 'Aisha Able' },
  ];

  async function render(list: WorkspaceOfficeStaff[] | 'fail', canManage = true,
    perms = ['Workspaces.View', 'Workspaces.Edit']): Promise<HTMLElement> {
    granted = new Set(perms);
    svc.getOfficeStaff.and.returnValue(list === 'fail'
      ? throwError(() => new HttpErrorResponse({ status: 500, error: {} }))
      : of({ success: true, data: list } as any));
    await TestBed.configureTestingModule({
      imports: [OfficeStaffSectionComponent],
      providers: [
        { provide: WorkspaceOfficeService, useValue: svc },
        {
          provide: PermissionStateService,
          useValue: {
            permissions$: new BehaviorSubject<unknown[]>([]),
            hasPermission: (area: string, action: string) => granted.has(`${area}.${action}`),
          },
        },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(OfficeStaffSectionComponent);
    fixture.componentRef.setInput('workspaceId', 'ws-1');
    fixture.componentRef.setInput('canManage', canManage);
    fixture.componentRef.setInput('admins', admins);
    fixture.componentRef.setInput('members', members);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  async function settle(): Promise<void> {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  function rows(el: HTMLElement): string[] {
    return Array.from(el.querySelectorAll('.os__item')).map(li =>
      li.querySelector('.os__title')!.textContent!.replace(/\s+/g, ' ').trim());
  }

  function options(el: HTMLElement): string[] {
    return Array.from(el.querySelectorAll<HTMLOptionElement>('#osPerson option')).map(o => o.textContent!.trim());
  }

  function choose(el: HTMLElement, userId: string): void {
    const select = el.querySelector<HTMLSelectElement>('#osPerson')!;
    select.value = userId;
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
  }

  beforeEach(() => {
    svc = jasmine.createSpyObj<WorkspaceOfficeService>('WorkspaceOfficeService',
      ['getHealthThresholds', 'setHealthThresholds', 'getOfficeStaff', 'addOfficeStaff', 'removeOfficeStaff']);
  });

  it('lists each person with whether their items count, as text only', async () => {
    const el = await render(f6().officeStaff);

    expect(svc.getOfficeStaff).toHaveBeenCalledOnceWith('ws-1');
    expect(rows(el)).toEqual([
      'Mariam <Chief> of Staff Counts',
      'Saeed Left Not counted: no longer an admin or member',
      'Noura Inactive Counts Inactive account',
    ]);
    expect(el.querySelector('.os__note')!.textContent!.trim()).toBe('2 of 3 count now.');
    expect(el.querySelector('#osHeading .badge')!.textContent!.trim()).toBe('3');
    const details = Array.from(el.querySelectorAll('.os__detail')).map(d => d.textContent!.replace(/\s+/g, ' ').trim());
    expect(details[0]).toBe('mariam@example.org · Added 5 Dec 2026 by Omar Admin');
    expect(details[2]).toBe('No e-mail · Added 9 Oct 2026');
    expect(el.querySelector('.os__name b, .os__name chief')).withContext('names are never HTML').toBeNull();
  });

  it('offers the admins and members not on the list, each once, by name', async () => {
    const el = await render(f6().officeStaff);

    expect(options(el)).toEqual([
      'Choose an admin or member…',
      'Aisha Able',
      'Hamad Member — hamad@example.org',
    ]);
    expect(el.querySelector<HTMLButtonElement>('#osAdd')!.disabled).withContext('nobody chosen').toBeTrue();
  });

  it('offers an admin who is not a member as well as a member who is not an admin', async () => {
    const el = await render(f6().officeStaff);
    fixture.componentRef.setInput('admins', [...admins, { userId: 'u-boss', userName: 'Zayed Admin Only', email: 'zayed@example.org' }]);
    fixture.componentRef.setInput('members', members.filter(m => m.userId !== 'u-able'));
    await settle();

    expect(options(el)).toEqual([
      'Choose an admin or member…',
      'Hamad Member — hamad@example.org',
      'Zayed Admin Only — zayed@example.org',
    ]);
  });

  it('adds the chosen person and reads the list again', async () => {
    const el = await render(f6().officeStaff);
    choose(el, 'u-member');
    svc.addOfficeStaff.and.returnValue(of({ success: true, data: f6().staffAdded } as any));
    svc.getOfficeStaff.and.returnValue(of({ success: true, data: [...f6().officeStaff, f6().staffAdded] } as any));

    el.querySelector<HTMLButtonElement>('#osAdd')!.click();
    await settle();

    expect(svc.addOfficeStaff).toHaveBeenCalledOnceWith('ws-1', 'u-member');
    expect(rows(el).length).toBe(4);
    expect(options(el)).toEqual(['Choose an admin or member…', 'Aisha Able']);
    expect(el.querySelector('[aria-live="polite"]')!.textContent).toContain('Added Hamad Member to the office staff.');
  });

  it('removes a person and reads the list again', async () => {
    const el = await render(f6().officeStaff);
    svc.removeOfficeStaff.and.returnValue(of({ success: true } as any));
    svc.getOfficeStaff.and.returnValue(of({ success: true, data: f6().officeStaff.filter(s => s.userId !== 'u-left') } as any));

    el.querySelector<HTMLButtonElement>('#osRemove-u-left')!.click();
    await settle();

    expect(svc.removeOfficeStaff).toHaveBeenCalledOnceWith('ws-1', 'u-left');
    expect(rows(el).length).toBe(2);
    expect(el.querySelector('.os__note')).withContext('everyone left counts').toBeNull();
    expect(el.querySelector('#osRemove-u-left')).toBeNull();
    expect(el.querySelector('[aria-live="polite"]')!.textContent).toContain('Removed Saeed Left from the office staff.');
  });

  it("shows the server's reason in the section, keeps the toast away and shows the current list", async () => {
    const el = await render(f6().officeStaff);
    choose(el, 'u-able');
    const refusal = new HttpErrorResponse({ status: 409, error: { message: 'Aisha Able is already on the office staff list.' } });
    svc.addOfficeStaff.and.returnValue(throwError(() => refusal));
    svc.getOfficeStaff.calls.reset();

    el.querySelector<HTMLButtonElement>('#osAdd')!.click();
    await settle();

    expect(el.querySelector('#osError')!.textContent).toContain('Aisha Able is already on the office staff list.');
    expect(isShownHere(refusal)).withContext('the error interceptor stays silent').toBeTrue();
    expect(svc.getOfficeStaff).toHaveBeenCalledTimes(1);
  });

  it('offers no add form and no remove buttons to someone who does not manage the workspace, or without Workspaces.Edit', async () => {
    let el = await render(f6().officeStaff, false);
    expect(rows(el).length).withContext('the list is shown to everyone').toBe(3);
    expect(el.querySelector('form')).toBeNull();
    expect(el.querySelector('[id^="osRemove-"]')).toBeNull();

    TestBed.resetTestingModule();
    el = await render(f6().officeStaff, true, ['Workspaces.View']);
    expect(rows(el).length).toBe(3);
    expect(el.querySelector('form')).toBeNull();
    expect(el.querySelector('[id^="osRemove-"]')).toBeNull();
  });

  it('says so when nobody is on the list, and when every admin and member is', async () => {
    let el = await render([]);
    expect(el.querySelector('.os__empty')!.textContent).toContain('Nobody is on the office staff list.');

    TestBed.resetTestingModule();
    const everyone = members.map((m, i) => ({ ...f6().staffAdded, userId: m.userId, fullName: m.userName, addedAt: `2026-12-0${i + 1}T08:00:00.000Z` }));
    el = await render(everyone);
    expect(options(el)).toEqual(['Every admin and member is on the list']);
    expect(el.querySelector<HTMLSelectElement>('#osPerson')!.disabled).toBeTrue();
  });

  it("reads the list again when the page's admins or members change", async () => {
    await render(f6().officeStaff);
    expect(svc.getOfficeStaff).toHaveBeenCalledTimes(1);

    fixture.componentRef.setInput('members', members.filter(m => m.userId !== 'u-gone'));
    await settle();
    expect(svc.getOfficeStaff).toHaveBeenCalledTimes(2);

    fixture.componentRef.setInput('members', [...members.filter(m => m.userId !== 'u-gone')]);
    await settle();
    expect(svc.getOfficeStaff).withContext('the same people: no second read').toHaveBeenCalledTimes(2);
  });

  it('says when the list could not be loaded', async () => {
    const el = await render('fail');
    expect(el.querySelector('[role="alert"]')!.textContent).toContain('The office staff list could not be loaded.');
    expect(el.querySelector('form')).toBeNull();
  });
});
