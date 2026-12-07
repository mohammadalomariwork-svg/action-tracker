import { Component, input, output } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { BehaviorSubject, of, throwError } from 'rxjs';

import { RiskRegisterSectionComponent, riskExportRows } from './risk-register-section.component';
import { ProjectRiskService } from '../../../services/project-risk.service';
import { ToastService } from '../../../core/services/toast.service';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { RiskFormComponent } from '../risk-form/risk-form.component';
import { ProjectRiskStats, ProjectRiskSummary } from '../../../models/project-risk.model';
import { isShownHere } from '../../../core/http/server-reason';

/** Stand-in for the Bootstrap modal (the real one needs Bootstrap's global JS). */
@Component({ selector: 'app-confirm-dialog', standalone: true, template: '' })
class StubConfirmDialogComponent {
  readonly title = input('');
  readonly message = input('');
  readonly confirmLabel = input('');
  readonly danger = input(false);
  readonly confirmed = output<boolean>();
  open(): void { /* the spec confirms through the component */ }
}

@Component({ selector: 'app-risk-form', standalone: true, template: '' })
class StubRiskFormComponent {
  readonly projectId = input('');
  readonly workspaceId = input('');
  readonly viaProjectRole = input(false);
  readonly risk = input<unknown>(null);
  readonly saved = output<unknown>();
  readonly cancelled = output<void>();
}

const stats = (over: Partial<ProjectRiskStats> = {}): ProjectRiskStats => ({
  totalRisks: 5, openRisks: 3, criticalCount: 1, highCount: 2, mediumCount: 1, lowCount: 1,
  closedCount: 1, overdueCount: 0, riskCount: 3, issueCount: 2, ...over,
});

const summary = (id: string, status = 'Open'): ProjectRiskSummary => ({
  id, riskCode: `RISK-${id}`, title: `Risk ${id}`, category: 'Schedule', riskScore: 12,
  riskRating: 'High', status, kind: 'Risk', identifiedDate: '2026-11-01T08:00:00.000Z',
});

