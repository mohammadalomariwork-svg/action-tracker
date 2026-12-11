import { Component, input, output } from '@angular/core';
import { HttpRequest, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { BehaviorSubject } from 'rxjs';

import { environment } from '../../../../../environments/environment';
import { errorInterceptor } from '../../../../core/interceptors/error.interceptor';
import { ToastService } from '../../../../core/services/toast.service';
import { MeetingReview, MeetingReviewAction } from '../../../../models/project-meeting.model';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
// Recorded through the API's own pipeline (scratch recorder test) — not written by hand.
import { Mm5Fixtures, mm5 } from '../../../../shared/testing/mm5-fixtures';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { unsavedChangesGuard } from '../../../admin/dashboards/unsaved-changes.guard';
import { MeetingReviewComponent } from './meeting-review.component';

/** Stand-in for the Bootstrap modal (its own spec covers it): the spec answers for the user. */
@Component({ selector: 'app-confirm-dialog', standalone: true, template: '' })
class StubConfirmDialogComponent {
  readonly title = input('');
  readonly message = input('');
  readonly confirmLabel = input('');
  readonly cancelLabel = input('');
  readonly danger = input(false);
  readonly confirmed = output<boolean>();
  readonly modalEl = { nativeElement: document.createElement('div') };
  opened = 0;
  open(): void { this.opened++; }
}

@Component({ standalone: true, template: '<p>elsewhere</p>' })
class ElsewhereComponent {}

// WO-2026-14 MM-5: the review and convert page of one meeting — its own route under the project.
describe('MeetingReviewComponent (WO-2026-14 MM-5)', () => {
  const API = environment.apiBaseUrl;
  let F: Mm5Fixtures;
  let http: HttpTestingController;
  let toast: jasmine.SpyObj<ToastService>;
  let granted: Set<string>;
  let asked: HttpRequest<unknown>[];
  let harness: RouterTestingHarness;
  let page: MeetingReviewComponent;
  let el: HTMLElement;

  const P = () => F.ids.project;
  const M = () => F.ids.meeting;
  const row = (n: number) => F.ids.rows[n - 1];
  const meetingUrl = (suffix = '') => `${API}/projects/${P()}/meetings/${M()}${suffix}`;

  beforeEach(() => {
    F = mm5();
    asked = [];
    granted = new Set(['Projects.View', 'Projects.Edit', 'ActionItems.Create', 'ActionItems.View']);
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error', 'warning', 'info']);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor, (req, next) => { asked.push(req); return next(req); }])),
        provideHttpClientTesting(),
        provideRouter([
          {
            path: 'projects/:projectId/meetings/:meetingId', component: MeetingReviewComponent,
            canDeactivate: [unsavedChangesGuard],
          },
          { path: '**', component: ElsewhereComponent },
        ]),
        { provide: ToastService, useValue: toast },
        {
          provide: PermissionStateService,
          useValue: {
            permissions$: new BehaviorSubject<unknown[]>([]),
            hasPermission: (area: string, action: string) => granted.has(`${area}.${action}`),
          },
        },
      ],
    }).overrideComponent(MeetingReviewComponent, {
      remove: { imports: [ConfirmDialogComponent] },
      add: { imports: [StubConfirmDialogComponent] },
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http.match(r => r.url.endsWith('/calendar'));
    http.verify();
  });

  /** Opens the page and answers the project, the meeting and — when asked — the review. */
  async function open(opts: {
    project?: unknown; detail?: unknown; detailStatus?: number; review?: unknown; reviewStatus?: number; meetingId?: string;
  } = {}): Promise<void> {
    const id = opts.meetingId ?? M();
    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(`/projects/${P()}/meetings/${id}`);
    http.expectOne(`${API}/projects/${P()}`).flush(opts.project ?? F.projectLead);
    const d = http.expectOne(`${API}/projects/${P()}/meetings/${id}`);
    if (opts.detailStatus) d.flush(opts.detail ?? F.detailNotFound, { status: opts.detailStatus, statusText: 'x' });
    else d.flush(opts.detail ?? F.detail);
    await settle();
    const review = http.match(`${API}/projects/${P()}/meetings/${id}/review`);
    if (review.length) {
      if (opts.reviewStatus) review[0].flush(opts.review ?? {}, { status: opts.reviewStatus, statusText: 'x' });
      else review[0].flush(opts.review ?? F.review);
    }
    await settle();
    calendar();
    await settle();
    page = harness.routeDebugElement!.componentInstance as MeetingReviewComponent;
    el = harness.routeNativeElement!;
  }

  function calendar(): void {
    for (const r of http.match(req => req.url.endsWith('/calendar'))) r.flush(F['calendar'] as object);
  }

  async function settle(): Promise<void> {
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
  }

  /** The interceptor toasts one task after an error: let that task run before asking about toasts. */
  const afterToastTask = () => new Promise<void>(r => setTimeout(r));
  const aTask = afterToastTask;

  const q = <T extends Element = HTMLElement>(sel: string) => el.querySelector(sel) as T | null;
  const byId = <T extends HTMLElement = HTMLElement>(id: string) => document.getElementById(id) as T | null;
  const text = (node: Element | null | undefined) => (node?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const rowEl = (id: string) => byId(`mr-row-${id}`);
  const tick = (id: string) => byId<HTMLInputElement>(`mr-tick-${id}`);
  const dialog = (title: string) => harness.fixture.debugElement
    .queryAll(d => d.componentInstance instanceof StubConfirmDialogComponent)
    .map(d => d.componentInstance as StubConfirmDialogComponent).find(d => d.title() === title)!;
  const posts = (suffix: string) => asked.filter(r => r.method !== 'GET' && r.url.endsWith(suffix));

  async function click(id: string): Promise<void> {
    byId<HTMLButtonElement>(id)!.click();
    await settle();
  }

  async function setTicks(ids: string[]): Promise<void> {
    await click('mr-untick-all');
    for (const id of ids) {
      const box = tick(id)!;
      box.checked = true;
      box.dispatchEvent(new Event('change'));
    }
    await settle();
  }

  async function type(id: string, value: string, event = 'input'): Promise<void> {
    const input = byId<HTMLInputElement>(id)!;
    input.value = value;
    input.dispatchEvent(new Event(event));
    await settle();
  }

  // ── Loading and who sees what ───────────────────────────────────────────────────────────────

  it('loads the project, the meeting and its review for a manager — three requests, the 14 rows in the server\'s order', async () => {
    await open();
    expect(asked.filter(r => !r.url.endsWith('/calendar')).map(r => `${r.method} ${r.url.replace(API, '')}`)).toEqual([
      `GET /projects/${P()}`,
      `GET /projects/${P()}/meetings/${M()}`,
      `GET /projects/${P()}/meetings/${M()}/review`,
    ]);
    const rows = Array.from(el.querySelectorAll('.mr-rows > .mr-row'));
    expect(rows.length).toBe(14);
    expect(rows.map(r => r.id)).toEqual(F.ids.rows.map(id => `mr-row-${id}`));
    expect(text(q('#mr-heading'))).toBe('Steering committee 12');
    expect(text(q('#mr-summary'))).toBe('13 proposed · 0 created · 1 skipped');
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('shows every text from the minutes as characters, with dir="auto" — a <script>, markup and links stay text', async () => {
    await open();
    const r10 = rowEl(row(10))!;
    expect(text(r10.querySelector('.mr-row__title'))).toContain("<script>alert('x')</script> Check <b>access</b> logs");
    expect(text(r10)).toContain('Owner in the minutes: <img src=x onerror=alert(1)>');
    expect(r10.querySelector('.mr-row__title [dir="auto"]')).not.toBeNull();
    // Panels: the attendee with markup, the discussion items.
    el.querySelectorAll('details').forEach(d => (d as HTMLDetailsElement).open = true);
    await settle();
    expect(text(el)).toContain("<b>Guest</b> <script>alert('g')</script>");
    // Not one element came from the data: no script, b, img or javascript: link anywhere on the page.
    expect(el.querySelectorAll('script, b, img').length).toBe(0);
    expect(Array.from(el.querySelectorAll('a')).some(a => (a.getAttribute('href') ?? '').startsWith('javascript'))).toBeFalse();
    // The editor shows the notes' link as text too.
    await click(`mr-edit-${row(10)}`);
    expect(text(rowEl(row(10))!.querySelector('.mr-minutes'))).toContain('<a href="javascript:alert(2)">details</a>');
    expect(byId<HTMLInputElement>(`mr-title-${row(10)}`)!.value).toBe("<script>alert('x')</script> Check <b>access</b> logs");
    expect(el.querySelectorAll('script, b, img').length).toBe(0);
    const dd = (term: string) => Array.from(el.querySelectorAll('.mr-facts > div'))
      .find(d => text(d.querySelector('dt')) === term)!.querySelector('dd')!;
    expect(text(dd('Location'))).toBe('Board room, Main campus');
    for (const term of ['Location', 'Meeting no.', 'Time', 'Duration']) expect(dd(term).getAttribute('dir')).withContext(term).toBe('auto');
    expect(q('#mr-heading')!.getAttribute('dir')).toBe('auto');
    expect(rowEl(row(11))!.querySelector('.mr-row__title [dir="auto"]')!.textContent).toBe('مراجعة خطة التدريب');
  });

  it('asks for no review for someone who only sees the project: rows read-only, no tick, no Edit, created items linked', async () => {
    granted = new Set(['Projects.View', 'ActionItems.View']);
    await open({ project: F.projectViewer, detail: F.detailViewer });
    expect(asked.some(r => r.url.endsWith('/review'))).toBeFalse();
    expect(el.querySelectorAll('.mr-rows > .mr-row').length).toBe(14);
    expect(el.querySelectorAll('input[type="checkbox"], #mr-create, #mr-finish, [id^="mr-edit-"]').length).toBe(0);
    expect(q('#mr-edit-meeting')).toBeNull();
    expect(text(el)).toContain('Owner in the minutes: <img src=x onerror=alert(1)>');
  });

  it('asks for no review from someone holding Projects.Edit who does not manage this project (the server\'s canManage)', async () => {
    await open({ project: F.projectViewer, detail: F.detailViewer });
    expect(asked.some(r => r.url.endsWith('/review'))).toBeFalse();
    expect(el.querySelectorAll('input[type="checkbox"], #mr-create, [id^="mr-edit-"]').length).toBe(0);
  });

  it('asks for no review from a manager without Projects.Edit (the route\'s permission)', async () => {
    granted = new Set(['Projects.View']);
    await open();
    expect(asked.some(r => r.url.endsWith('/review'))).toBeFalse();
    expect(el.querySelectorAll('input[type="checkbox"]').length).toBe(0);
  });

  it('shows the meeting read-only with the reason when the review is refused, and does not toast', async () => {
    await open({ review: F.reviewNotReady, reviewStatus: 409 });
    await afterToastTask();
    expect(text(el)).toContain('The minutes of this meeting have not been read, so there is nothing to review.');
    expect(el.querySelectorAll('input[type="checkbox"]').length).toBe(0);
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('answers a hidden or made-up meeting with one sentence and no toast', async () => {
    await open({ meetingId: F.ids.madeUp, detailStatus: 404, detail: F.detailNotFound });
    await afterToastTask();
    expect(text(q('#mr-heading'))).toBe('Meeting not available');
    expect(text(el)).not.toContain(F.ids.madeUp);
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('says a meeting is still being read, or failed, and links back to the Meetings view — no review asked', async () => {
    await open({ meetingId: F.ids.processing, detail: F.detailProcessing });
    expect(asked.some(r => r.url.endsWith('/review'))).toBeFalse();
    expect(text(el)).toContain('The minutes are still being read.');
    const back = Array.from(el.querySelectorAll('a')).find(a => text(a) === 'Back to the meetings')!;
    expect(back.getAttribute('href')).toBe(`/projects/${P()}?view=meetings&meeting=${F.ids.processing}`);
  });

  it('a failed meeting shows the application\'s sentence', async () => {
    await open({ meetingId: F.ids.failed, detail: F.detailFailed });
    expect(text(el)).toContain('This document was not recognised as meeting minutes.');
  });

  // ── Ticking: the server's flags decide ──────────────────────────────────────────────────────

  it('starts with the rows the server says start ticked; a blocked row cannot be ticked and says what it needs', async () => {
    await open();
    const startTicked = F.review.data!.actions.filter(a => a.startsTicked).map(a => a.id);
    expect(startTicked.length).toBeGreaterThan(0);
    for (const a of F.review.data!.actions.filter(x => x.state === 'proposed')) {
      expect(tick(a.id)!.checked).withContext(a.title).toBe(a.startsTicked);
      expect(tick(a.id)!.disabled).withContext(a.title).toBe(a.flags.blocked);
    }
    expect(tick(row(14))).toBeNull();   // skipped: nothing to tick
    expect(text(byId(`mr-needs-${row(1)}`))).toBe('Cannot be ticked yet — needs an assignee.');
    expect(text(byId(`mr-needs-${row(3)}`))).toBe('Cannot be ticked yet — needs an assignee and a planned end.');
    expect(text(byId(`mr-needs-${row(6)}`))).toBe('Cannot be ticked yet — needs planned dates on working days.');
    expect(text(rowEl(row(6)))).toContain('Planned end 2027-01-09 (Saturday) is not a working day');
    expect(text(byId(`mr-needs-${row(7)}`))).toBe('Cannot be ticked yet — needs planned dates within its milestone.');
    expect(tick(row(3))!.getAttribute('aria-describedby')).toBe(`mr-needs-${row(3)}`);
    expect(text(byId('mr-create'))).toBe(`Create ${startTicked.length} action items`);
  });

  it('names every row control for screen readers', async () => {
    await open();
    expect(tick(row(5))!.getAttribute('aria-label')).toBe('Create an action item from Proposed action 5: Send the minutes to all members');
    expect(byId(`mr-edit-${row(5)}`)!.getAttribute('aria-label')).toBe('Edit Proposed action 5: Send the minutes to all members');
    expect(byId(`mr-skip-${row(5)}`)!.getAttribute('aria-label')).toBe('Skip Proposed action 5: Send the minutes to all members');
    expect(byId(`mr-restore-${row(14)}`)!.getAttribute('aria-label')).toBe('Restore Proposed action 14: Print the agenda');
    expect(tick(row(13))!.getAttribute('aria-label')).toBe('Create an action item from Proposed action 13');
    expect(byId(`mr-confirm-${row(1)}`)!.getAttribute('aria-label'))
      .toBe('Confirm Khalid Rashid as assignee of Proposed action 1: Draft the vendor shortlist');
    expect(rowEl(row(5))!.getAttribute('aria-labelledby')).toBe(`mr-name-${row(5)}`);
  });

  it('marks completed-in-the-minutes and possibly tracked rows, not ticked but tickable', async () => {
    await open();
    expect(text(rowEl(row(8)))).toContain('Completed in the minutes');
    expect(tick(row(8))!.checked).toBeFalse();
    expect(tick(row(8))!.disabled).toBeFalse();
    const tracked = rowEl(row(9))!;
    expect(text(tracked)).toContain('Possibly tracked already as ACT-001');
    expect(tracked.querySelector('a')!.getAttribute('href')).toBe(`/actions/${F.review.data!.actions[8].flags.possiblyTracked!.actionItemId}/view`);
  });

  // ── A suggestion is not an assignment ───────────────────────────────────────────────────────

  it('shows a suggestion as a suggestion: nobody assigned, not tickable, until Confirm saves the row with those people', async () => {
    await open();
    const r1 = rowEl(row(1))!;
    expect(text(r1)).toContain('Assigned: nobody yet');
    expect(text(r1)).toContain('Suggested: Khalid Rashid — not assigned until confirmed.');
    expect(tick(row(1))!.disabled).toBeTrue();

    await click(`mr-confirm-${row(1)}`);
    const put = http.expectOne(meetingUrl(`/actions/${row(1)}`));
    expect(put.request.method).toBe('PUT');
    const a = F.review.data!.actions[0];
    expect(put.request.body).toEqual({
      title: a.title, description: a.description ?? null, assigneeIds: [F.ids.khalid],
      plannedStart: a.plannedStart ?? null, plannedEnd: a.plannedEnd ?? null, priority: 3, milestoneId: a.milestoneId ?? null,
    });
    put.flush(F.rowConfirmed);
    await settle();
    expect(text(rowEl(row(1)))).toContain('Assigned: Khalid Rashid');
    expect(tick(row(1))!.disabled).toBeFalse();
    expect(tick(row(1))!.checked).toBe(F.rowConfirmed.data!.actions[0].startsTicked);
  });

  it('never sends a suggestion that was not saved: "Use suggestion" only fills the editor, and Create waits for Save', async () => {
    await open();
    await click(`mr-edit-${row(1)}`);
    await click(`mr-use-${row(1)}`);
    expect(asked.filter(r => r.method !== 'GET').length).toBe(0);
    expect(text(rowEl(row(1))!.querySelector('app-person-picker'))).toContain('Khalid Rashid');
    expect(byId<HTMLButtonElement>('mr-create')!.disabled).toBeTrue();
    expect(text(byId('mr-create-why'))).toBe('Save or cancel your changes first: only saved rows are created.');
    // Cancel: back to what the server has; nothing was sent.
    const cancel = Array.from(rowEl(row(1))!.querySelectorAll('button')).find(b => text(b) === 'Cancel')!;
    cancel.click();
    await settle();
    expect(text(rowEl(row(1)))).toContain('Assigned: nobody yet');
    expect(byId<HTMLButtonElement>('mr-create')!.disabled).toBeFalse();
    expect(asked.filter(r => r.method !== 'GET').length).toBe(0);
  });

  it('an editor merely opened keeps the row ticked and says nothing; a change holds the tick and says why', async () => {
    await open();
    const box = () => byId<HTMLInputElement>(`mr-tick-${row(5)}`)!;
    expect(box().checked).toBeTrue();
    await click(`mr-edit-${row(5)}`);
    expect(box().checked).toBeTrue();
    expect(box().disabled).toBeFalse();
    expect(byId(`mr-unsaved-${row(5)}`)).toBeNull();
    expect(box().getAttribute('aria-describedby')).toBeNull();
    expect(text(byId('mr-create'))).toBe('Create 4 action items');
    await type(`mr-title-${row(5)}`, 'Send the minutes to every member');
    expect(box().disabled).toBeTrue();
    expect(text(byId('mr-create'))).toBe('Create 3 action items');
    expect(page.toCreate().map(a => a.id)).not.toContain(row(5));
    expect(text(byId(`mr-unsaved-${row(5)}`))).toBe('Save or cancel the changes to tick this row.');
    expect(box().getAttribute('aria-describedby')).toBe(`mr-unsaved-${row(5)}`);
  });

  it('offers the minutes\' candidates first in the picker and pre-selects nobody when two people share the name', async () => {
    await open();
    expect(text(rowEl(row(2)))).toContain('Several people fit “Mariam Ali” — choose in Edit.');
    expect(text(rowEl(row(2)))).toContain('Assigned: nobody yet');
    expect(byId(`mr-confirm-${row(2)}`)).toBeNull();
    expect(page.optionsFor(F.review.data!.actions[1]).slice(0, 2).map(o => o.userId).sort())
      .toEqual([F.ids.mariam1, F.ids.mariam2].sort());
    expect(text(rowEl(row(4)))).toContain('“IT Department” is a unit, not a person');
  });

  // ── Row editor: the action forms' parts, the server decides ─────────────────────────────────

  it('edits a row with the action forms\' parts and saves every field; a refusal is shown in the editor, once, no toast', async () => {
    await open();
    await click(`mr-edit-${row(5)}`);
    const r5 = rowEl(row(5))!;
    expect(r5.querySelector('app-person-picker')).not.toBeNull();
    expect(r5.querySelectorAll('input[type="date"]').length).toBe(2);
    expect(r5.querySelectorAll('app-working-day-hint').length).toBe(2);
    await type(`mr-title-${row(5)}`, 'x'.repeat(256));
    await click(`mr-save-${row(5)}`);
    const put = http.expectOne(meetingUrl(`/actions/${row(5)}`));
    expect((put.request.body as { title: string }).title.length).toBe(256);   // no length rule here: the server's
    // Every field is sent, as the server replaces them all — the saved people too.
    expect((put.request.body as { assigneeIds: string[] }).assigneeIds).toEqual(F.review.data!.actions[4].assigneeIds);
    expect(F.review.data!.actions[4].assigneeIds.length).toBeGreaterThan(0);
    put.flush(F.rowTooLong, { status: 400, statusText: 'Bad Request' });
    await settle();
    await afterToastTask();
    expect(text(byId(`mr-row-error-${row(5)}`))).toBe('Title must not exceed 255 characters.');
    expect(text(el).split('Title must not exceed 255 characters.').length - 1).toBe(1);
    expect(toast.error).not.toHaveBeenCalled();
    expect(document.activeElement).toBe(byId(`mr-row-error-${row(5)}`));
  });

  it('refuses a changed planned date on a non-working day before sending (the forms\' working-day rule)', async () => {
    await open();
    await click(`mr-edit-${row(5)}`);
    await type(`mr-end-${row(5)}`, '2027-01-16');   // a Saturday in KU Standard
    expect(text(byId(`mr-end-${row(5)}`)!.parentElement!.querySelector('app-working-day-hint'))).toContain('is not a working day');
    await click(`mr-save-${row(5)}`);
    expect(http.match(meetingUrl(`/actions/${row(5)}`)).length).toBe(0);
    expect(text(byId(`mr-row-error-${row(5)}`))).toContain('Planned end 2027-01-16 (Saturday) is not a working day');
  });

  it('saves every field the server replaces: the kept milestone and people, an emptied description as nothing', async () => {
    await open();
    const a = F.review.data!.actions[6];   // row 7: a milestone and one person
    expect(a.milestoneId).toBeTruthy();
    expect(a.assigneeIds.length).toBe(1);
    await click(`mr-edit-${row(7)}`);
    await type(`mr-desc-${row(7)}`, '   ');
    await click(`mr-save-${row(7)}`);
    const put = http.expectOne(meetingUrl(`/actions/${row(7)}`));
    expect(put.request.body).toEqual({
      title: a.title, description: null, assigneeIds: a.assigneeIds,
      plannedStart: a.plannedStart ?? null, plannedEnd: a.plannedEnd ?? null, priority: 2, milestoneId: a.milestoneId,
    });
    put.flush(F.rowRestored);
    await settle();
  });

  it('a changed planned end alone holds the tick until Save or Cancel', async () => {
    await open();
    await click(`mr-edit-${row(5)}`);
    expect(tick(row(5))!.disabled).toBeFalse();
    await type(`mr-end-${row(5)}`, '2026-12-17');   // a Thursday: no working-day refusal involved
    expect(tick(row(5))!.disabled).toBeTrue();
    expect(text(byId(`mr-unsaved-${row(5)}`))).toBe('Save or cancel the changes to tick this row.');
  });

  it('keeps an unchanged stored date (Q8): the Saturday the minutes gave is sent as it is, the server flags it', async () => {
    await open();
    await click(`mr-edit-${row(6)}`);
    await type(`mr-title-${row(6)}`, 'Collect the signed forms today');
    await click(`mr-save-${row(6)}`);
    const put = http.expectOne(meetingUrl(`/actions/${row(6)}`));
    expect((put.request.body as { plannedEnd: string }).plannedEnd).toBe('2027-01-09');
    put.flush(F.review);
    await settle();
  });

  it('skips and restores a row through the server; focus stays on the row', async () => {
    await open();
    await click(`mr-skip-${row(4)}`);
    const skip = http.expectOne(meetingUrl(`/actions/${row(4)}/skip`));
    expect(skip.request.method).toBe('PATCH');
    skip.flush(F.rowSkipped);
    await settle();
    expect(text(rowEl(row(4)))).toContain('Skipped');
    expect(tick(row(4))).toBeNull();
    expect(document.activeElement).toBe(byId(`mr-restore-${row(4)}`));
    await click(`mr-restore-${row(4)}`);
    const unskip = http.expectOne(meetingUrl(`/actions/${row(4)}/unskip`));
    expect(unskip.request.method).toBe('PATCH');
    unskip.flush(F.rowRestored);
    await settle();
    expect(document.activeElement).toBe(byId(`mr-skip-${row(4)}`));
  });

  // ── Convert ─────────────────────────────────────────────────────────────────────────────────

  it('creates nothing without the confirm dialog; "Stay" sends nothing', async () => {
    await open();
    await setTicks([row(5), row(13)]);
    await click('mr-create');
    expect(posts('/convert').length).toBe(0);
    const d = dialog('Create action items');
    expect(d.opened).toBe(1);
    expect(d.message()).toBe('Create 2 action items in Student portal renewal from this meeting? Each carries the source "MoM 12/2026", and its assignees are notified.');
    expect(d.confirmLabel()).toBe('Create 2 action items');
    d.confirmed.emit(false);
    await settle();
    expect(posts('/convert').length).toBe(0);
  });

  it('after a partial success creates only the rest on the second press; the refused row\'s reason is shown once, in place, no toast', async () => {
    await open();
    await setTicks([row(5), row(13)]);
    await click('mr-create');
    dialog('Create action items').confirmed.emit(true);
    await settle();
    const first = http.expectOne(meetingUrl('/convert'));
    expect(first.request.body).toEqual({ actionIds: [row(5), row(13)] });
    first.flush(F.convertPartial);
    await settle();
    await afterToastTask();

    const r5 = rowEl(row(5))!;
    expect(text(r5)).toContain('Created ACT-003');
    expect(r5.querySelector('a')!.getAttribute('href')).toBe(`/actions/${F.ids.createdItem}/view`);
    expect(tick(row(5))).toBeNull();
    const reason = byId(`mr-reason-${row(13)}`)!;
    expect(text(reason)).toBe('Not created: The Title field is required. Title is required.');
    // Once: neither the stored lastError nor a toast repeats it.
    expect(text(el)).not.toContain('One or more validation errors occurred.');
    expect(text(el).split('Title is required.').length - 1).toBe(1);
    expect(toast.error).not.toHaveBeenCalled();
    expect(document.activeElement).toBe(reason);

    // Second press, nothing changed: only the row still proposed is sent — never the created one again.
    expect(tick(row(13))!.checked).toBeTrue();
    await click('mr-create');
    expect(dialog('Create action items').message()).toContain('Create one action item');
    dialog('Create action items').confirmed.emit(true);
    await settle();
    const second = http.expectOne(meetingUrl('/convert'));
    expect(second.request.body).toEqual({ actionIds: [row(13)] });
    second.flush(F.convertRest);
    await settle();
    expect(text(rowEl(row(13)))).toContain('Created ACT-004');
    expect(byId(`mr-reason-${row(13)}`)).toBeNull();
  });

  it('a row fixed and saved after a refusal drops the old reason and is created on the next press', async () => {
    await open();
    await setTicks([row(5), row(13)]);
    await click('mr-create');
    dialog('Create action items').confirmed.emit(true);
    await settle();
    http.expectOne(meetingUrl('/convert')).flush(F.convertPartial);
    await settle();
    await click(`mr-edit-${row(13)}`);
    await type(`mr-title-${row(13)}`, 'Order the pilot laptops');
    await click(`mr-save-${row(13)}`);
    http.expectOne(meetingUrl(`/actions/${row(13)}`)).flush(F.rowFixed);
    await settle();
    expect(byId(`mr-reason-${row(13)}`)).toBeNull();
    expect(tick(row(13))!.checked).toBeTrue();
    expect(text(byId('mr-create'))).toBe(`Create ${page.toCreate().length} action item${page.toCreate().length === 1 ? '' : 's'}`);
    expect(page.toCreate().map(a => a.id)).toContain(row(13));
    expect(page.toCreate().map(a => a.id)).not.toContain(row(5));
  });

  it('shows the stored reason of a row refused earlier, once, when the page is opened again', async () => {
    await open({ review: { success: true, data: F.convertPartial.data!.review } });
    expect(text(byId(`mr-reason-${row(13)}`))).toBe('Not created: One or more validation errors occurred.');
  });

  it('shows a refused request beside Create — the meeting\'s date, a missing permission — and never toasts', async () => {
    await open();
    await setTicks([row(5)]);
    await click('mr-create');
    dialog('Create action items').confirmed.emit(true);
    await settle();
    http.expectOne(meetingUrl('/convert')).flush(F.convertNoDateRow, { status: 400, statusText: 'Bad Request' });
    await settle();
    await afterToastTask();
    expect(text(byId('mr-convert-error'))).toBe("Set the meeting's date first: it becomes the action items' source date.");
    expect(document.activeElement).toBe(byId('mr-convert-error'));

    await click('mr-create');
    dialog('Create action items').confirmed.emit(true);
    await settle();
    http.expectOne(meetingUrl('/convert')).flush(F.convertNoCreate, { status: 403, statusText: 'Forbidden' });
    await settle();
    await afterToastTask();
    expect(text(byId('mr-convert-error'))).toBe('You do not have permission to create action items.');
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('disables Create with the server\'s sentence while the meeting has no date', async () => {
    await open({ meetingId: F.ids.noDate, detail: F.detailNoDate, review: F.reviewNoDate });
    expect(byId<HTMLButtonElement>('mr-create')!.disabled).toBeTrue();
    expect(text(byId('mr-create-why'))).toBe("Set the meeting's date first: it becomes the action items' source date.");
    expect(byId('mr-create')!.getAttribute('aria-describedby')).toBe('mr-create-why');
  });

  it('offers no ticking or Create without canConvert (no ActionItems.Create on the server), but keeps editing', async () => {
    await open({ project: F.projectAdditional, review: F.reviewNoCreate });
    expect(el.querySelectorAll('input[type="checkbox"]').length).toBe(0);
    expect(byId('mr-create')).toBeNull();
    expect(byId(`mr-edit-${row(5)}`)).not.toBeNull();
    expect(byId('mr-finish')).not.toBeNull();
    // The rows the server starts ticked would be sent by nothing: the tick rule itself follows canConvert.
    expect(page.toCreate()).toEqual([]);
    page.tickAllReady();
    expect(page.toCreate()).toEqual([]);
  });

  it('offers no ticking without the ActionItems.Create permission even when the server allows it', async () => {
    granted.delete('ActionItems.Create');
    await open();
    expect(el.querySelectorAll('input[type="checkbox"]').length).toBe(0);
    expect(byId('mr-create')).toBeNull();
    expect(page.toCreate()).toEqual([]);
    page.tickAllReady();
    expect(page.toCreate()).toEqual([]);
  });

  it('"Tick all" ticks only proposed rows: a created or a skipped row is never ticked or sent', async () => {
    await open({ review: F.rowFixed });
    await click('mr-tick-all');
    const ready = [1, 8, 9, 10, 12, 13].map(row);
    expect(text(byId('mr-create'))).toBe('Create 6 action items');
    await click('mr-create');
    dialog('Create action items').confirmed.emit(true);
    await settle();
    const post = http.expectOne(meetingUrl('/convert'));
    expect([...(post.request.body as { actionIds: string[] }).actionIds].sort()).toEqual([...ready].sort());
    post.flush(F.convertRest);
    await settle();
  });

  it('a closed project: the reason, no edit, no tick', async () => {
    await open({ project: F.projectClosed, meetingId: F.ids.closedMeeting, detail: F.detailClosed, review: F.reviewClosed });
    expect(text(el)).toContain('This project is completed: its milestones and action items cannot be added, changed or removed.');
    expect(el.querySelectorAll('input[type="checkbox"], [id^="mr-edit-"]').length).toBe(0);
  });

  // ── Meeting fields, finish, re-open ─────────────────────────────────────────────────────────

  it('saves the meeting\'s fields; a refusal stays in the form, no toast', async () => {
    await open();
    await click('mr-edit-meeting');
    expect(document.activeElement).toBe(byId('mr-m-title'));
    await type('mr-m-title', '');
    await click('mr-m-save');
    const put = http.expectOne(meetingUrl());
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({ title: '', meetingNumber: '12/2026', meetingDate: '2026-12-01' });
    put.flush(F.meetingNoTitle, { status: 400, statusText: 'Bad Request' });
    await settle();
    await afterToastTask();
    expect(text(byId('mr-meeting-error'))).toBe('Give the meeting a title.');
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('finishes the review only after the confirm dialog, then offers Re-open', async () => {
    await open();
    await click('mr-finish');
    expect(posts('/complete').length).toBe(0);
    expect(dialog('Finish the review').message()).toContain('The 13 proposed actions left are marked skipped.');
    dialog('Finish the review').confirmed.emit(true);
    await settle();
    http.expectOne(meetingUrl('/complete')).flush(F.completed);
    await settle();
    expect(text(el)).toContain('The review of this meeting is finished.');
    expect(byId('mr-create')).toBeNull();
    await click('mr-reopen');
    http.expectOne(meetingUrl('/reopen')).flush(F.reopened);
    await settle();
    expect(byId('mr-finish')).not.toBeNull();
  });

  // ── Leaving with unsaved changes ────────────────────────────────────────────────────────────

  it('asks before leaving with unsaved changes: Stay keeps the page, Leave goes', async () => {
    await open();
    await click(`mr-edit-${row(5)}`);
    await type(`mr-title-${row(5)}`, 'Changed');
    const router = TestBed.inject(Router);
    // While a navigation waits on the guard the page is not stable: wait a task, not for stability.
    const first = router.navigateByUrl('/elsewhere');
    await aTask();
    expect(dialog('Unsaved changes').opened).toBe(1);
    dialog('Unsaved changes').confirmed.emit(false);
    expect(await first).toBeFalse();
    expect(router.url).toBe(`/projects/${P()}/meetings/${M()}`);
    const second = router.navigateByUrl('/elsewhere');
    await aTask();
    expect(dialog('Unsaved changes').opened).toBe(2);
    dialog('Unsaved changes').confirmed.emit(true);
    // Leave goes only once the dialog has closed: the page (and the dialog) must outlive its fade-out
    await aTask();
    expect(router.url).toBe(`/projects/${P()}/meetings/${M()}`);
    dialog('Unsaved changes').modalEl.nativeElement.dispatchEvent(new Event('hidden.bs.modal'));
    expect(await second).toBeTrue();
    expect(router.url).toBe('/elsewhere');
  });

  it('leaves without asking when nothing is unsaved', async () => {
    await open();
    await click(`mr-edit-${row(5)}`);   // an editor open without changes asks nothing
    expect(await TestBed.inject(Router).navigateByUrl('/elsewhere')).toBeTrue();
    expect(dialog('Unsaved changes')).toBeUndefined();
  });

  it('Escape on the leave question (no answer) stays', async () => {
    await open();
    await click(`mr-edit-${row(5)}`);
    await type(`mr-title-${row(5)}`, 'Changed');
    const nav = TestBed.inject(Router).navigateByUrl('/elsewhere');
    await aTask();
    expect(dialog('Unsaved changes').opened).toBe(1);
    dialog('Unsaved changes').modalEl.nativeElement.dispatchEvent(new Event('hidden.bs.modal'));
    expect(await nav).toBeFalse();
  });

  // ── A long meeting ──────────────────────────────────────────────────────────────────────────

  it('stays usable with 150 rows: compact rows, no editor parts until one is opened, tick all, one Create', async () => {
    const big: MeetingReview = JSON.parse(JSON.stringify(F.review.data));
    const ready = big.actions.find(a => a.id === row(5))!;
    big.actions = Array.from({ length: 150 }, (_, i): MeetingReviewAction => ({
      ...JSON.parse(JSON.stringify(ready)),
      id: `00000000-0000-4000-8000-${String(i + 1).padStart(12, '0')}`,
      sortOrder: i + 1, extractedNumber: String(i + 1), title: `Follow-up ${i + 1}`,
    }));
    big.proposedCount = 150;
    await open({ review: { success: true, data: big } });
    expect(el.querySelectorAll('.mr-rows > .mr-row').length).toBe(150);
    expect(el.querySelectorAll('app-person-picker, input[type="date"]:not(#mr-m-date), textarea').length).toBe(0);
    expect(el.querySelectorAll('input[type="checkbox"]').length).toBe(150);
    await click('mr-tick-all');
    expect(text(byId('mr-create'))).toBe('Create 150 action items');
    await click('mr-create');
    dialog('Create action items').confirmed.emit(true);
    await settle();
    const post = http.expectOne(meetingUrl('/convert'));
    expect((post.request.body as { actionIds: string[] }).actionIds.length).toBe(150);
    post.flush({ success: true, data: { results: [], created: 0, refused: 0, review: big } });
    await settle();
  });

  it('filters the list without changing what is ticked', async () => {
    await open();
    const ticked = page.toCreate().map(a => a.id);
    await type('mr-filter', 'attention', 'change');
    const shown = Array.from(el.querySelectorAll('.mr-rows > .mr-row')).map(r => r.id.replace('mr-row-', ''));
    expect(shown).toContain(row(1));
    expect(shown).not.toContain(row(5));
    expect(page.toCreate().map(a => a.id)).toEqual(ticked);
  });
});
