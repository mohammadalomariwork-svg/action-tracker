import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { of, throwError } from 'rxjs';

import { RiskFormComponent } from './risk-form.component';
import { ProjectRiskService } from '../../../services/project-risk.service';
import { WorkspaceService } from '../../workspaces/services/workspace.service';
import { ProjectPeopleService } from '../../../services/project-people.service';
import { ToastService } from '../../../core/services/toast.service';
import { ProjectRisk, UpdateProjectRisk, CreateProjectRisk } from '../../../models/project-risk.model';
import { isShownHere } from '../../../core/http/server-reason';
import { RISK_DUE_DATE_PAST_MESSAGE, firstAcceptedNewRiskDueDate } from '../../../shared/utils/risk-form.util';

function risk(over: Partial<ProjectRisk> = {}): ProjectRisk {
  return {
    id: 'R1', riskCode: 'RISK-001', projectId: 'P1', projectName: 'Portal',
    title: 'Vendor delay', description: 'The vendor may be late.', category: 'Schedule',
    probabilityScore: 3, impactScore: 4, riskScore: 12, riskRating: 'High', status: 'Open', kind: 'Risk',
    identifiedDate: '2026-11-01T08:00:00.000Z', createdAt: '2026-11-01T08:00:00.000Z', updatedAt: '2026-11-20T10:15:30.123Z',
    ...over,
  };
}

