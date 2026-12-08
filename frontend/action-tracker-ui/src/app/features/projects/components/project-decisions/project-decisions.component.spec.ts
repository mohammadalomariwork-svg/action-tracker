import { Component, input, output } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { HttpErrorResponse } from '@angular/common/http';
import { BehaviorSubject, of, throwError } from 'rxjs';

import { ProjectDecisionsComponent } from './project-decisions.component';
import { ProjectDecisionService } from '../../../../services/project-decision.service';
import { MilestoneService } from '../../services/milestone.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { ToastService } from '../../../../core/services/toast.service';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { DecideDialogComponent } from '../../../../shared/components/decide-dialog/decide-dialog.component';
import { DocumentsSectionComponent } from '../../../../shared/components/documents-section/documents-section.component';
import { StagedFilesComponent } from '../../../../shared/components/staged-files/staged-files.component';
import { DocumentService } from '../../../../core/services/document.service';
import { isShownHere } from '../../../../core/http/server-reason';
import { toWorkspaceCalendarRules } from '../../../../services/workspace-calendar.service';
import {
  DecisionOwnerOption, ProjectDecision, ProjectDecisionList, ProjectDecisionStats,
} from '../../../../models/project-decision.model';
import { DECISION_OWNER_REQUIRED, DECISION_TITLE_REQUIRED } from '../../../../shared/utils/project-decision-rules.util';
// Generated from the DTOs with the API's JSON options (apishape F3Fixtures) — not written by hand.
import F3 from './testing/api-fixtures-f3.json';

/** Stand-in for the Bootstrap modal. */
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

/** Stand-in for the shared Decide dialog (its own spec covers it). */
@Component({ selector: 'app-decide-dialog', standalone: true, template: '' })
class StubDecideDialogComponent {
  readonly decided = output<ProjectDecision>();
  readonly refused = output<number>();
  opened: ProjectDecision[] = [];
  open(d: ProjectDecision): void { this.opened.push(d); }
}

/** Stand-in for the files panel (the real one loads through `DocumentService`). */
@Component({ selector: 'app-documents-section', standalone: true, template: '' })
class StubDocumentsSectionComponent {
  readonly entityType = input('');
  readonly entityId = input('');
  readonly canUpload = input(true);
  readonly canDelete = input(true);
  readonly lockedNote = input<string | null>(null);
  readonly maxFiles = input<number | null>(null);
  readonly compact = input(false);
  readonly countChange = output<number>();
}

const day = (dow: string, working: boolean) => ({ dayOfWeek: dow, isWorkingDay: working, startTime: working ? '08:00:00' : null, endTime: working ? '17:00:00' : null });
const calendar = toWorkspaceCalendarRules({
  workspaceId: 'W1', workCalendarId: null, calendarId: 'K1', calendarName: 'KU Standard', timeZoneId: 'Asia/Dubai', isDefault: true,
  isInherited: true, from: '2026-01-01', to: '2031-12-31', exceptions: [],
  days: [day('sunday', false), day('monday', true), day('tuesday', true), day('wednesday', true), day('thursday', true), day('friday', true), day('saturday', false)],
} as any);

const PROJECT = F3.managerList.projectId;
const clone = <T>(v: unknown): T => JSON.parse(JSON.stringify(v)) as T;
const managerList = () => clone<ProjectDecisionList>(F3.managerList);
const sponsorList = () => clone<ProjectDecisionList>(F3.sponsorList);
const closedList = () => clone<ProjectDecisionList>(F3.closedList);
const stats = () => clone<ProjectDecisionStats>(F3.stats);
const owners = () => clone<DecisionOwnerOption[]>(F3.owners);

