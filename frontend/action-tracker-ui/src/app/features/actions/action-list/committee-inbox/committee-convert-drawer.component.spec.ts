import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpRequest } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';

import { environment } from '../../../../../environments/environment';
import { errorInterceptor } from '../../../../core/interceptors/error.interceptor';
import { AuthService } from '../../../../core/services/auth.service';
import { ToastService } from '../../../../core/services/toast.service';
import { CommitteeInboxConvertResult, CommitteeInboxItem } from '../../../../models/committee-inbox.model';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { TagInputComponent } from '../../../../shared/components/tag-input/tag-input.component';
import { cm2 } from '../../../../shared/testing/cm2-fixtures';
import { CommitteeConvertDrawerComponent, CommitteeRowGone } from './committee-convert-drawer.component';

@Component({
  standalone: true,
  imports: [CommitteeConvertDrawerComponent],
  template: `<app-committee-convert-drawer [item]="item()" (closed)="closed = closed + 1"
               (converted)="converted.push($event)" (gone)="gone.push($event)" />`,
})
class HostComponent {
  readonly item = signal<CommitteeInboxItem>(cm2().pageThree.data.items[0]);
  closed = 0;
  converted: CommitteeInboxConvertResult[] = [];
  gone: CommitteeRowGone[] = [];
}

