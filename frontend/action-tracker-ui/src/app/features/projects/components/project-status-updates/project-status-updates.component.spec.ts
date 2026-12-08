import { Component, input, output } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { HttpErrorResponse } from '@angular/common/http';
import { BehaviorSubject, of, throwError } from 'rxjs';

import { ProjectStatusUpdatesComponent } from './project-status-updates.component';
import { ProjectStatusUpdateService } from '../../../../services/project-status-update.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { ToastService } from '../../../../core/services/toast.service';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { DocumentsSectionComponent } from '../../../../shared/components/documents-section/documents-section.component';
import { StagedFilesComponent } from '../../../../shared/components/staged-files/staged-files.component';
import { DocumentService } from '../../../../core/services/document.service';
import { isShownHere } from '../../../../core/http/server-reason';
import {
  ProjectStatusUpdate, ProjectStatusUpdateList, ProjectStatusUpdateState,
} from '../../../../models/project-status-update.model';
import { todayInTimeZone } from '../../../../shared/utils/actual-dates.util';
import { STATUS_UPDATE_EMPTY_MESSAGE } from '../../../../shared/utils/project-status-update-rules.util';
// Generated from the DTOs with the API's JSON options (apishape F2Fixtures) — not written by hand.
import F2 from './testing/api-fixtures-f2.json';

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

const PROJECT = F2.managerList.projectId;
const clone = <T>(v: unknown): T => JSON.parse(JSON.stringify(v)) as T;
const managerList = () => clone<ProjectStatusUpdateList>(F2.managerList);
const viewerList = () => clone<ProjectStatusUpdateList>(F2.viewerList);
const staleEmpty = () => clone<ProjectStatusUpdateList>(F2.staleEmptyList);