// WO-2026-12 F-3: the project page's Decisions view — counts, filter, cards in the server's
// order, the form drawer (raise / edit), Decide, Withdraw, Delete, deleted + Restore; every
// control follows a server flag + the route's permission.
describe('ProjectDecisionsComponent (WO-2026-12 F-3)', () => {
  let fixture: ComponentFixture<ProjectDecisionsComponent>;
  let svc: jasmine.SpyObj<ProjectDecisionService>;
  let milestones: jasmine.SpyObj<MilestoneService>;
  let toast: jasmine.SpyObj<ToastService>;
  let docSvc: jasmine.SpyObj<DocumentService>;
  let granted: Set<string>;
  let changed: number;
  let el: HTMLElement;

  async function render(list: ProjectDecisionList,
                        perms = ['Projects.View', 'Projects.Edit', 'Milestones.View'],
                        withStats: ProjectDecisionStats | null = stats()): Promise<void> {
    granted = new Set(perms);
    svc.list.and.returnValue(of({ success: true, data: list } as any));
    await TestBed.configureTestingModule({
      imports: [ProjectDecisionsComponent],
      providers: [
        { provide: ProjectDecisionService, useValue: svc },
        { provide: MilestoneService, useValue: milestones },
        { provide: DocumentService, useValue: docSvc },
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
      .overrideComponent(ProjectDecisionsComponent, {
        remove: { imports: [ConfirmDialogComponent, DecideDialogComponent, DocumentsSectionComponent] },
        add: { imports: [StubConfirmDialogComponent, StubDecideDialogComponent, StubDocumentsSectionComponent] },
      })
      .compileComponents();
    fixture = TestBed.createComponent(ProjectDecisionsComponent);
    changed = 0;
    fixture.componentInstance.changed.subscribe(() => changed++);
    fixture.componentRef.setInput('projectId', PROJECT);
    fixture.componentRef.setInput('calendar', calendar);
    fixture.componentRef.setInput('stats', withStats);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    el = fixture.nativeElement as HTMLElement;
  }

  const text = (node: Element | null | undefined) => (node?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const cards = () => Array.from(el.querySelectorAll<HTMLElement>('.dec-list[aria-label="Decisions"] > .dec-card'));
  const codes = () => cards().map(c => text(c.querySelector('.dec-code')));
  const buttonsOf = (card: Element) => Array.from(card.querySelectorAll('.dec-card__actions button'))
    .map(b => text(b).replace(/ DEC-\d+$/, ''));
  const confirmDialog = (title: string) => fixture.debugElement
    .queryAll(d => d.componentInstance instanceof StubConfirmDialogComponent)
    .map(d => d.componentInstance as StubConfirmDialogComponent).find(d => d.title() === title)!;
  const decideDialog = () => fixture.debugElement
    .query(d => d.componentInstance instanceof StubDecideDialogComponent).componentInstance as StubDecideDialogComponent;
  const byId = <T extends HTMLElement>(id: string) => el.querySelector<T>(`#${id}`)!;
  /** The card's facts, one "term: value" per row (dt / dd are spaced by CSS). */
  const meta = (card: Element) => Array.from(card.querySelectorAll('.dec-meta > div'))
    .map(row => `${text(row.querySelector('dt'))}: ${text(row.querySelector('dd'))}`);

  function type(id: string, value: string, event = 'input'): void {
    const field = byId<HTMLInputElement>(id);
    field.value = value;
    field.dispatchEvent(new Event(event));
    fixture.detectChanges();
  }

  function choose(id: string, value: string): void {
    const field = byId<HTMLSelectElement>(id);
    field.value = value;
    field.dispatchEvent(new Event('change'));
    fixture.detectChanges();
  }

  async function settle(): Promise<void> {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  function httpError(status: number, message: string): HttpErrorResponse {
    return new HttpErrorResponse({ status, error: { success: false, message } });
  }

  beforeEach(() => {
    svc = jasmine.createSpyObj<ProjectDecisionService>('ProjectDecisionService',
      ['list', 'stats', 'ownerCandidates', 'create', 'update', 'withdraw', 'decide', 'delete', 'restore', 'mine']);
    svc.ownerCandidates.and.returnValue(of({ success: true, data: owners() } as any));
    milestones = jasmine.createSpyObj<MilestoneService>('MilestoneService', ['getByProject']);
    milestones.getByProject.and.returnValue(of({
      success: true,
      data: [{ id: F3.managerList.items[0].milestoneId, milestoneCode: 'MS-002', name: 'Design sign-off', sequenceOrder: 2 },
             { id: 'ms-1', milestoneCode: 'MS-001', name: 'Kick-off', sequenceOrder: 1 }],
    } as any));
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error', 'info', 'warning']);
    docSvc = jasmine.createSpyObj<DocumentService>('DocumentService', ['getByEntity', 'upload', 'download', 'delete']);
  });

  afterEach(() => {
    // The drawer listens on the document; nothing stays open between specs.
    fixture?.destroy();
  });

  it('shows the counts, the filter and the cards in the server order, texts as text', async () => {
    await render(managerList());

    expect(svc.list).toHaveBeenCalledOnceWith(PROJECT);
    expect(svc.stats).not.toHaveBeenCalled(); // the page makes the one stats call
    expect(text(el.querySelector('.dec-summary')))
      .toBe('2 pending · 1 overdue · 1 waiting more than 10 days · 1 decided · 1 withdrawn');
    expect(Array.from(el.querySelectorAll('.dec-filter__btn')).map(text))
      .toEqual(['All 4', 'Pending 2', 'Decided 1', 'Withdrawn 1']);
    expect(codes()).toEqual(['DEC-001', 'DEC-002', 'DEC-003', 'DEC-004']);

    const [overdue, fresh, decided, withdrawn] = cards();
    expect(Array.from(overdue.querySelectorAll('.dec-badge')).map(text)).toEqual(['Pending', 'Overdue', 'Waiting 12 days']);
    expect(meta(overdue)).toEqual([
      'Owner: Sara Sponsor', 'Needed by: 3 Dec 2026', 'Milestone: MS-002 · Design sign-off', 'Raised: Layla Lead, 25 Nov 2026',
    ]);
    expect(overdue.querySelectorAll('.dec-text')[0].textContent).toBe('DescriptionCloud or on-premises.\nBoth were costed in the options paper.');
    expect(overdue.classList).toContain('dec-card--overdue');

    // A title that looks like markup stays text.
    expect(text(fresh.querySelector('.dec-title'))).toBe('Keep the <b>legacy</b> login page?');
    expect(fresh.querySelector('.dec-title b')).toBeNull();
    expect(meta(fresh)).toEqual(['Owner: Omar Deputy', 'Needed by: Not set', 'Raised: Layla Lead, 7 Dec 2026 (raised today)']);
    expect(Array.from(fresh.querySelectorAll('.dec-badge')).map(text)).toEqual(['Pending']);

    expect(text(decided.querySelector('.dec-outcome__text'))).toBe('Approved. Use the contingency budget.');
    expect(text(decided.querySelector('.dec-outcome__by'))).toContain('Decided by Sara Sponsor');
    expect(text(withdrawn.querySelector('.dec-outcome'))).toContain('Withdrawn by Layla Lead');

    // Buttons follow the flags: decided / withdrawn are read-only.
    expect(buttonsOf(overdue)).toEqual(['Decide', 'Edit', 'Withdraw', 'Delete']);
    expect(buttonsOf(fresh)).toEqual(['Edit', 'Withdraw', 'Delete']);
    expect(buttonsOf(decided)).toEqual([]);
    expect(buttonsOf(withdrawn)).toEqual([]);
    expect(el.querySelector('#dec-raise-btn')).not.toBeNull();
    expect(el.querySelector('#dec-show-deleted')).not.toBeNull();
    expect(el.querySelector('.dec-note')).toBeNull();
  });

  it('counts from the list when the page has no stats', async () => {
    await render(managerList(), undefined, null);
    expect(text(el.querySelector('.dec-summary')))
      .toBe('2 pending · 1 overdue · 1 waiting more than 10 days · 1 decided · 1 withdrawn');
  });

  it('filters by status and says when a filter is empty', async () => {
    const list = managerList();
    list.items = list.items.filter(d => d.status !== 'withdrawn');
    await render(list, undefined, null);

    const decidedBtn = Array.from(el.querySelectorAll<HTMLButtonElement>('.dec-filter__btn')).find(b => text(b).startsWith('Decided'))!;
    decidedBtn.click();
    fixture.detectChanges();
    expect(decidedBtn.getAttribute('aria-pressed')).toBe('true');
    expect(codes()).toEqual(['DEC-003']);

    Array.from(el.querySelectorAll<HTMLButtonElement>('.dec-filter__btn')).find(b => text(b).startsWith('Withdrawn'))!.click();
    fixture.detectChanges();
    expect(codes()).toEqual([]);
    expect(text(el.querySelector('.dec-empty'))).toBe('No withdrawn decisions.');
  });

  it('a sponsor decides, and manages nothing', async () => {
    await render(sponsorList(), ['Projects.View']);
    expect(cards().map(buttonsOf)).toEqual([['Decide'], ['Decide'], [], []]);
    expect(el.querySelector('#dec-raise-btn')).toBeNull();
    expect(el.querySelector('#dec-show-deleted')).toBeNull();
  });

  it('a sponsor who also holds Projects.Edit still manages nothing: the server flags decide, not the permission', async () => {
    await render(sponsorList());
    expect(cards().map(buttonsOf)).toEqual([['Decide'], ['Decide'], [], []]);
    expect(el.querySelector('#dec-raise-btn')).toBeNull();
    expect(el.querySelector('#dec-show-deleted')).toBeNull();
  });

  it('a deleted decision offers Restore only when the server allows it', async () => {
    // A manager of a closed project sees the deleted decisions but may not restore them.
    await render(closedList());
    const deletedList = clone<ProjectDecisionList>(F3.deletedList);
    deletedList.items[0].canRestore = false;
    svc.list.withArgs(PROJECT, true).and.returnValue(of({ success: true, data: deletedList } as any));
    const toggle = byId<HTMLInputElement>('dec-show-deleted');
    toggle.checked = true;
    toggle.dispatchEvent(new Event('change'));
    await settle();
    const deleted = el.querySelector('.dec-list[aria-label="Deleted decisions"] .dec-card')!;
    expect(text(deleted.querySelector('.dec-code'))).toBe('DEC-005');
    expect(deleted.querySelectorAll('button').length).toBe(0);
  });

  it('a manager without Projects.Edit gets no write control; without Projects.View nothing loads', async () => {
    await render(managerList(), ['Projects.View']);
    expect(cards().map(buttonsOf)).toEqual([['Decide'], [], [], []]);
    expect(el.querySelector('#dec-raise-btn')).toBeNull();
    expect(el.querySelector('#dec-show-deleted')).toBeNull();
    fixture.destroy();
    TestBed.resetTestingModule();

    await render(managerList(), []);
    expect(svc.list).toHaveBeenCalledTimes(1); // only the first render's load
    expect(el.querySelector('.dec')).toBeNull();
  });

  it('a closed project: the reason, no raise / edit / delete; decide and withdraw stay', async () => {
    await render(closedList());
    expect(text(el.querySelector('.dec-note'))).toBe(F3.closedList.closedReason);
    expect(el.querySelector('#dec-raise-btn')).toBeNull();
    expect(cards().map(buttonsOf)).toEqual([['Decide', 'Withdraw'], []]);
    // Still a manager: the deleted decisions can be shown.
    expect(el.querySelector('#dec-show-deleted')).not.toBeNull();
  });

  it('raises a decision: owner list from the server, the field rules, then one POST', async () => {
    await render(managerList());
    const raise = byId<HTMLButtonElement>('dec-raise-btn');
    raise.click();
    await settle();

    expect(el.querySelector('[role="dialog"]')?.getAttribute('aria-labelledby')).toBe('dec-drawer-title');
    expect(text(byId('dec-drawer-title'))).toBe('Raise decision');
    expect(document.activeElement).toBe(byId('dec-f-title'));
    expect(svc.ownerCandidates).toHaveBeenCalledOnceWith(PROJECT);
    expect(Array.from(byId<HTMLSelectElement>('dec-f-owner').options).map(o => text(o))).toEqual([
      'Choose the person who decides',
      'Layla Lead (Lead project manager)', 'Omar Deputy (Project manager)',
      'Sara Sponsor (Sponsor, Viewer)', 'Walid Admin (Workspace admin)',
    ]);
    // Milestones in sequence order (Milestones.View held).
    expect(Array.from(byId<HTMLSelectElement>('dec-f-milestone').options).map(o => text(o)))
      .toEqual(['None', 'MS-001 · Kick-off', 'MS-002 · Design sign-off']);

    // Nothing filled in: the server's first two rules, nothing sent.
    (el.querySelector('form.dec-drawer__body button[type="submit"]') as HTMLButtonElement).click();
    await settle();
    expect(svc.create).not.toHaveBeenCalled();
    expect(Array.from(byId('dec-problems').querySelectorAll('li')).map(text)).toEqual([DECISION_TITLE_REQUIRED, DECISION_OWNER_REQUIRED]);

    svc.create.and.returnValue(of({ success: true, data: F3.raised } as any));
    type('dec-f-title', '  Pick the vendor ');
    choose('dec-f-owner', 'u-sponsor');
    type('dec-f-needed', '2026-12-14', 'change');
    type('dec-f-impact', 'Slips the pilot.');
    (el.querySelector('form.dec-drawer__body button[type="submit"]') as HTMLButtonElement).click();
    await settle();

    expect(svc.create).toHaveBeenCalledOnceWith(PROJECT, {
      title: 'Pick the vendor', description: null, impactIfLate: 'Slips the pilot.',
      neededByDate: '2026-12-14', milestoneId: null, decisionOwnerUserId: 'u-sponsor',
    });
    expect(toast.success).toHaveBeenCalledWith('DEC-005 raised. The decision owner has been told.');
    expect(el.querySelector('[role="dialog"]')).toBeNull();
    expect(svc.list).toHaveBeenCalledTimes(2);
    expect(changed).toBe(1);
  });

  it('refuses a needed-by date that is not a working day, in the server wording; an unchanged one passes', async () => {
    await render(managerList());
    byId<HTMLButtonElement>('dec-raise-btn').click();
    await settle();
    type('dec-f-title', 'Pick');
    choose('dec-f-owner', 'u-lead');
    type('dec-f-needed', '2026-12-12', 'change'); // a Saturday
    expect(text(el.querySelector('app-working-day-hint'))).toContain('is not a working day in KU Standard');
    (el.querySelector('form.dec-drawer__body button[type="submit"]') as HTMLButtonElement).click();
    await settle();
    expect(svc.create).not.toHaveBeenCalled();
    expect(text(byId('dec-problems'))).toBe(
      'Needed by 2026-12-12 (Saturday) is not a working day in the workspace calendar "KU Standard". Next working day: 2026-12-14 (Monday).');
    fixture.componentInstance.closeDrawer();
    await settle();

    // Editing a decision whose stored date is now a non-working day: kept as it is.
    const list = managerList();
    list.items[0].neededByDate = '2026-12-12T00:00:00.000Z';
    fixture.componentInstance.list.set(list);
    fixture.detectChanges();
    svc.update.and.returnValue(of({ success: true, data: list.items[0] } as any));
    byId<HTMLButtonElement>(`dec-edit-${list.items[0].id}`).click();
    await settle();
    expect(byId<HTMLInputElement>('dec-f-needed').value).toBe('2026-12-12');
    (el.querySelector('form.dec-drawer__body button[type="submit"]') as HTMLButtonElement).click();
    await settle();
    expect(svc.update).toHaveBeenCalledTimes(1);
  });

  it('edits: prefilled, a stored owner who no longer sees the project is kept, one PUT', async () => {
    const list = managerList();
    const d = list.items[1]; // owner u-addpm
    d.decisionOwnerUserId = 'u-gone';
    d.decisionOwnerName = 'Gone Person';
    await render(list);
    svc.update.and.returnValue(of({ success: true, data: d } as any));

    byId<HTMLButtonElement>(`dec-edit-${d.id}`).click();
    await settle();
    expect(text(byId('dec-drawer-title'))).toBe('Edit DEC-002');
    expect(byId<HTMLInputElement>('dec-f-title').value).toBe(d.title);
    const owner = byId<HTMLSelectElement>('dec-f-owner');
    expect(owner.value).toBe('u-gone');
    expect(text(owner.selectedOptions[0])).toBe('Gone Person — no longer sees the project');

    type('dec-f-title', 'Keep the legacy login page for a term?');
    (el.querySelector('form.dec-drawer__body button[type="submit"]') as HTMLButtonElement).click();
    await settle();
    expect(svc.update).toHaveBeenCalledOnceWith(PROJECT, d.id, jasmine.objectContaining({
      title: 'Keep the legacy login page for a term?', decisionOwnerUserId: 'u-gone',
    }));
    expect(toast.success).toHaveBeenCalledWith('DEC-002 saved.');
    expect(changed).toBe(1);
  });

  it('shows a refused save in the drawer (no toast) and reloads on a 409', async () => {
    await render(managerList());
    byId<HTMLButtonElement>('dec-raise-btn').click();
    await settle();
    type('dec-f-title', 'Pick');
    choose('dec-f-owner', 'u-lead');
    const err = httpError(409, F3.closedList.closedReason);
    svc.create.and.returnValue(throwError(() => err));
    (el.querySelector('form.dec-drawer__body button[type="submit"]') as HTMLButtonElement).click();
    await settle();

    expect(text(byId('dec-form-error'))).toBe(F3.closedList.closedReason);
    expect(isShownHere(err)).toBeTrue();
    expect(el.querySelector('[role="dialog"]')).not.toBeNull();
    expect(svc.list).toHaveBeenCalledTimes(2);
  });

  it('does not load milestones without Milestones.View', async () => {
    await render(managerList(), ['Projects.View', 'Projects.Edit']);
    byId<HTMLButtonElement>('dec-raise-btn').click();
    await settle();
    expect(milestones.getByProject).not.toHaveBeenCalled();
    expect(Array.from(byId<HTMLSelectElement>('dec-f-milestone').options).map(o => text(o))).toEqual(['None']);
  });

  it('Escape closes the drawer and focus goes back to Raise', async () => {
    await render(managerList());
    const raise = byId<HTMLButtonElement>('dec-raise-btn');
    raise.click();
    await settle();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    await settle();
    expect(el.querySelector('[role="dialog"]')).toBeNull();
    expect(document.activeElement).toBe(raise);
  });

  it('withdraws after confirming', async () => {
    const list = managerList();
    await render(list);
    svc.withdraw.and.returnValue(of({ success: true, data: list.items[1] } as any));
    byId<HTMLButtonElement>(`dec-withdraw-${list.items[1].id}`).click();
    fixture.detectChanges();
    const dlg = confirmDialog('Withdraw decision');
    expect(dlg.opened).toBe(1);
    expect(dlg.message()).toContain('Withdraw DEC-002');
    dlg.confirmed.emit(true);
    await settle();
    expect(svc.withdraw).toHaveBeenCalledOnceWith(PROJECT, list.items[1].id);
    expect(toast.success).toHaveBeenCalledWith('DEC-002 withdrawn.');
    expect(changed).toBe(1);
  });

  it('deletes after confirming; the deleted ones can be shown and restored', async () => {
    const list = managerList();
    await render(list);
    svc.delete.and.returnValue(of(undefined as any));
    byId<HTMLButtonElement>(`dec-delete-${list.items[0].id}`).click();
    confirmDialog('Delete decision').confirmed.emit(true);
    await settle();
    expect(svc.delete).toHaveBeenCalledOnceWith(PROJECT, list.items[0].id);
    expect(changed).toBe(1);

    svc.list.withArgs(PROJECT, true).and.returnValue(of({ success: true, data: F3.deletedList } as any));
    const toggle = byId<HTMLInputElement>('dec-show-deleted');
    toggle.checked = true;
    toggle.dispatchEvent(new Event('change'));
    await settle();
    expect(svc.list).toHaveBeenCalledWith(PROJECT, true);
    const deleted = el.querySelector('.dec-list[aria-label="Deleted decisions"] .dec-card')!;
    expect(text(deleted.querySelector('.dec-code'))).toBe('DEC-005');
    expect(Array.from(deleted.querySelectorAll('.dec-badge')).map(text)).toContain('Deleted');

    svc.restore.and.returnValue(of({ success: true, data: F3.deletedList.items[0] } as any));
    (deleted.querySelector('button') as HTMLButtonElement).click();
    await settle();
    expect(svc.restore).toHaveBeenCalledOnceWith(PROJECT, F3.deletedList.items[0].id);
    expect(changed).toBe(2);
  });

  it('opens the Decide dialog; a decision reloads the list and the counts', async () => {
    const list = managerList();
    await render(list);
    byId<HTMLButtonElement>(`dec-decide-${list.items[0].id}`).click();
    const dlg = decideDialog();
    expect(dlg.opened.map(d => d.id)).toEqual([list.items[0].id]);

    dlg.decided.emit(clone<ProjectDecision>(F3.decidedNow));
    await settle();
    expect(svc.list).toHaveBeenCalledTimes(2);
    expect(changed).toBe(1);

    dlg.refused.emit(409);
    await settle();
    expect(svc.list).toHaveBeenCalledTimes(3);
  });
  // ── Files (2026-12-08: they replace the project's own files) ─────────────
  describe('files', () => {
    const [D1, D2, D3, D4] = F3.managerList.items.map(i => i.id);
    const pdf = new File(['%PDF-1.4'], 'minutes.pdf', { type: 'application/pdf' });
    const docx = new File(['x'], 'plan.v2.docx');

    const toggle = (id: string) => el.querySelector<HTMLButtonElement>(`#dec-filesbtn-${id}`);
    const panel = (id: string) => fixture.debugElement.query(By.css(`#dec-files-${id} app-documents-section`))
      ?.componentInstance as StubDocumentsSectionComponent | undefined;
    const staged = () => fixture.debugElement.query(By.directive(StagedFilesComponent))?.componentInstance as StagedFilesComponent | undefined;
    async function settleAll(): Promise<void> {
      for (let i = 0; i < 3; i++) { await settle(); await new Promise(r => setTimeout(r)); }
    }
    async function openRaiseFilled(): Promise<void> {
      byId<HTMLButtonElement>('dec-raise-btn').click();
      await settle();
      type('dec-f-title', 'Pick the vendor');
      choose('dec-f-owner', 'u-sponsor');
    }
    const save = () => (el.querySelector('form.dec-drawer__body button[type="submit"]') as HTMLButtonElement).click();

    it('shows "Files (n)" where a decision has files or a manager may add some; the panel follows canManage', async () => {
      await render(managerList());
      expect(text(toggle(D1))).toBe('Files of DEC-001 (1)');
      expect(text(toggle(D2))).toBe('Files of DEC-002 (0)');
      expect(toggle(D3)).toBeNull();   // decided, no files
      expect(toggle(D4)).toBeNull();   // withdrawn, no files

      toggle(D1)!.click();
      fixture.detectChanges();
      expect(toggle(D1)!.getAttribute('aria-expanded')).toBe('true');
      const p = panel(D1)!;
      expect([p.entityType(), p.entityId(), p.canUpload(), p.canDelete(), p.maxFiles(), p.compact()])
        .toEqual(['ProjectDecision', D1, true, true, 10, true]);
      p.countChange.emit(2);
      fixture.detectChanges();
      expect(text(toggle(D1))).toBe('Files of DEC-001 (2)');
    });

    it('gives readers and holders of no Projects.Edit read-only files, and no toggle where there are none', async () => {
      await render(managerList(), ['Projects.View', 'Milestones.View']);
      expect(toggle(D2)).toBeNull();
      toggle(D1)!.click();
      fixture.detectChanges();
      expect([panel(D1)!.canUpload(), panel(D1)!.canDelete()]).toEqual([false, false]);

      TestBed.resetTestingModule();
      await render(sponsorList());
      toggle(D1)!.click();
      fixture.detectChanges();
      expect([panel(D1)!.canUpload(), panel(D1)!.canDelete()]).toEqual([false, false]);
    });

    it('raises with staged files: one POST, then each file under the new decision', async () => {
      await render(managerList());
      await openRaiseFilled();
      staged()!.files.set([pdf, docx]);
      fixture.detectChanges();
      const order: string[] = [];
      svc.create.and.callFake(() => { order.push('create'); return of({ success: true, data: clone(F3.raised) } as any); });
      docSvc.upload.and.callFake((_t, _i, name) => { order.push('upload ' + name); return of({ success: true, data: {} } as any); });
      save();
      await settleAll();

      expect(order).toEqual(['create', 'upload minutes', 'upload plan.v2']);
      expect(docSvc.upload.calls.allArgs()).toEqual([
        ['ProjectDecision', F3.raised.id, 'minutes', pdf], ['ProjectDecision', F3.raised.id, 'plan.v2', docx],
      ]);
      expect(toast.success).toHaveBeenCalledWith('DEC-005 raised with its files. The decision owner has been told.');
      expect(el.querySelector('[role="dialog"]')).toBeNull();
      expect(svc.list).toHaveBeenCalledTimes(2);
      expect(changed).toBe(1);
    });

    it('raises, then says which file did not arrive when an upload fails', async () => {
      await render(managerList());
      await openRaiseFilled();
      staged()!.files.set([pdf, docx]);
      fixture.detectChanges();
      const err = httpError(409, 'Files can no longer be added to or removed from a decided decision.');
      svc.create.and.returnValue(of({ success: true, data: clone(F3.raised) } as any));
      docSvc.upload.and.returnValues(of({ success: true, data: {} } as any), throwError(() => err));
      save();
      await settleAll();

      expect(toast.error).toHaveBeenCalledOnceWith(`DEC-005 was raised, but “plan.v2.docx” could not be attached: ${err.error.message} ` +
        'Add it from the decision’s files.');
      expect(isShownHere(err)).toBeTrue();
      expect(el.querySelector('[role="dialog"]')).toBeNull();
      expect(svc.list).toHaveBeenCalledTimes(2);
    });

    it('keeps the drawer when the raise is refused, and uploads nothing', async () => {
      await render(managerList());
      await openRaiseFilled();
      staged()!.files.set([pdf]);
      fixture.detectChanges();
      const err = httpError(409, 'This project is Completed: decisions can no longer be raised, edited or deleted.');
      svc.create.and.returnValue(throwError(() => err));
      save();
      await settleAll();

      expect(docSvc.upload).not.toHaveBeenCalled();
      expect(text(byId('dec-form-error'))).toBe(err.error.message);
      expect(staged()!.files()).toEqual([pdf]);
    });

    it('stages files only when raising; the edit drawer points to the files on the decision', async () => {
      await render(managerList());
      byId<HTMLButtonElement>(`dec-edit-${D1}`).click();
      await settle();
      expect(staged()).toBeUndefined();
      expect(text(el.querySelector('form.dec-drawer__body'))).toContain('Add or remove files with “Files” on the decision.');
    });
  });

});
