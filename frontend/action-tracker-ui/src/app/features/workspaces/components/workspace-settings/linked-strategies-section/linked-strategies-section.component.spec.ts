import { Component, input, output } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { BehaviorSubject, of, throwError } from 'rxjs';

import {
  LinkedStrategiesSectionComponent, linkDetail, planPeriod, projectsUsingText,
} from './linked-strategies-section.component';
import { WorkspaceService } from '../../../services/workspace.service';
import { PermissionStateService } from '../../../../permissions/services/permission-state.service';
import { ConfirmDialogComponent } from '../../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { isShownHere } from '../../../../../core/http/server-reason';
import { texts } from '../../../../../shared/testing/api-responder';
import { St2Refusal, st2 } from '../../../../../shared/testing/st2-fixtures';
import { WorkspaceStrategicPlan } from '../../../models/workspace.model';

/** Stand-in for the Bootstrap modal (the real one needs Bootstrap's global JS). */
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

const ok = <T>(data: T) => of({ success: true, data } as any);
const refused = (status: number, body: St2Refusal) =>
  new HttpErrorResponse({ status, statusText: 'Refused', error: body, url: '/api/workspaces/x/strategies' });

// WO-2026-15 ST-2: Workspace Settings → "Linked strategies" — the rows (name, org unit, period, Active / Archived,
// projects using each), a picker without archived and linked plans, add and remove through one PUT of the list read
// just before, the server's refusals in place, and nothing to change without canManageSettings + Workspaces.Edit.
describe('LinkedStrategiesSectionComponent (WO-2026-15 ST-2)', () => {
  let fixture: ComponentFixture<LinkedStrategiesSectionComponent>;
  let svc: jasmine.SpyObj<WorkspaceService>;
  let granted: Set<string>;
  const f = st2();
  const ID = (suffix: string) => `5a200000-0000-4000-8000-0000000000${suffix}`;

  beforeEach(() => {
    svc = jasmine.createSpyObj<WorkspaceService>('WorkspaceService',
      ['getStrategicPlansForDropdown', 'getStrategies', 'setStrategies']);
    svc.getStrategicPlansForDropdown.and.returnValue(ok(st2().planOptions));
    svc.getStrategies.and.returnValue(ok(st2().strategies));
  });

  async function render(opts: {
    initial?: WorkspaceStrategicPlan[] | null;
    canManage?: boolean;
    perms?: string[];
  } = {}): Promise<HTMLElement> {
    granted = new Set(opts.perms ?? ['Workspaces.View', 'Workspaces.Edit']);
    await TestBed.configureTestingModule({
      imports: [LinkedStrategiesSectionComponent],
      providers: [
        { provide: WorkspaceService, useValue: svc },
        {
          provide: PermissionStateService,
          useValue: {
            permissions$: new BehaviorSubject<unknown[]>([]),
            hasPermission: (area: string, action: string) => granted.has(`${area}.${action}`),
          },
        },
      ],
    })
      .overrideComponent(LinkedStrategiesSectionComponent, {
        remove: { imports: [ConfirmDialogComponent] },
        add: { imports: [StubConfirmDialogComponent] },
      })
      .compileComponents();

    fixture = TestBed.createComponent(LinkedStrategiesSectionComponent);
    fixture.componentRef.setInput('workspaceId', f.workspaceId);
    fixture.componentRef.setInput('canManage', opts.canManage ?? true);
    fixture.componentRef.setInput('initial', opts.initial === undefined ? st2().strategies : opts.initial);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  const el = () => fixture.nativeElement as HTMLElement;
  const names = () => texts(el(), '.ls__name');
  const offered = () => [...el().querySelectorAll<HTMLOptionElement>('#lsPlan option')].filter(o => o.value).map(o => o.value);
  const dialog = () => fixture.debugElement.query(d => d.componentInstance instanceof StubConfirmDialogComponent)
    .componentInstance as StubConfirmDialogComponent;

  function choose(planId: string): void {
    const select = el().querySelector<HTMLSelectElement>('#lsPlan')!;
    select.value = planId;
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
  }

  async function settle(): Promise<void> {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  it("lists the links of the workspace's response — name, org unit, period, Active / Archived and the projects using each — without a request of its own", async () => {
    await render({ canManage: false });
    expect(names()).toEqual(['Digital Strategy 2026–2028', 'Research Plan 2023–2025', 'Student Experience 2027–2029']);
    const rows = [...el().querySelectorAll('.ls__item')];
    expect(rows.map(r => r.querySelector('.badge')!.textContent!.trim())).toEqual(['Active', 'Archived', 'Active']);
    expect(rows[1].classList).toContain('ls__item--archived');
    expect(texts(el(), '.ls__detail')).toEqual([
      'Digital Services · 2026–2028 · Plan approved', '2 projects use its objectives',
      'Research Office · 2023–2025', '1 project uses its objectives',
      'Student Affairs · 2027–2029 · Plan draft', 'No project uses its objectives',
    ]);
    expect(el().querySelector('#lsHeading .badge')!.textContent!.trim()).toBe('3');
    expect(svc.getStrategies).not.toHaveBeenCalled();
  });

  it('offers only plans that are not archived and not linked yet, in the order the server sent them', async () => {
    await render();
    expect(svc.getStrategicPlansForDropdown).toHaveBeenCalledTimes(1);
    // planOptions: b3 (linked), b4 Campus (Approved), b1 (linked), b6 Health (Pending approval), b2 / b5 archived.
    expect(offered()).toEqual([ID('b4'), ID('b6')]);
    expect(texts(el(), '#lsPlan option')[2]).toBe('Health Sciences 2026–2030 — Research Office, 2026–2030 (Pending approval)');
  });

  it('links a plan: reads the current links, then sends them with the new one in one PUT, and shows the answer', async () => {
    await render();
    svc.setStrategies.and.returnValue(ok(st2().strategiesAfterAdd));
    choose(ID('b4'));
    el().querySelector<HTMLButtonElement>('#lsAdd')!.click();
    await settle();

    expect(svc.getStrategies).toHaveBeenCalledOnceWith(f.workspaceId);
    expect(svc.setStrategies).toHaveBeenCalledOnceWith(f.workspaceId,
      { strategicPlanIds: [ID('b1'), ID('b2'), ID('b3'), ID('b4')] });
    expect(names()).toEqual(st2().strategiesAfterAdd.map(s => s.name));
    expect(offered()).withContext('Campus Operations is linked now').toEqual([ID('b6')]);
    expect(fixture.componentInstance.selected()).toBe('');
    expect(el().querySelector('#lsError')).toBeNull();
  });

  it('builds the PUT from the links read just before, not from the rows on the screen', async () => {
    await render();
    // Someone removed Student Experience in the meantime: it must not come back with this save.
    svc.getStrategies.and.returnValue(ok(st2().strategiesAfterRemove));
    svc.setStrategies.and.returnValue(ok(st2().strategiesAfterRemove));
    choose(ID('b6'));
    el().querySelector<HTMLButtonElement>('#lsAdd')!.click();
    await settle();
    expect(svc.setStrategies).toHaveBeenCalledOnceWith(f.workspaceId,
      { strategicPlanIds: [ID('b1'), ID('b2'), ID('b6')] });
  });

  it('asks for a strategy instead of sending anything when none is chosen', async () => {
    await render();
    expect(el().querySelector<HTMLButtonElement>('#lsAdd')!.disabled).toBeTrue();
    fixture.componentInstance.add();
    await settle();
    expect(el().querySelector('#lsError')!.textContent).toContain('Choose a strategy.');
    expect(svc.getStrategies).not.toHaveBeenCalled();
    expect(svc.setStrategies).not.toHaveBeenCalled();
  });

  it('removes a strategy only after the confirmation, through one PUT of the links read just before without it', async () => {
    await render();
    svc.setStrategies.and.returnValue(ok(st2().strategiesAfterRemove));
    el().querySelector<HTMLButtonElement>(`#lsRemove-${ID('b3')}`)!.click();
    fixture.detectChanges();
    expect(dialog().opened).toBe(1);
    expect(dialog().message()).toContain('"Student Experience 2027–2029"');
    expect(svc.getStrategies).not.toHaveBeenCalled();

    dialog().confirmed.emit(true);
    await settle();
    expect(svc.setStrategies).toHaveBeenCalledOnceWith(f.workspaceId, { strategicPlanIds: [ID('b1'), ID('b2')] });
    expect(names()).toEqual(st2().strategiesAfterRemove.map(s => s.name));
  });

  it('sends nothing when the removal is cancelled', async () => {
    await render();
    el().querySelector<HTMLButtonElement>(`#lsRemove-${ID('b1')}`)!.click();
    dialog().confirmed.emit(false);
    await settle();
    expect(svc.getStrategies).not.toHaveBeenCalled();
    expect(svc.setStrategies).not.toHaveBeenCalled();
    expect(names().length).toBe(3);
  });

  it("shows the server's refusal of a removal in place (no toast), and reads the links again", async () => {
    await render();
    const refusal = refused(409, st2().refusals.removeInUse);
    svc.setStrategies.and.returnValue(throwError(() => refusal));
    el().querySelector<HTMLButtonElement>(`#lsRemove-${ID('b1')}`)!.click();
    dialog().confirmed.emit(true);
    await settle();

    expect(el().querySelector('#lsError')!.textContent).toContain(st2().refusals.removeInUse.message);
    expect(isShownHere(refusal)).withContext('the error interceptor stays silent').toBeTrue();
    expect(svc.getStrategies).toHaveBeenCalledTimes(2);   // before the PUT, and after the refusal
    expect(names()).toEqual(st2().strategies.map(s => s.name));
  });

  it("shows the server's refusal of a new link in place", async () => {
    await render();
    const refusal = refused(409, st2().refusals.addArchived);
    svc.setStrategies.and.returnValue(throwError(() => refusal));
    choose(ID('b4'));
    el().querySelector<HTMLButtonElement>('#lsAdd')!.click();
    await settle();
    expect(el().querySelector('#lsError')!.textContent).toContain(st2().refusals.addArchived.message);
    expect(isShownHere(refusal)).toBeTrue();
  });

  it('shows a refused plan list in place and offers nothing', async () => {
    const refusal = refused(403, { message: 'You may not list strategic plans.' });
    svc.getStrategicPlansForDropdown.and.returnValue(throwError(() => refusal));
    await render();
    expect(el().querySelector('#lsOptionsError')!.textContent).toContain('You may not list strategic plans.');
    expect(isShownHere(refusal)).toBeTrue();
    expect(offered()).toEqual([]);
    expect(el().querySelector<HTMLSelectElement>('#lsPlan')!.disabled).toBeTrue();
  });

  it("has no add form and no Remove buttons, and loads no plan list, when the server's canManageSettings is false", async () => {
    await render({ canManage: false });
    expect(el().querySelector('#lsPlan')).toBeNull();
    expect(el().querySelector('[id^="lsRemove-"]')).toBeNull();
    expect(svc.getStrategicPlansForDropdown).not.toHaveBeenCalled();
    expect(names().length).toBe(3);
  });

  it('has no add form and no Remove buttons without Workspaces.Edit, even for a manager', async () => {
    await render({ canManage: true, perms: ['Workspaces.View'] });
    expect(el().querySelector('#lsPlan')).toBeNull();
    expect(el().querySelector('[id^="lsRemove-"]')).toBeNull();
    expect(names().length).toBe(3);
  });

  it('says so when no strategy is linked, and when every linked one is archived', async () => {
    await render({ initial: st2().workspaceNoStrategies.strategicPlans });
    expect(el().querySelector('#lsEmpty')).not.toBeNull();
    expect(el().querySelector('#lsAllArchived')).toBeNull();

    fixture.componentRef.setInput('initial', st2().workspaceArchivedOnly.strategicPlans);
    fixture.detectChanges();
    expect(el().querySelector('#lsEmpty')).toBeNull();
    expect(el().querySelector('#lsAllArchived')).not.toBeNull();
    expect(names()).toEqual(['Research Plan 2023–2025']);
  });

  it('words a period, the projects using a strategy and the detail line', () => {
    expect(planPeriod({ startYear: 2026, endYear: 2028 })).toBe('2026–2028');
    expect(planPeriod({ startYear: 2026, endYear: 2026 })).toBe('2026');
    expect(projectsUsingText(0)).toBe('No project uses its objectives');
    expect(projectsUsingText(1)).toBe('1 project uses its objectives');
    expect(projectsUsingText(4)).toBe('4 projects use its objectives');
    const [digital, research] = st2().strategies;
    expect(linkDetail(digital)).toBe('Digital Services · 2026–2028 · Plan approved');
    expect(linkDetail(research)).toBe('Research Office · 2023–2025');
    expect(linkDetail({ ...digital, orgUnitName: '' })).toBe('No org unit · 2026–2028 · Plan approved');
  });
});