// WO-2026-11 P-5: the register as the project page's Risks view.
describe('RiskRegisterSectionComponent (WO-2026-11 P-5)', () => {
  let fixture: ComponentFixture<RiskRegisterSectionComponent>;
  let svc: jasmine.SpyObj<ProjectRiskService>;
  let toast: jasmine.SpyObj<ToastService>;
  let granted: Set<string>;
  let host: HTMLElement;

  async function render(opts: { canManage?: boolean; perms?: string[]; stats?: ProjectRiskStats | null } = {}): Promise<void> {
    granted = new Set(opts.perms ?? ['Projects.View', 'Projects.Edit', 'Projects.Delete']);
    await TestBed.configureTestingModule({
      imports: [RiskRegisterSectionComponent],
      providers: [
        provideRouter([]),
        { provide: ProjectRiskService, useValue: svc },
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
      .overrideComponent(RiskRegisterSectionComponent, {
        remove: { imports: [ConfirmDialogComponent, RiskFormComponent] },
        add: { imports: [StubConfirmDialogComponent, StubRiskFormComponent] },
      })
      .compileComponents();
    fixture = TestBed.createComponent(RiskRegisterSectionComponent);
    fixture.componentRef.setInput('projectId', 'P1');
    fixture.componentRef.setInput('workspaceId', 'W1');
    fixture.componentRef.setInput('canManage', opts.canManage ?? true);
    fixture.componentRef.setInput('stats', opts.stats === undefined ? stats() : opts.stats);
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  beforeEach(() => {
    svc = jasmine.createSpyObj<ProjectRiskService>('ProjectRiskService',
      ['getRisksByProject', 'getRiskById', 'getRiskStats', 'deleteRisk']);
    svc.getRisksByProject.and.returnValue(of({
      success: true, data: { items: [summary('1'), summary('2', 'Closed')], totalCount: 2, totalPages: 1, page: 1, pageSize: 10 },
    } as any));
    svc.deleteRisk.and.returnValue(of({ success: true } as any));
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error', 'warning', 'info']);
  });

  const text = (sel: string) => (host.querySelector(sel) as HTMLElement | null)?.textContent?.replace(/\s+/g, ' ').trim() ?? null;
  const buttons = (title: string) => host.querySelectorAll(`button[title="${title}"]`).length;
  const addButton = () => [...host.querySelectorAll('button')].find(b => b.textContent?.includes('Add Risk')) ?? null;

  it('shows the stats it is given and never asks for them itself', async () => {
    await render({ stats: stats({ openRisks: 4, criticalCount: 2 }) });
    const cards = [...host.querySelectorAll('.stat-card')].map(c =>
      `${c.querySelector('.stat-value')?.textContent?.trim()} ${c.querySelector('.stat-label')?.textContent?.trim()}`);
    expect(cards).toContain('2 Critical');
    expect(cards).toContain('4 Open');
    expect(svc.getRiskStats).not.toHaveBeenCalled();
    expect(svc.getRisksByProject).toHaveBeenCalledTimes(1);
  });

  it('shows no stat cards while the page has no stats', async () => {
    await render({ stats: null });
    expect(host.querySelectorAll('.stat-card').length).toBe(0);
    expect(host.querySelectorAll('tbody tr').length).toBe(2);
  });

  it('tells the page after a delete (the page reloads the stats) and reloads its list', async () => {
    await render();
    const changed = jasmine.createSpy('changed');
    fixture.componentInstance.changed.subscribe(changed);
    fixture.componentInstance.confirmDelete('1');
    fixture.componentInstance.onDeleteConfirmed(true);
    expect(svc.deleteRisk).toHaveBeenCalledOnceWith('P1', '1');
    expect(changed).toHaveBeenCalledTimes(1);
    expect(svc.getRisksByProject).toHaveBeenCalledTimes(2);
    expect(svc.getRiskStats).not.toHaveBeenCalled();
  });

  it('tells the page after a save in the form', async () => {
    await render();
    const changed = jasmine.createSpy('changed');
    fixture.componentInstance.changed.subscribe(changed);
    fixture.componentInstance.onFormSaved({} as any);
    expect(changed).toHaveBeenCalledTimes(1);
  });

  it('shows one toast with the server\'s reason for a refused delete', async () => {
    await render();
    const err = new HttpErrorResponse({ status: 403, error: { success: false, message: 'Only the project\'s managers can change it.' } });
    svc.deleteRisk.and.returnValue(throwError(() => err));
    fixture.componentInstance.confirmDelete('1');
    fixture.componentInstance.onDeleteConfirmed(true);
    expect(toast.error).toHaveBeenCalledOnceWith('Only the project\'s managers can change it.');
    expect(isShownHere(err)).toBeTrue();
  });

  it('says a failed load (with the reason) instead of "No risks", and loads again on Try again', async () => {
    const err = new HttpErrorResponse({ status: 503, error: { success: false, message: 'The database is busy.' } });
    svc.getRisksByProject.and.returnValue(throwError(() => err));
    await render();
    expect(text('.risk-load-error[role="alert"]')).toContain('The database is busy.');
    expect(host.textContent).not.toContain('No risks registered yet.');
    expect(isShownHere(err)).toBeTrue();
    expect(toast.error).not.toHaveBeenCalled();

    svc.getRisksByProject.and.returnValue(of({
      success: true, data: { items: [], totalCount: 0, totalPages: 0, page: 1, pageSize: 10 },
    } as any));
    (host.querySelector('.risk-load-error button') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(host.querySelector('.risk-load-error')).toBeNull();
    expect(host.textContent).toContain('No risks registered yet.');
  });

  // Unchanged by P-5, pinned here: the same checks as the endpoints (Projects.Edit / Projects.Delete
  // + the manage right) — the Risks.* permissions are used by neither side.
  it('offers Add / Edit with canManage + Projects.Edit and Delete with canManage + Projects.Delete', async () => {
    await render();
    expect(addButton()).not.toBeNull();
    expect(buttons('Edit')).toBe(2);
    expect(buttons('Delete')).toBe(2);
  });

  it('offers nothing to change without the manage right', async () => {
    await render({ canManage: false });
    expect(addButton()).toBeNull();
    expect(buttons('Edit')).toBe(0);
    expect(buttons('Delete')).toBe(0);
    expect(buttons('View')).toBe(2);
  });

  it('follows the Projects policies, not the Risks ones', async () => {
    await render({ perms: ['Projects.View', 'Projects.Edit', 'Risks.Delete'] });
    expect(addButton()).not.toBeNull();
    expect(buttons('Delete')).toBe(0);
    TestBed.resetTestingModule();
    await render({ perms: ['Projects.View', 'Risks.Create', 'Risks.Edit', 'Projects.Delete'] });
    expect(addButton()).toBeNull();
    expect(buttons('Edit')).toBe(0);
    expect(buttons('Delete')).toBe(2);
  });

  // ── WO-2026-12 F-1: risk kind ───────────────────────────────────────────────

  it('F-1: shows each row\'s kind, counts by kind and filters by it on the server', async () => {
    svc.getRisksByProject.and.returnValue(of({
      success: true, data: { items: [summary('1'), { ...summary('2'), kind: 'Issue' }], totalCount: 2, totalPages: 1, page: 1, pageSize: 10 },
    } as any));
    await render({ stats: stats({ riskCount: 4, issueCount: 1 }) });
    expect([...host.querySelectorAll('tbody app-risk-kind-badge')].map(b => b.textContent?.trim())).toEqual(['Risk', 'Issue']);
    expect(text('#risk-stat-risks .stat-value')).toBe('4');
    expect(text('#risk-stat-risks .stat-label')).toBe('Risks');
    expect(text('#risk-stat-issues .stat-value')).toBe('1');
    expect(text('#risk-stat-issues .stat-label')).toBe('Issues');
    expect(svc.getRisksByProject.calls.mostRecent().args[6]).toBeUndefined();

    const select = host.querySelector('#risk-filter-kind') as HTMLSelectElement;
    select.value = 'Issue';
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(svc.getRisksByProject.calls.mostRecent().args[6]).toBe('Issue');
    expect(svc.getRisksByProject.calls.mostRecent().args[1]).toBe(1, 'back to page 1');
  });

  it('F-1: the Excel export carries the kind, a row from before F-1 as Risk', () => {
    const rows = riskExportRows([{ ...summary('1'), kind: 'Issue' }, { ...summary('2'), kind: undefined as any }]);
    expect(rows.map(r => r['Kind'])).toEqual(['Issue', 'Risk']);
    expect(Object.keys(rows[0])).toEqual(['Risk Code', 'Kind', 'Title', 'Category', 'Score', 'Rating', 'Status', 'Owner', 'Identified', 'Due Date']);
  });

});