// WO-2026-12 F-2: the project page's Status updates view — latest on top, history, the
// caller's draft, the compose form (Save draft / Submit with confirmation), the stale
// notice and "Request status update"; every control follows a server flag + permission.
describe('ProjectStatusUpdatesComponent (WO-2026-12 F-2)', () => {
  let fixture: ComponentFixture<ProjectStatusUpdatesComponent>;
  let svc: jasmine.SpyObj<ProjectStatusUpdateService>;
  let docSvc: jasmine.SpyObj<DocumentService>;
  let toast: jasmine.SpyObj<ToastService>;
  let granted: Set<string>;
  let states: ProjectStatusUpdateState[];
  let el: HTMLElement;

  async function render(list: ProjectStatusUpdateList, perms = ['Projects.View', 'Projects.Edit']): Promise<void> {
    granted = new Set(perms);
    svc.list.and.returnValue(of({ success: true, data: list } as any));
    await TestBed.configureTestingModule({
      imports: [ProjectStatusUpdatesComponent],
      providers: [
        { provide: ProjectStatusUpdateService, useValue: svc },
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
      .overrideComponent(ProjectStatusUpdatesComponent, {
        remove: { imports: [ConfirmDialogComponent, DocumentsSectionComponent] },
        add: { imports: [StubConfirmDialogComponent, StubDocumentsSectionComponent] },
      })
      .compileComponents();
    fixture = TestBed.createComponent(ProjectStatusUpdatesComponent);
    states = [];
    fixture.componentInstance.stateChange.subscribe(s => states.push(s));
    fixture.componentRef.setInput('projectId', PROJECT);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    el = fixture.nativeElement as HTMLElement;
  }

  const text = (node: Element | null | undefined) => (node?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const button = (scope: ParentNode, label: string) => Array.from(scope.querySelectorAll<HTMLButtonElement>('button'))
    .find(b => text(b).startsWith(label));
  const dialogs = () => fixture.debugElement.queryAll(d => d.componentInstance instanceof StubConfirmDialogComponent)
    .map(d => d.componentInstance as StubConfirmDialogComponent);
  const dialog = (title: string) => dialogs().find(d => d.title() === title)!;
  const form = () => el.querySelector<HTMLFormElement>('form.psu-form');

  function type(id: string, value: string): void {
    const field = el.querySelector<HTMLInputElement | HTMLTextAreaElement>(`#${id}`)!;
    field.value = value;
    field.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  function setDate(value: string): void {
    const field = el.querySelector<HTMLInputElement>('#psu-report-date')!;
    field.value = value;
    field.dispatchEvent(new Event('change'));
    fixture.detectChanges();
  }

  function httpError(status: number, message: string): HttpErrorResponse {
    return new HttpErrorResponse({ status, error: { success: false, message } });
  }

  beforeEach(() => {
    svc = jasmine.createSpyObj<ProjectStatusUpdateService>('ProjectStatusUpdateService',
      ['list', 'latest', 'create', 'update', 'submit', 'delete', 'request']);
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error', 'info', 'warning']);
    docSvc = jasmine.createSpyObj<DocumentService>('DocumentService', ['getByEntity', 'upload', 'download', 'delete']);
  });

  it('shows the latest update on top, the history below, and the own draft with its buttons', async () => {
    await render(managerList());

    expect(svc.list).toHaveBeenCalledOnceWith(PROJECT);
    expect(text(el.querySelector('.psu-summary'))).toBe('Last update submitted 3 Dec 2026 (4 days ago).');
    expect(el.querySelector('.psu-stale')).toBeNull();

    const latest = el.querySelector('#psu-latest')!;
    expect(text(latest.querySelector('.psu-author'))).toBe('Layla Lead');
    expect(text(latest.querySelector('.psu-headline'))).toBe('Headline issue: Switch delivery may slip two weeks');
    expect(text(latest.querySelector('.psu-report-date'))).toBe('Report date 3 Dec 2026');
    const rows = Array.from(latest.querySelectorAll('.psu-dl__row')).map(r => text(r.querySelector('dt')));
    expect(rows).toEqual(['Done', 'Next', 'Ask of the sponsor']);
    expect(latest.querySelector('dd')!.textContent).toBe('Design signed off.\nTwo of three sites surveyed.');
    // No write button on a submitted update — only its files toggle (2026-12-08).
    expect(Array.from(latest.querySelectorAll('button')).map(b => b.id)).toEqual(['psu-filesbtn-f2000002-aaaa-4bbb-8ccc-dddddddddddd']);

    const history = el.querySelectorAll('.psu-list > .psu-entry');
    expect(history.length).toBe(1);
    expect(text(history[0].querySelector('.psu-author'))).toBe('Omar Deputy');
    // Text only: the markup in the update is shown as characters, never as an element.
    expect(history[0].querySelector('dd')!.textContent).toBe('Kick-off held. <b>Not markup</b>');
    expect(history[0].querySelector('dd b')).toBeNull();

    const draft = el.querySelector('.psu-entry--draft')!;
    expect(text(draft)).toContain('Draft');
    expect(button(draft, 'Edit')).toBeDefined();
    expect(button(draft, 'Submit')).toBeDefined();
    expect(button(draft, 'Delete')).toBeDefined();
    // One draft per person: while it exists, the new-update form gives way to it.
    expect(form()).toBeNull();
  });

  it('gives a reader (canWrite false) no form and no draft buttons, but the request button', async () => {
    await render(viewerList());
    expect(form()).toBeNull();
    expect(el.querySelector('.psu-entry--draft')).toBeNull();
    expect(el.querySelectorAll('.psu-entry__actions').length).toBe(0);
    expect(el.querySelector('#psu-request-btn')).not.toBeNull();
    expect(text(el.querySelector('#psu-request-note'))).toBe('Last requested by Sara Sponsor on 6 Dec 2026, ' +
      new Date('2026-12-06T10:00:00.000Z').toTimeString().slice(0, 5) + '.');
  });

  it('follows Projects.Edit for the form and the draft buttons, and Projects.View for the request', async () => {
    const list = staleEmpty();
    await render(list, ['Projects.View']);
    expect(form()).toBeNull();
    expect(el.querySelector('#psu-request-btn')).not.toBeNull();

    TestBed.resetTestingModule();
    await render(managerList(), ['Projects.View']);
    expect(el.querySelectorAll('.psu-entry__actions').length).toBe(0);

    TestBed.resetTestingModule();
    await render(staleEmpty(), []);
    expect(svc.list).toHaveBeenCalledTimes(2);   // not for the caller without Projects.View
    expect(el.querySelector('.psu')).toBeNull();
  });

  it('gives an author who no longer manages the project (canWrite false) no buttons on the own draft', async () => {
    const list = managerList();
    list.canWrite = false;
    await render(list);
    expect(el.querySelector('.psu-entry--draft')).not.toBeNull();
    expect(el.querySelectorAll('.psu-entry__actions').length).toBe(0);
    expect(form()).toBeNull();
  });

  it("defaults the report date to today in the workspace calendar's time zone", async () => {
    // Kiritimati (UTC+14) and Pago Pago (UTC-11) are 25 hours apart: at any moment at least one of
    // them is on another date than UTC, so a form that ignored the time zone fails one of the two.
    for (const zone of ['Pacific/Kiritimati', 'Pacific/Pago_Pago']) {
      TestBed.resetTestingModule();
      await render(staleEmpty());
      fixture.componentRef.setInput('timeZoneId', zone);
      fixture.detectChanges();
      expect((el.querySelector('#psu-report-date') as HTMLInputElement).value).withContext(zone).toBe(todayInTimeZone(zone));
      expect((el.querySelector('#psu-report-date') as HTMLInputElement).max).withContext(zone).toBe(todayInTimeZone(zone));
    }
  });

  it('hides "Request status update" when the server says no (canRequestStatusUpdate false)', async () => {
    const list = viewerList();
    list.canRequestStatusUpdate = false;
    await render(list);
    expect(el.querySelector('#psu-request-btn')).toBeNull();
  });

  it('says a project is stale, and that nothing has been submitted yet', async () => {
    await render(staleEmpty());
    expect(text(el.querySelector('.psu-stale'))).toBe('Stale: no status update for more than 14 days.');
    expect(text(el.querySelector('.psu-summary'))).toBe('No status update has been submitted yet.');
    expect(text(el.querySelector('.psu-empty'))).toBe('No status update has been submitted yet.');
    expect(states.length).toBe(1);
    expect(states[0].isStale).toBeTrue();
    expect(states[0].projectId).toBe(PROJECT);
  });

  it('refuses an empty form on the client with the server\'s wording, and saves a draft with trimmed texts', async () => {
    await render(staleEmpty());
    expect(form()).not.toBeNull();
    expect((el.querySelector('#psu-report-date') as HTMLInputElement).value).toBe(todayInTimeZone(null));

    button(form()!, 'Save draft')!.click();
    fixture.detectChanges();
    expect(svc.create).not.toHaveBeenCalled();
    expect(text(el.querySelector('#psu-problems'))).toBe(STATUS_UPDATE_EMPTY_MESSAGE);

    svc.create.and.returnValue(of({ success: true, data: clone<ProjectStatusUpdate>(F2.draft) } as any));
    svc.list.and.returnValue(of({ success: true, data: managerList() } as any));
    type('psu-f-done', '  Vendor demo held.  ');
    type('psu-f-blockers', 'Network change window not yet agreed.');
    expect(el.querySelector('#psu-problems')).toBeNull();
    button(form()!, 'Save draft')!.click();
    fixture.detectChanges();

    expect(svc.create).toHaveBeenCalledOnceWith(PROJECT, {
      reportDate: todayInTimeZone(null), done: 'Vendor demo held.', next: null,
      blockers: 'Network change window not yet agreed.', headlineIssue: null, askOfSponsor: null, submit: false,
    });
    expect(toast.success).toHaveBeenCalledWith('Draft saved. Only you can see it.');
    expect(svc.list).toHaveBeenCalledTimes(2);
    expect(el.querySelector('.psu-entry--draft')).not.toBeNull();
  });

  it('refuses a report date after today', async () => {
    await render(staleEmpty());
    type('psu-f-next', 'Order the switches.');
    setDate('2999-01-01');
    button(form()!, 'Save draft')!.click();
    fixture.detectChanges();
    expect(svc.create).not.toHaveBeenCalled();
    expect(text(el.querySelector('#psu-problems'))).toBe(`The report date cannot be after today (${todayInTimeZone(null)}).`);
  });

  it('asks before submitting a new update, with the Action Updates wording, and submits on confirm', async () => {
    await render(staleEmpty());
    type('psu-f-headlineIssue', 'Switch delivery may slip');
    button(form()!, 'Submit')!.click();
    fixture.detectChanges();
    const d = dialog('Submit status update');
    expect(d.opened).toBe(1);
    expect(d.message()).toBe('Submit this status update? Everyone who can see this project will see it, ' +
      'and it cannot be changed or deleted afterwards — by anyone.');
    expect(svc.create).not.toHaveBeenCalled();

    svc.create.and.returnValue(of({ success: true, data: clone<ProjectStatusUpdate>(F2.submittedNow) } as any));
    d.confirmed.emit(true);
    fixture.detectChanges();
    expect(svc.create).toHaveBeenCalledOnceWith(PROJECT, jasmine.objectContaining({ headlineIssue: 'Switch delivery may slip', submit: true }));
    expect(toast.success).toHaveBeenCalledWith('Status update submitted.');
  });

  it('does nothing when the submit question is cancelled', async () => {
    await render(staleEmpty());
    type('psu-f-done', 'Something');
    button(form()!, 'Submit')!.click();
    dialog('Submit status update').confirmed.emit(false);
    fixture.detectChanges();
    expect(svc.create).not.toHaveBeenCalled();
  });

  it('shows the server\'s reason in the form and keeps the interceptor\'s toast away', async () => {
    await render(staleEmpty());
    type('psu-f-done', 'Something');
    const err = httpError(400, 'The report date cannot be after today (2026-12-07).');
    svc.create.and.returnValue(throwError(() => err));
    button(form()!, 'Save draft')!.click();
    fixture.detectChanges();
    expect(text(el.querySelector('#psu-form-error'))).toBe('The report date cannot be after today (2026-12-07).');
    expect(isShownHere(err)).toBeTrue();
    expect((el.querySelector('#psu-f-done') as HTMLTextAreaElement).value).toBe('Something');
  });

  it('reloads on a 409 (a draft already exists) and says why', async () => {
    await render(staleEmpty());
    type('psu-f-done', 'Something');
    svc.create.and.returnValue(throwError(() => httpError(409, 'You already have a draft status update for this project.')));
    svc.list.and.returnValue(of({ success: true, data: managerList() } as any));
    button(form()!, 'Save draft')!.click();
    fixture.detectChanges();
    expect(svc.list).toHaveBeenCalledTimes(2);
    expect(el.querySelector('.psu-entry--draft')).not.toBeNull();
  });

  it('edits the own draft in place and saves every field', async () => {
    await render(managerList());
    const draft = el.querySelector('.psu-entry--draft')!;
    button(draft, 'Edit')!.click();
    fixture.detectChanges();
    expect(form()).not.toBeNull();
    expect(el.querySelector('.psu-entry--draft form')).not.toBeNull();
    expect((el.querySelector('#psu-report-date') as HTMLInputElement).value).toBe('2026-12-07');
    expect((el.querySelector('#psu-f-done') as HTMLTextAreaElement).value).toBe('Vendor demo held.');
    expect(button(form()!, 'Submit')).toBeUndefined();

    svc.update.and.returnValue(of({ success: true, data: clone<ProjectStatusUpdate>(F2.draft) } as any));
    type('psu-f-next', 'Agree the window.');
    button(form()!, 'Save draft')!.click();
    fixture.detectChanges();
    expect(svc.update).toHaveBeenCalledOnceWith(PROJECT, F2.draft.id, {
      reportDate: '2026-12-07', done: 'Vendor demo held.', next: 'Agree the window.',
      blockers: 'Network change window not yet agreed.', headlineIssue: null, askOfSponsor: null,
    });
    expect(toast.success).toHaveBeenCalledWith('Draft updated.');
  });

  it('cancels an edit without saving', async () => {
    await render(managerList());
    button(el.querySelector('.psu-entry--draft')!, 'Edit')!.click();
    fixture.detectChanges();
    button(form()!, 'Cancel')!.click();
    fixture.detectChanges();
    expect(form()).toBeNull();
    expect(svc.update).not.toHaveBeenCalled();
  });

  it('submits and deletes the own draft only after confirmation', async () => {
    await render(managerList());
    const draft = el.querySelector('.psu-entry--draft')!;

    svc.submit.and.returnValue(of({ success: true, data: clone<ProjectStatusUpdate>(F2.submittedNow) } as any));
    button(draft, 'Submit')!.click();
    const s = dialog('Submit status update');
    expect(s.opened).toBe(1);
    s.confirmed.emit(true);
    fixture.detectChanges();
    expect(svc.submit).toHaveBeenCalledOnceWith(PROJECT, F2.draft.id);

    svc.delete.and.returnValue(of(undefined as any));
    button(el.querySelector('.psu-entry--draft')!, 'Delete')!.click();
    const d = dialog('Delete draft');
    expect(d.danger()).toBeTrue();
    d.confirmed.emit(false);
    expect(svc.delete).not.toHaveBeenCalled();
    button(el.querySelector('.psu-entry--draft')!, 'Delete')!.click();
    d.confirmed.emit(true);
    fixture.detectChanges();
    expect(svc.delete).toHaveBeenCalledOnceWith(PROJECT, F2.draft.id);
    expect(toast.success).toHaveBeenCalledWith('Draft deleted.');
  });

  it('requests a status update after confirmation, then says when the next request is possible', async () => {
    await render(viewerList());
    const blocked = clone<ProjectStatusUpdateState>(F2.blockedState);
    blocked.nextRequestAllowedAt = new Date(Date.now() + 23 * 3600_000).toISOString();
    svc.request.and.returnValue(of({ success: true, data: blocked } as any));

    (el.querySelector('#psu-request-btn') as HTMLButtonElement).click();
    const d = dialog('Request status update');
    expect(d.opened).toBe(1);
    expect(d.message()).toContain('A project can be asked once in 24 hours.');
    expect(svc.request).not.toHaveBeenCalled();
    d.confirmed.emit(true);
    fixture.detectChanges();

    expect(svc.request).toHaveBeenCalledOnceWith(PROJECT);
    expect(toast.success).toHaveBeenCalled();
    expect((el.querySelector('#psu-request-btn') as HTMLButtonElement).disabled).toBeTrue();
    expect(text(el.querySelector('#psu-request-note'))).toContain('A new request is possible after');
    expect(states[states.length - 1].nextRequestAllowedAt).toBe(blocked.nextRequestAllowedAt);
  });

  it('disables the request button only while the 24 hours run', async () => {
    const list = viewerList();
    list.nextRequestAllowedAt = new Date(Date.now() + 3600_000).toISOString();
    await render(list);
    expect((el.querySelector('#psu-request-btn') as HTMLButtonElement).disabled).toBeTrue();

    TestBed.resetTestingModule();
    const past = viewerList();
    past.nextRequestAllowedAt = new Date(Date.now() - 1000).toISOString();
    await render(past);
    expect((el.querySelector('#psu-request-btn') as HTMLButtonElement).disabled).toBeFalse();
    expect(text(el.querySelector('#psu-request-note'))).not.toContain('A new request is possible after');
  });

  it('shows a refused request next to the button and reloads', async () => {
    await render(viewerList());
    const err = httpError(409, 'A status update was already requested within the last 24 hours. A new request is possible after 2026-12-08 09:30 UTC.');
    svc.request.and.returnValue(throwError(() => err));
    (el.querySelector('#psu-request-btn') as HTMLButtonElement).click();
    dialog('Request status update').confirmed.emit(true);
    fixture.detectChanges();
    expect(text(el.querySelector('.psu-request [role="alert"]'))).toBe(err.error.message);
    expect(isShownHere(err)).toBeTrue();
    expect(svc.list).toHaveBeenCalledTimes(2);
  });

  it('offers Try again when the list cannot be loaded', async () => {
    svc.list.and.returnValue(throwError(() => httpError(500, 'down')));
    granted = new Set(['Projects.View']);
    await TestBed.configureTestingModule({
      imports: [ProjectStatusUpdatesComponent],
      providers: [
        { provide: ProjectStatusUpdateService, useValue: svc },
        { provide: DocumentService, useValue: docSvc },
        { provide: ToastService, useValue: toast },
        { provide: PermissionStateService, useValue: { permissions$: new BehaviorSubject<unknown[]>([]), hasPermission: () => true } },
      ],
    }).overrideComponent(ProjectStatusUpdatesComponent, {
      remove: { imports: [ConfirmDialogComponent] }, add: { imports: [StubConfirmDialogComponent] },
    }).compileComponents();
    fixture = TestBed.createComponent(ProjectStatusUpdatesComponent);
    fixture.componentRef.setInput('projectId', PROJECT);
    fixture.detectChanges();
    el = fixture.nativeElement;
    expect(text(el.querySelector('[role="alert"]'))).toContain('Status updates could not be loaded.');
    svc.list.and.returnValue(of({ success: true, data: managerList() } as any));
    button(el, 'Try again')!.click();
    fixture.detectChanges();
    expect(el.querySelector('#psu-latest')).not.toBeNull();
  });
  // ── Files (2026-12-08: they replace the project's own files) ─────────────
  describe('files', () => {
    const DRAFT = F2.draft.id;
    const LATEST = 'f2000002-aaaa-4bbb-8ccc-dddddddddddd';
    const OLDER = 'f2000003-aaaa-4bbb-8ccc-dddddddddddd';
    const pdf = new File(['%PDF-1.4'], 'minutes.pdf', { type: 'application/pdf' });
    const docx = new File(['x'], 'plan.v2.docx');

    const toggle = (id: string) => el.querySelector<HTMLButtonElement>(`#psu-filesbtn-${id}`);
    const panel = (id: string) => fixture.debugElement.query(By.css(`#psu-files-${id} app-documents-section`))
      ?.componentInstance as StubDocumentsSectionComponent | undefined;
    const staged = () => fixture.debugElement.query(By.directive(StagedFilesComponent)).componentInstance as StagedFilesComponent;
    async function settle(): Promise<void> {
      for (let i = 0; i < 3; i++) { await fixture.whenStable(); await new Promise(r => setTimeout(r)); fixture.detectChanges(); }
    }

    it('shows "Files (n)" where an update has files or its author may still attach some', async () => {
      await render(managerList());
      expect(text(toggle(DRAFT))).toBe('Files of this update (1)');
      expect(text(toggle(LATEST))).toBe('Files of this update (2)');
      expect(toggle(OLDER)).toBeNull();
      expect(panel(DRAFT)).toBeUndefined();

      toggle(DRAFT)!.click();
      toggle(LATEST)!.click();
      fixture.detectChanges();
      expect(toggle(DRAFT)!.getAttribute('aria-expanded')).toBe('true');
      const own = panel(DRAFT)!;
      expect([own.entityType(), own.entityId(), own.canUpload(), own.canDelete(), own.maxFiles(), own.compact()])
        .toEqual(['ProjectStatusUpdate', DRAFT, true, true, 10, true]);
      const submitted = panel(LATEST)!;
      expect([submitted.entityType(), submitted.canUpload(), submitted.canDelete()]).toEqual(['ProjectStatusUpdate', false, false]);

      // The open panel's count wins over the list's.
      own.countChange.emit(3);
      fixture.detectChanges();
      expect(text(toggle(DRAFT))).toBe('Files of this update (3)');
      toggle(DRAFT)!.click();
      fixture.detectChanges();
      expect(panel(DRAFT)).toBeUndefined();
    });

    it('makes the own draft\'s files read-only without Projects.Edit or once the author may no longer write', async () => {
      await render(managerList(), ['Projects.View']);
      toggle(DRAFT)!.click();
      fixture.detectChanges();
      expect([panel(DRAFT)!.canUpload(), panel(DRAFT)!.canDelete()]).toEqual([false, false]);

      TestBed.resetTestingModule();
      const list = managerList();
      list.canWrite = false;
      await render(list);
      toggle(DRAFT)!.click();
      fixture.detectChanges();
      expect([panel(DRAFT)!.canUpload(), panel(DRAFT)!.canDelete()]).toEqual([false, false]);
    });

    it('offers "Attach files" only in the new-update form', async () => {
      await render(staleEmpty());
      expect(form()!.querySelector('app-staged-files')).not.toBeNull();
      TestBed.resetTestingModule();
      await render(managerList());
      button(el.querySelector('.psu-entry--draft')!, 'Edit')!.click();
      fixture.detectChanges();
      expect(form()!.querySelector('app-staged-files')).toBeNull();
    });

    it('Save draft with staged files creates the draft, then uploads each file, and submits nothing', async () => {
      await render(staleEmpty());
      type('psu-f-done', 'Vendor demo held.');
      staged().files.set([pdf, docx]);
      fixture.detectChanges();
      const order: string[] = [];
      svc.create.and.callFake(() => { order.push('create'); return of({ success: true, data: clone<ProjectStatusUpdate>(F2.draft) } as any); });
      docSvc.upload.and.callFake((_t, _i, name) => { order.push('upload ' + name); return of({ success: true, data: {} } as any); });
      svc.list.and.returnValue(of({ success: true, data: managerList() } as any));

      button(form()!, 'Save draft')!.click();
      await settle();

      expect(order).toEqual(['create', 'upload minutes', 'upload plan.v2']);
      expect(svc.create).toHaveBeenCalledOnceWith(PROJECT, jasmine.objectContaining({ done: 'Vendor demo held.', submit: false }));
      expect(docSvc.upload.calls.allArgs()).toEqual([
        ['ProjectStatusUpdate', DRAFT, 'minutes', pdf], ['ProjectStatusUpdate', DRAFT, 'plan.v2', docx],
      ]);
      expect(svc.submit).not.toHaveBeenCalled();
      expect(toast.success).toHaveBeenCalledWith('Draft saved with its files. Only you can see it.');
      expect(fixture.componentInstance.staged()).toEqual([]);
    });

    it('Submit with staged files names them in the question, then creates a draft, uploads, and submits', async () => {
      await render(staleEmpty());
      type('psu-f-headlineIssue', 'Switch delivery may slip');
      staged().files.set([pdf]);
      fixture.detectChanges();
      button(form()!, 'Submit')!.click();
      fixture.detectChanges();
      const d = dialog('Submit status update');
      expect(d.message()).toBe('Submit this status update with its file? Everyone who can see this project will see it, ' +
        'and it cannot be changed or deleted afterwards — by anyone.');

      const order: string[] = [];
      svc.create.and.callFake(() => { order.push('create'); return of({ success: true, data: clone<ProjectStatusUpdate>(F2.draft) } as any); });
      docSvc.upload.and.callFake(() => { order.push('upload'); return of({ success: true, data: {} } as any); });
      svc.submit.and.callFake(() => { order.push('submit'); return of({ success: true, data: clone<ProjectStatusUpdate>(F2.submittedNow) } as any); });
      svc.list.and.returnValue(of({ success: true, data: managerList() } as any));
      d.confirmed.emit(true);
      await settle();

      expect(order).toEqual(['create', 'upload', 'submit']);
      expect(svc.create).toHaveBeenCalledOnceWith(PROJECT, jasmine.objectContaining({ headlineIssue: 'Switch delivery may slip', submit: false }));
      expect(svc.submit).toHaveBeenCalledOnceWith(PROJECT, DRAFT);
      expect(toast.success).toHaveBeenCalledWith('Status update submitted with its files.');
    });

    it('names the files of a draft in the submit question', async () => {
      await render(managerList());
      button(el.querySelector('.psu-entry--draft')!, 'Submit')!.click();
      fixture.detectChanges();
      expect(dialog('Submit status update').message()).toBe('Submit this status update with its file? Everyone who can see ' +
        'this project will see it, and it cannot be changed or deleted afterwards — by anyone.');
    });

    it('keeps the draft when an upload fails, says which file and that it was not submitted', async () => {
      await render(staleEmpty());
      type('psu-f-done', 'Vendor demo held.');
      staged().files.set([pdf, docx]);
      fixture.detectChanges();
      const err = httpError(409, 'Files can no longer be added to or removed from a submitted status update.');
      svc.create.and.returnValue(of({ success: true, data: clone<ProjectStatusUpdate>(F2.draft) } as any));
      docSvc.upload.and.returnValues(of({ success: true, data: {} } as any), throwError(() => err));
      svc.list.and.returnValue(of({ success: true, data: managerList() } as any));
      button(form()!, 'Submit')!.click();
      fixture.detectChanges();
      dialog('Submit status update').confirmed.emit(true);
      await settle();

      expect(svc.submit).not.toHaveBeenCalled();
      expect(toast.error).toHaveBeenCalledOnceWith('The status update was saved as a draft, but “plan.v2.docx” could not be ' +
        `attached: ${err.error.message} It was not submitted.`);
      expect(isShownHere(err)).toBeTrue();
      expect(svc.list).toHaveBeenCalledTimes(2);
      expect(fixture.componentInstance.staged()).toEqual([]);
    });

    it('keeps the form when the draft itself is refused and uploads nothing', async () => {
      await render(staleEmpty());
      type('psu-f-done', 'Vendor demo held.');
      staged().files.set([pdf]);
      fixture.detectChanges();
      const err = httpError(409, 'You already have a draft status update for this project.');
      svc.create.and.returnValue(throwError(() => err));
      button(form()!, 'Save draft')!.click();
      await settle();

      expect(docSvc.upload).not.toHaveBeenCalled();
      expect(text(el.querySelector('#psu-form-error'))).toBe(err.error.message);
      expect(fixture.componentInstance.staged()).toEqual([pdf]);
    });
  });

});