// WO-2026-11 P-5: the risk form — the closed date kept on an edit, the create rule for the due date,
// and a refused save shown in the form.
describe('RiskFormComponent (WO-2026-11 P-5)', () => {
  let fixture: ComponentFixture<RiskFormComponent>;
  let svc: jasmine.SpyObj<ProjectRiskService>;
  let toast: jasmine.SpyObj<ToastService>;
  let host: HTMLElement;

  async function render(existing: ProjectRisk | null): Promise<void> {
    svc = jasmine.createSpyObj<ProjectRiskService>('ProjectRiskService', ['createRisk', 'updateRisk']);
    svc.updateRisk.and.callFake((_p: string, _r: string, dto: UpdateProjectRisk) =>
      of({ success: true, data: risk({ status: dto.status }) } as any));
    svc.createRisk.and.callFake(() => of({ success: true, data: risk() } as any));
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error', 'warning', 'info']);
    await TestBed.configureTestingModule({
      imports: [RiskFormComponent],
      providers: [
        { provide: ProjectRiskService, useValue: svc },
        { provide: WorkspaceService, useValue: { getAssignableUsers: () => of({ success: true, data: [] }) } },
        { provide: ProjectPeopleService, useValue: { assignableUsers: () => of({ success: true, data: [] }) } },
        { provide: ToastService, useValue: toast },
      ],
    }).compileComponents();
    fixture = TestBed.createComponent(RiskFormComponent);
    fixture.componentInstance.projectId = 'P1';
    fixture.componentInstance.workspaceId = 'W1';
    fixture.componentInstance.risk = existing;
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  const form = () => fixture.componentInstance.form;
  const dueInput = () => host.querySelector('#riskDueDate') as HTMLInputElement;
  const submitBtn = () => host.querySelector('button[type="submit"]') as HTMLButtonElement;
  const sentUpdate = (): UpdateProjectRisk => svc.updateRisk.calls.mostRecent().args[2];
  const sentCreate = (): CreateProjectRisk => svc.createRisk.calls.mostRecent().args[1];

  function fillNew(due: string): void {
    form().patchValue({ title: 'Budget cut', description: 'Funding may shrink.', category: 'Budget', dueDate: due });
    form().controls.dueDate.markAsTouched();
    fixture.detectChanges();
  }

  describe('closed date on an edit (ProjectRiskService.UpdateAsync copies it from the request)', () => {
    const closed = risk({ status: 'Closed', closedDate: '2026-11-20T10:15:30.123Z' });

    it('sends the stored closed date back when a Closed risk stays Closed', async () => {
      await render(closed);
      form().patchValue({ title: 'Vendor delay (typo fixed)' });
      fixture.componentInstance.submit();
      expect(svc.updateRisk).toHaveBeenCalledTimes(1);
      expect(sentUpdate().status).toBe('Closed');
      expect(sentUpdate().closedDate).toBe('2026-11-20T10:15:30.123Z');
      expect(sentUpdate().title).toBe('Vendor delay (typo fixed)');
    });

    it('sends no closed date when a Closed risk is reopened (the server clears it)', async () => {
      await render(closed);
      form().patchValue({ status: 'Open' });
      fixture.componentInstance.submit();
      expect(sentUpdate().status).toBe('Open');
      expect(sentUpdate().closedDate).toBeUndefined();
    });

    it('sends no closed date when an open risk is closed (the server sets it)', async () => {
      await render(risk({ status: 'Mitigating' }));
      form().patchValue({ status: 'Closed' });
      fixture.componentInstance.submit();
      expect(sentUpdate().status).toBe('Closed');
      expect(sentUpdate().closedDate).toBeUndefined();
    });
  });

  describe('due date of a new risk (CreateProjectRiskDtoValidator: in the future)', () => {
    it('limits the date field to the first date the server accepts', async () => {
      await render(null);
      expect(dueInput().getAttribute('min')).toBe(firstAcceptedNewRiskDueDate());
    });

    it('refuses today (UTC) and earlier with the reason under the field, and sends nothing', async () => {
      await render(null);
      const todayUtc = new Date().toISOString().slice(0, 10);
      for (const due of [todayUtc, '2020-05-01']) {
        fillNew(due);
        expect(form().controls.dueDate.hasError('pastDueDate')).withContext(due).toBeTrue();
        const problem = host.querySelector('#riskDueDateError') as HTMLElement;
        expect(problem?.textContent?.trim()).withContext(due).toBe(RISK_DUE_DATE_PAST_MESSAGE);
        expect(dueInput().getAttribute('aria-describedby')).toBe('riskDueDateError');
        expect(dueInput().getAttribute('aria-invalid')).toBe('true');
        expect(submitBtn().disabled).withContext(due).toBeTrue();
        fixture.componentInstance.submit();
      }
      expect(svc.createRisk).not.toHaveBeenCalled();
    });

    it('accepts the first accepted date and no date at all', async () => {
      await render(null);
      fillNew(firstAcceptedNewRiskDueDate());
      expect(host.querySelector('#riskDueDateError')).toBeNull();
      fixture.componentInstance.submit();
      expect(sentCreate().dueDate).toBe(firstAcceptedNewRiskDueDate());
      fillNew('');
      fixture.componentInstance.submit();
      expect(sentCreate().dueDate).toBeUndefined();
      expect(svc.createRisk).toHaveBeenCalledTimes(2);
    });

    it('keeps any due date on an edit, as the server does', async () => {
      await render(risk({ dueDate: '2020-05-01T00:00:00.000Z' }));
      expect(dueInput().getAttribute('min')).toBeNull();
      form().controls.dueDate.markAsTouched();
      fixture.detectChanges();
      expect(host.querySelector('#riskDueDateError')).toBeNull();
      fixture.componentInstance.submit();
      expect(sentUpdate().dueDate).toBe('2020-05-01');
    });
  });

  it('shows a refused save in the form with the server\'s reason, without a toast', async () => {
    await render(null);
    const err = new HttpErrorResponse({
      status: 400,
      error: { title: 'One or more validation errors occurred.', errors: { DueDate: ['DueDate must be in the future.'] } },
    });
    svc.createRisk.and.returnValue(throwError(() => err));
    fillNew(firstAcceptedNewRiskDueDate());
    fixture.componentInstance.submit();
    fixture.detectChanges();
    const alert = host.querySelector('.risk-save-error[role="alert"]') as HTMLElement;
    expect(alert?.textContent).toContain('DueDate must be in the future.');
    expect(isShownHere(err)).toBeTrue();
    expect(toast.error).not.toHaveBeenCalled();
    expect(fixture.componentInstance.saving()).toBeFalse();
  });

  it('falls back to its own text when the server gives no reason', async () => {
    await render(risk());
    const err = new HttpErrorResponse({ status: 500, error: null });
    svc.updateRisk.and.returnValue(throwError(() => err));
    fixture.componentInstance.submit();
    fixture.detectChanges();
    expect((host.querySelector('.risk-save-error') as HTMLElement)?.textContent).toContain('Failed to update risk.');
    expect(toast.error).not.toHaveBeenCalled();
  });

  // ── WO-2026-12 F-1: risk kind ───────────────────────────────────────────────

  it('F-1: a new row is a Risk unless Issue is chosen, and the kind is sent', async () => {
    await render(null);
    const c = fixture.componentInstance;
    expect((host.querySelector('#risk-form-kind') as HTMLSelectElement).value).toBe('Risk');
    c.form.patchValue({ kind: 'Issue', title: 'Server room flooded', description: 'It happened.', category: 'External' });
    c.submit();
    expect(svc.createRisk.calls.mostRecent().args[1]).toEqual(jasmine.objectContaining({ kind: 'Issue' }));
  });

  it('F-1: an edit loads the kind and sends it back; a row without one is a Risk', async () => {
    await render(risk({ kind: 'Issue' }));
    expect((host.querySelector('#risk-form-kind') as HTMLSelectElement).value).toBe('Issue');
    fixture.componentInstance.submit();
    expect(svc.updateRisk.calls.mostRecent().args[2]).toEqual(jasmine.objectContaining({ kind: 'Issue' }));

    TestBed.resetTestingModule();
    await render(risk({ kind: undefined as any }));
    expect(fixture.componentInstance.form.controls.kind.value).toBe('Risk');
  });

});