describe('CommitteeConvertDrawerComponent (WO-2026-15 CM-2) — Create action from a committee action', () => {
  const API = environment.apiBaseUrl;
  const BASE = `${API}/committee-inbox`;
  let f: ComponentFixture<HostComponent>;
  let host: HTMLElement;
  let http: HttpTestingController;
  let toast: jasmine.SpyObj<ToastService>;
  let asked: HttpRequest<unknown>[];

  beforeEach(() => {
    asked = [];
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error', 'warning', 'info']);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor, (req, next) => { asked.push(req); return next(req); }])),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: ToastService, useValue: toast },
        { provide: AuthService, useValue: { currentUser$: of(cm2().me) } },
        { provide: PermissionStateService, useValue: { permissions$: new BehaviorSubject<unknown[]>([]), hasPermission: () => true } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    f?.destroy();
    http.match(() => true);   // calendars and tag suggestions left unanswered
    http.verify();
  });

  /** Opens the drawer for a row and answers its two place lists. */
  async function open(row = 0, places: { workspaces?: object; projects?: object } = {}): Promise<void> {
    f = TestBed.createComponent(HostComponent);
    f.componentInstance.item.set(cm2().pageThree.data.items[row]);
    f.detectChanges();
    host = f.nativeElement;
    http.expectOne(`${BASE}/targets/workspaces`).flush(places.workspaces ?? cm2().workspaceTargets);
    http.expectOne(r => r.url === `${BASE}/targets/projects`).flush(places.projects ?? cm2().projectTargets);
    await settle();
  }
  const settle = async () => { f.detectChanges(); await f.whenStable(); f.detectChanges(); };
  const q = <T extends Element = HTMLElement>(sel: string) => host.querySelector(sel) as T | null;
  const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? null;
  const value = (sel: string) => q<HTMLInputElement>(sel)!.value;
  function set(sel: string, v: string): void {
    const el = q<HTMLInputElement | HTMLSelectElement>(sel)!;
    el.value = v;
    el.dispatchEvent(new Event(el.tagName === 'SELECT' ? 'change' : 'input'));
    f.detectChanges();
  }
  function chooseWorkspace(id = cm2().ids.ws1): void {
    set('#cm-convert-workspace', id);
    const pool = http.expectOne(r => r.url === `${BASE}/targets/assignees`);
    expect(pool.request.params.get('workspaceId')).toBe(id);
    pool.flush(cm2().assigneesWorkspace);
    f.detectChanges();
  }
  const save = async () => { q<HTMLButtonElement>('#cm-convert-save')!.click(); await settle(); };
  const drawer = () => f.debugElement.query(By.directive(CommitteeConvertDrawerComponent));
  const notCalendar = (r: HttpRequest<unknown>) => !r.url.endsWith('/calendar') && !r.url.endsWith('/tags');

  it('starts from the row: title, description, priority (theirs when it is ours), planned end, and what it came from', async () => {
    await open(0);
    expect(value('#cm-convert-title')).toBe('Review the data-centre move plan <b>by phase</b>');
    expect(value('#cm-convert-description')).toBe(cm2().pageThree.data.items[0].suggestedDescription);
    expect(q<HTMLSelectElement>('#cm-convert-priority')!.selectedOptions[0].textContent!.trim()).toBe('High');
    expect(value('#cm-convert-end')).toBe('2026-12-17');
    expect(value('#cm-convert-start')).toBe('');
    expect(text(q('.cm-from__committee'))).toBe('IT Steering Committee (ITC)');
    expect(text(q('.cm-from__meta'))).toBe('Meeting 12 · Dec 8, 2026 · Action 3');
    expect(q('.cm-from b, .cm-from script')).toBeNull();
    expect(q('#cm-convert-title')!.getAttribute('dir')).toBe('auto');
    expect(q('#cm-convert-description')!.getAttribute('dir')).toBe('auto');
  });

  it('their priority word that is not ours: Medium, with their word shown as text', async () => {
    await open(1);
    expect(q<HTMLSelectElement>('#cm-convert-priority')!.selectedOptions[0].textContent!.trim()).toBe('Medium');
    expect(text(q('#cm-convert-their-priority'))).toBe('The committee\'s priority: عاجل');
    expect(q('#cm-convert-their-priority span')!.getAttribute('dir')).toBe('auto');
    expect(value('#cm-convert-end')).withContext('no due date').toBe('');
  });

  it('a text longer than a description: the cut description and the note', async () => {
    await open(2);
    expect(value('#cm-convert-description').length).toBe(cm2().limits.descriptionMax);
    expect(text(q('#cm-convert-description-count'))).toBe(
      '5,000 / 5,000 characters. The committee\'s text is longer; the rest stays in the committees system.');
    expect(q<HTMLInputElement>('#cm-convert-title')!.maxLength).toBe(cm2().limits.titleMax);
    expect(q<HTMLTextAreaElement>('#cm-convert-description')!.maxLength).toBe(cm2().limits.descriptionMax);
  });

  it('asks for places only on the inbox\'s own target routes — never the workspace or project lists', async () => {
    await open(0);
    chooseWorkspace();
    q<HTMLInputElement>('#cm-convert-kind-project')!.click();
    await settle();
    q<HTMLButtonElement>('#cm-convert-project-list .cm-option')!.click();
    http.expectOne(`${BASE}/targets/projects/${cm2().ids.p1}/milestones`).flush(cm2().milestones);
    http.expectOne(r => r.url === `${BASE}/targets/assignees` && r.params.get('projectId') === cm2().ids.p1).flush(cm2().assigneesProject);
    await settle();
    const places = asked.filter(notCalendar).map(r => r.url);
    expect(places.every(u => u.startsWith(`${BASE}/targets/`))).withContext(places.join(', ')).toBeTrue();
    expect(asked.some(r => r.url === `${API}/workspaces` || r.url === `${API}/projects`)).toBeFalse();
  });

  it('offers exactly the workspace targets; the only one is chosen for the user', async () => {
    await open(0);
    expect([...q<HTMLSelectElement>('#cm-convert-workspace')!.options].map(o => o.textContent!.trim()))
      .toEqual(['Choose a workspace', 'Digital Services', 'VP Research Office (private)']);
    f.destroy();

    const one = cm2().workspaceTargets;
    one.data = one.data.slice(0, 1);
    await open(0, { workspaces: one });
    expect(value('#cm-convert-workspace')).toBe(cm2().ids.ws1);
    const pool = http.expectOne(r => r.url === `${BASE}/targets/assignees`);
    expect(pool.request.params.get('workspaceId')).toBe(cm2().ids.ws1);
    pool.flush(cm2().assigneesWorkspace);
  });

  it('cannot be saved without a place: nothing is sent and focus goes to the workspace', async () => {
    await open(0);
    await save();
    http.expectNone(`${BASE}/101/convert`);
    expect(text(q('#cm-convert-workspace-error'))).toBe('Choose a workspace.');
    expect(document.activeElement).toBe(q('#cm-convert-workspace'));
  });

  it('"A project" chosen but no project: nothing is sent and focus goes to the project search', async () => {
    await open(0);
    q<HTMLInputElement>('#cm-convert-kind-project')!.click();
    await settle();
    await save();
    http.expectNone(`${BASE}/101/convert`);
    expect(text(q('#cm-convert-project-error'))).toBe('Choose a project.');
    expect(document.activeElement).toBe(q('#cm-convert-project-search'));
  });

  it('cannot be saved for a workspace that is not a target (a value put into the form some other way)', async () => {
    await open(0);
    const comp = drawer().componentInstance as unknown as { form: { controls: { workspaceId: { setValue(v: string): void } } } };
    comp.form.controls.workspaceId.setValue('c1000000-0000-4000-8000-0000000000ff');
    http.match(r => r.url === `${BASE}/targets/assignees`).forEach(r => r.flush(cm2().assigneesWorkspace));
    await save();
    http.expectNone(`${BASE}/101/convert`);
  });

  it('a project reached only through a project role: tags without suggestions, its calendar through the project', async () => {
    await open(0);
    q<HTMLInputElement>('#cm-convert-kind-project')!.click();
    await settle();
    const p2 = [...host.querySelectorAll<HTMLButtonElement>('#cm-convert-project-list .cm-option')][1];
    expect(text(p2.querySelector('.cm-option__title'))).toBe('PRJ-2026-044 Research data platform');
    expect(text(p2.querySelector('.cm-option__meta'))).toBe('Research Office · On Hold');
    p2.click();
    http.expectOne(`${BASE}/targets/projects/${cm2().ids.p2}/milestones`).flush(cm2().milestones);
    http.expectOne(r => r.url === `${BASE}/targets/assignees` && r.params.get('projectId') === cm2().ids.p2).flush(cm2().assigneesProject);
    await settle();
    expect(asked.some(r => r.url === `${API}/projects/${cm2().ids.p2}/calendar`)).toBeTrue();
    expect(asked.some(r => r.url.includes(`/workspaces/${cm2().ids.ws3}`))).toBeFalse();
    expect(f.debugElement.query(By.directive(TagInputComponent)).componentInstance.workspaceId()).toBeNull();
  });

  it('assignees: the caller fixed, others only from the place\'s pool (the caller not offered again)', async () => {
    await open(0);
    chooseWorkspace();
    expect(text(q('#cm-convert-me'))).toBe('Omar Inbox');
    const picker = drawer().componentInstance as unknown as { pool(): { userId: string }[]; excludeMe(): string[] };
    expect(picker.pool().map(p => p.userId)).toEqual(['u-me', 'u-sara', 'u-khalid']);
    expect(picker.excludeMe()).toEqual(['u-me']);
  });

  it('Create action sends the web form\'s fields for the workspace, the caller left to the server', async () => {
    await open(0);
    chooseWorkspace();
    const comp = drawer().componentInstance as unknown as { others: { set(v: unknown[]): void }; tags: { set(v: string[]): void } };
    comp.others.set([{ userId: 'u-sara', fullName: 'Sara Facilities' }]);
    comp.tags.set(['committee']);
    set('#cm-convert-start', '2026-12-14');
    await save();
    const req = http.expectOne(`${BASE}/101/convert`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      workspaceId: cm2().ids.ws1,
      title: 'Review the data-centre move plan <b>by phase</b>',
      description: cm2().pageThree.data.items[0].suggestedDescription,
      startDate: '2026-12-14',
      dueDate: '2026-12-17',
      priority: 3,
      assigneeIds: ['u-sara'],
      tags: ['committee'],
    });
    expect(q<HTMLButtonElement>('#cm-convert-save')!.disabled).withContext('busy').toBeTrue();
    req.flush(cm2().converted, { status: 201, statusText: 'Created' });
    await settle();
    expect(toast.success).toHaveBeenCalledOnceWith('ACT-120 was created from the committee action.');
    expect(f.componentInstance.converted).toEqual([cm2().converted.data]);
  });

  it('for a project: the project and the chosen milestone, never the workspace; dates kept inside the milestone', async () => {
    await open(0);
    q<HTMLInputElement>('#cm-convert-kind-project')!.click();
    await settle();
    q<HTMLButtonElement>('#cm-convert-project-list .cm-option')!.click();
    http.expectOne(`${BASE}/targets/projects/${cm2().ids.p1}/milestones`).flush(cm2().milestones);
    http.expectOne(r => r.url === `${BASE}/targets/assignees`).flush(cm2().assigneesProject);
    await settle();
    expect([...q<HTMLSelectElement>('#cm-convert-milestone')!.options].map(o => o.textContent!.trim()))
      .toEqual(['General', 'Design (MS-002) · In Progress', 'Roll-out (MS-003) · Not Started']);
    set('#cm-convert-milestone', cm2().ids.msDesign);
    expect(text(q('#cm-convert-window'))).toBe('Planned dates between Nov 2, 2026 and Dec 31, 2026 (the milestone\'s planned dates).');
    expect(q('#cm-convert-end')!.getAttribute('max')).toBe('2026-12-31');
    await save();
    const body = http.expectOne(`${BASE}/101/convert`).request.body as Record<string, unknown>;
    expect(body['projectId']).toBe(cm2().ids.p1);
    expect(body['milestoneId']).toBe(cm2().ids.msDesign);
    expect('workspaceId' in body).toBeFalse();
  });

  it('nowhere to create: says so and cannot be saved', async () => {
    await open(0, { workspaces: cm2().workspaceTargetsNone, projects: cm2().projectTargetsNone });
    expect(text(q('#cm-convert-no-place'))).toContain('There is no workspace or project where you can create an action item and be its assignee.');
    expect(q<HTMLButtonElement>('#cm-convert-save')!.disabled).toBeTrue();
  });

  it('only projects: the project choice is preselected and the workspace one is off', async () => {
    await open(0, { workspaces: cm2().workspaceTargetsNone });
    expect(q<HTMLInputElement>('#cm-convert-kind-project')!.checked).toBeTrue();
    expect(q<HTMLInputElement>('#cm-convert-kind-workspace')!.disabled).toBeTrue();
  });

  it('refuses an empty title and a planned end before the planned start before asking the server', async () => {
    await open(0);
    chooseWorkspace();
    set('#cm-convert-title', '   ');
    await save();
    expect(text(q('#cm-convert-title-error'))).toBe('Enter a title.');
    expect(document.activeElement).toBe(q('#cm-convert-title'));
    set('#cm-convert-title', 'A title');
    set('#cm-convert-start', '2026-12-18');
    await save();
    expect(text(q('#cm-convert-end-error'))).toBe('Planned end must be the same as or after planned start.');
    set('#cm-convert-end', '');
    await save();
    expect(text(q('#cm-convert-end-error'))).toBe('Choose the planned end.');
    http.expectNone(`${BASE}/101/convert`);
  });

  it('checks the planned dates against the place\'s working calendar before asking the server', async () => {
    await open(2);   // the row's planned end is Saturday 12 Dec
    chooseWorkspace();
    http.expectOne(`${API}/workspaces/${cm2().ids.ws1}/calendar`).flush(cm2().calendar);
    await settle();
    // Every hint (the first one is the empty start's).
    const hints = [...host.querySelectorAll('app-working-day-hint')].map(h => text(h)).join(' | ');
    expect(hints).toContain('Saturday 12 Dec 2026 is not a working day in KU Standard.');
    await save();
    http.expectNone(`${BASE}/103/convert`);
    expect(text(q('#cm-convert-error'))).toContain('Planned end');
    expect(document.activeElement).toBe(q('#cm-convert-end'));
    set('#cm-convert-end', '2026-12-14');
    set('#cm-convert-start', '2026-12-02');   // National Day
    await save();
    http.expectNone(`${BASE}/103/convert`);
    expect(document.activeElement).toBe(q('#cm-convert-start'));
    set('#cm-convert-start', '');
    await save();
    http.expectOne(`${BASE}/103/convert`).flush(cm2().converted, { status: 201, statusText: 'Created' });
  });

  it('refuses tags the tag rules refuse, before asking the server', async () => {
    await open(0);
    chooseWorkspace();
    (drawer().componentInstance as unknown as { tags: { set(v: string[]): void } }).tags.set(['budget, IT']);
    f.detectChanges();
    await save();
    http.expectNone(`${BASE}/101/convert`);
    expect(text(q('#cm-convert-error'))).toBe('Tag "budget, IT" cannot contain a comma.');
  });

  it('the source is the committee action\'s, read-only: Meeting, its reference and the meeting day', async () => {
    await open(0);
    const fields = q<HTMLFieldSetElement>('app-action-source-fields fieldset')!;
    expect(fields.disabled).toBeTrue();
    expect(q<HTMLSelectElement>('#cm-convert-source-type')!.selectedOptions[0].textContent!.trim()).toBe('Meeting');
    expect(value('#cm-convert-source-reference')).toBe('ITC, Meeting 12, Action 3');
    expect(value('#cm-convert-source-date')).toBe('2026-12-08');
  });

  it('a refusal of the create (a non-working day) is shown here; the row stays', async () => {
    await open(0);
    chooseWorkspace();
    await save();
    http.expectOne(`${BASE}/101/convert`).flush(cm2().nonWorkingDay, { status: 400, statusText: 'Bad Request' });
    await new Promise(r => setTimeout(r));
    await settle();
    expect(text(q('#cm-convert-error'))).toBe(cm2().nonWorkingDay.message);
    expect(document.activeElement).toBe(q('#cm-convert-error'));
    http.expectNone(r => r.url === BASE);   // no look-up for a 400
    expect(f.componentInstance.gone).toEqual([]);
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('a 409 while the row is still open (a closed project): the reason here, the row stays', async () => {
    await open(0);
    chooseWorkspace();
    await save();
    http.expectOne(`${BASE}/101/convert`).flush(cm2().closedProject, { status: 409, statusText: 'Conflict' });
    http.expectOne(r => r.url === BASE).flush(cm2().pageMaxAll);   // 101 is still there
    await new Promise(r => setTimeout(r));
    await settle();
    expect(text(q('#cm-convert-error'))).toBe(cm2().closedProject.message);
    expect(f.componentInstance.gone).toEqual([]);
    expect(q<HTMLButtonElement>('#cm-convert-save')!.disabled).toBeFalse();
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('a 404 for a place that is not a target any more: the reason here, the row stays', async () => {
    await open(0);
    chooseWorkspace();
    await save();
    http.expectOne(`${BASE}/101/convert`).flush(cm2().notAWorkspaceTarget, { status: 404, statusText: 'Not Found' });
    http.expectOne(r => r.url === BASE).flush(cm2().pageMaxAll);
    await settle();
    expect(text(q('#cm-convert-error'))).toBe(cm2().notAWorkspaceTarget.message);
    expect(f.componentInstance.gone).toEqual([]);
  });

  it('a 409 "already converted" (the row is gone): the drawer hands the row back to leave the list, with the reason', async () => {
    await open(0);
    chooseWorkspace();
    await save();
    http.expectOne(`${BASE}/101/convert`).flush(cm2().alreadyConverted, { status: 409, statusText: 'Conflict' });
    const page = cm2().pageMaxAll;
    page.data.items = page.data.items.filter(i => i.inboxId !== 101);
    page.data.totalCount = 22;
    http.expectOne(r => r.url === BASE).flush(page);
    await new Promise(r => setTimeout(r));
    await settle();
    expect(f.componentInstance.gone).toEqual([{ inboxId: 101, message: cm2().alreadyConverted.message, totalCount: 22 }]);
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('Esc and Cancel close it; not while saving', async () => {
    await open(0);
    chooseWorkspace();
    await save();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    q<HTMLButtonElement>('#cm-convert-cancel')!.click();
    expect(f.componentInstance.closed).withContext('while saving').toBe(0);
    http.expectOne(`${BASE}/101/convert`).flush(cm2().nonWorkingDay, { status: 400, statusText: 'Bad Request' });
    await settle();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    expect(f.componentInstance.closed).toBe(1);
    q<HTMLButtonElement>('#cm-convert-cancel')!.click();
    expect(f.componentInstance.closed).toBe(2);
  });

  it('is a modal dialog named by its heading, which takes focus when it opens', async () => {
    await open(0);
    const dialog = q('.cm-drawer')!;
    expect(dialog.getAttribute('role')).toBe('dialog');
    expect(dialog.getAttribute('aria-modal')).toBe('true');
    expect(dialog.getAttribute('aria-labelledby')).toBe('cm-convert-heading');
    expect(document.activeElement).toBe(q('#cm-convert-heading'));
    expect(dialog.classList.contains('show')).toBeTrue();
  });
});
