import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { BehaviorSubject, of, throwError } from 'rxjs';

import { HealthThresholdsSectionComponent } from './health-thresholds-section.component';
import { WorkspaceOfficeService } from '../../../../../services/workspace-office.service';
import { PermissionStateService } from '../../../../permissions/services/permission-state.service';
import { WorkspaceHealthThresholds } from '../../../../../models/workspace-office.model';
import { isShownHere } from '../../../../../core/http/server-reason';
import { f6 } from '../../../../../shared/testing/f6-fixtures';

// WO-2026-12 F-6 step 2 (AM-3): Workspace Settings → Project health thresholds — the pair in use for everyone,
// the choice between the system defaults and an own pair for this workspace's managers with Workspaces.Edit,
// the server's rules checked before a save, and the server's reason shown in the section.
describe('HealthThresholdsSectionComponent (WO-2026-12 F-6)', () => {
  let fixture: ComponentFixture<HealthThresholdsSectionComponent>;
  let svc: jasmine.SpyObj<WorkspaceOfficeService>;
  let granted: Set<string>;

  async function render(t: WorkspaceHealthThresholds | 'fail', canManage = true,
    perms = ['Workspaces.View', 'Workspaces.Edit']): Promise<HTMLElement> {
    granted = new Set(perms);
    svc.getHealthThresholds.and.returnValue(t === 'fail'
      ? throwError(() => new HttpErrorResponse({ status: 500, error: {} }))
      : of({ success: true, data: t } as any));
    await TestBed.configureTestingModule({
      imports: [HealthThresholdsSectionComponent],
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

    fixture = TestBed.createComponent(HealthThresholdsSectionComponent);
    fixture.componentRef.setInput('workspaceId', 'ws-1');
    fixture.componentRef.setInput('canManage', canManage);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  function scale(el: HTMLElement): string[] {
    return Array.from(el.querySelectorAll('.ht__scale li')).map(li => li.textContent!.replace(/\s+/g, ' ').trim());
  }

  function type(el: HTMLElement, id: string, value: string): void {
    const input = el.querySelector<HTMLInputElement>(`#${id}`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  function choose(el: HTMLElement, id: 'htModeDefaults' | 'htModeOwn'): void {
    const radio = el.querySelector<HTMLInputElement>(`#${id}`)!;
    radio.checked = true;
    radio.dispatchEvent(new Event('change'));
    fixture.detectChanges();
  }

  function saveButton(el: HTMLElement): HTMLButtonElement {
    return el.querySelector<HTMLButtonElement>('#htSave')!;
  }

  beforeEach(() => {
    svc = jasmine.createSpyObj<WorkspaceOfficeService>('WorkspaceOfficeService',
      ['getHealthThresholds', 'setHealthThresholds', 'getOfficeStaff', 'addOfficeStaff', 'removeOfficeStaff']);
  });

  it('shows the pair in use and where it comes from — the system defaults', async () => {
    const el = await render(f6().thresholdsDefaults);

    expect(svc.getHealthThresholds).toHaveBeenCalledOnceWith('ws-1');
    expect(scale(el)).toEqual([
      'Green: less than 1 working day late',
      'Amber: from 1 working day late',
      'Red: more than 10 working days late',
    ]);
    expect(el.querySelector('.ht__source')!.textContent).toContain('The system defaults');
    expect(el.querySelector<HTMLInputElement>('#htModeDefaults')!.checked).toBeTrue();
    expect(el.querySelector('#htAmber')).withContext('no fields while the defaults are chosen').toBeNull();
    expect(saveButton(el).disabled).withContext('nothing changed').toBeTrue();
    expect(el.querySelector('#htReset')).toBeNull();
  });

  it("shows this workspace's own pair with the fields filled in", async () => {
    const el = await render(f6().thresholdsOwn);

    expect(scale(el)).toEqual([
      'Green: less than 3 working days late',
      'Amber: from 3 working days late',
      'Red: more than 12 working days late',
    ]);
    expect(el.querySelector('.ht__source')!.textContent).toContain("This workspace's own thresholds");
    expect(el.querySelector<HTMLInputElement>('#htModeOwn')!.checked).toBeTrue();
    expect(el.querySelector<HTMLInputElement>('#htAmber')!.value).toBe('3');
    expect(el.querySelector<HTMLInputElement>('#htRed')!.value).toBe('12');
    expect(el.querySelector('label[for="htModeDefaults"]')!.textContent!.replace(/\s+/g, ' '))
      .toContain('amber from 1 working day, red above 10 working days');
  });

  it('offers no form to someone who does not manage the workspace, or without Workspaces.Edit', async () => {
    let el = await render(f6().thresholdsOwn, false);
    expect(scale(el).length).withContext('the pair in use is shown to everyone').toBe(3);
    expect(el.querySelector('form')).toBeNull();

    TestBed.resetTestingModule();
    el = await render(f6().thresholdsOwn, true, ['Workspaces.View']);
    expect(scale(el).length).toBe(3);
    expect(el.querySelector('form')).toBeNull();
  });

  it('starts an own pair from the system defaults and saves both values', async () => {
    const el = await render(f6().thresholdsDefaults);
    choose(el, 'htModeOwn');

    expect(el.querySelector<HTMLInputElement>('#htAmber')!.value).toBe('1');
    expect(el.querySelector<HTMLInputElement>('#htRed')!.value).toBe('10');
    expect(saveButton(el).disabled).withContext('choosing "own" is a change').toBeFalse();

    type(el, 'htAmber', '2');
    type(el, 'htRed', '7');
    svc.setHealthThresholds.and.returnValue(of({ success: true, data: {
      ...f6().thresholdsDefaults, amberFromWorkingDays: 2, redAboveWorkingDays: 7, usesSystemDefaults: false,
      effectiveAmberFromWorkingDays: 2, effectiveRedAboveWorkingDays: 7,
    } } as any));
    saveButton(el).click();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(svc.setHealthThresholds).toHaveBeenCalledOnceWith('ws-1', { amberFromWorkingDays: 2, redAboveWorkingDays: 7 });
    expect(scale(el)[1]).toBe('Amber: from 2 working days late');
    expect(saveButton(el).disabled).withContext('what is stored again').toBeTrue();
    expect(el.querySelector('[aria-live="polite"]')!.textContent)
      .toContain('Saved. Amber from 2 working days, red above 7 working days.');
  });

  it('goes back to the system defaults with both values null', async () => {
    const el = await render(f6().thresholdsOwn);
    choose(el, 'htModeDefaults');
    svc.setHealthThresholds.and.returnValue(of({ success: true, data: f6().thresholdsDefaults } as any));

    saveButton(el).click();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(svc.setHealthThresholds).toHaveBeenCalledOnceWith('ws-1', { amberFromWorkingDays: null, redAboveWorkingDays: null });
    expect(el.querySelector('.ht__source')!.textContent).toContain('The system defaults');
    expect(el.querySelector('[aria-live="polite"]')!.textContent).toContain('This workspace uses the system defaults.');
  });

  it('checks the pair as the server does and sends nothing when it is refused', async () => {
    const el = await render(f6().thresholdsOwn);
    const cases: Array<[string, string, string]> = [
      ['', '12', 'Set both thresholds, or neither to use the system defaults.'],
      ['3', '366', 'Each threshold must be between 0 and 365 working days.'],
      ['2.5', '12', 'Each threshold must be between 0 and 365 working days.'],
      ['12', '12', 'The amber threshold must be lower than the red threshold.'],
    ];
    for (const [amber, red, message] of cases) {
      type(el, 'htAmber', amber);
      type(el, 'htRed', red);
      saveButton(el).click();
      fixture.detectChanges();
      expect(el.querySelector('#htProblem')?.textContent?.trim()).withContext(`${amber} / ${red}`).toBe(message);
      expect(el.querySelector('#htAmber')!.getAttribute('aria-invalid')).toBe('true');
    }
    expect(svc.setHealthThresholds).not.toHaveBeenCalled();

    type(el, 'htAmber', '0');
    expect(el.querySelector('#htProblem')).withContext('typing clears the message').toBeNull();
  });

  it("shows the server's reason in the section and keeps the toast away", async () => {
    const el = await render(f6().thresholdsOwn);
    type(el, 'htRed', '20');
    const refusal = new HttpErrorResponse({ status: 403, error: { message: 'Only the admins of this workspace can change its settings.' } });
    svc.setHealthThresholds.and.returnValue(throwError(() => refusal));

    saveButton(el).click();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(el.querySelector('#htProblem')!.textContent).toContain('Only the admins of this workspace');
    expect(isShownHere(refusal)).withContext('the error interceptor stays silent').toBeTrue();
    expect(el.querySelector<HTMLInputElement>('#htRed')!.value).withContext('the values stay').toBe('20');
  });

  it('Undo changes puts back what is stored', async () => {
    const el = await render(f6().thresholdsOwn);
    type(el, 'htAmber', '5');
    el.querySelector<HTMLButtonElement>('#htReset')!.click();
    fixture.detectChanges();

    expect(el.querySelector<HTMLInputElement>('#htAmber')!.value).toBe('3');
    expect(el.querySelector('#htReset')).toBeNull();
    expect(saveButton(el).disabled).toBeTrue();
  });

  it('words amber 0 (the lowest pair, 0 / 1): only a project ahead of its baseline end is green', async () => {
    const el = await render(f6().thresholdsZero);
    expect(scale(el)).toEqual([
      'Green: ahead of the baseline end',
      'Amber: from 0 working days late',
      'Red: more than 1 working day late',
    ]);
  });

  it('says when the thresholds could not be loaded', async () => {
    const el = await render('fail');
    expect(el.querySelector('[role="alert"]')!.textContent).toContain('The project health thresholds could not be loaded.');
    expect(el.querySelector('form')).toBeNull();
  });
});
