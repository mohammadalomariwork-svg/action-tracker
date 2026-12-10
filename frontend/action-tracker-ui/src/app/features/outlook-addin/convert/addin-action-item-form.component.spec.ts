import { HttpRequest, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { ActionPriority, ActionStatus } from '../../../core/models/action-item.model';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { ATTACHMENT_EMAIL_CHANGED_MESSAGE, MailAttachmentError, OutlookEmail } from '../models/outlook-mail.models';
import { AddinFormState } from '../services/addin-form-state.service';
import { AddinSessionService } from '../services/addin-session.service';
import { FakeOutlookMailService } from '../services/fake-outlook-mail.service';
import { OutlookMailService } from '../services/outlook-mail.service';
import { FakeBackend, Reply, forgetRememberedWorkspaces, ok, route } from '../testing/o5-backend';
import { o3 } from '../testing/o3-fixtures';
import { o4 } from '../testing/o4-fixtures';
import { o5 } from '../testing/o5-fixtures';
import { ActionItemFormMode, AddinActionItemFormComponent } from './addin-action-item-form.component';
import { ConvertResultView } from './addin-convert-runner';

const DS = o5().workspacesItem.data[0].workspaceId;
const LIB = o5().workspacesItem.data[1].workspaceId;
const [P1, P2] = o5().projectsPage1.data.items;
const DESIGN = o5().milestones.data.milestones.find(m => !m.isGeneral)!;
const BASE = o3().contextAll.data.webAppBaseUrl;
const REMEMBER_KEY = (kind: string) => `ku-addin-workspace:${kind}:u-pane`;

const LINKS = route('POST', '/outlook-addin/links');
const CONVERT = route('POST', '/outlook-addin/action-items');
const ASSIGNEES = route('POST', '/outlook-addin/targets/assignees');

/** O-6-02: the assignee lookup's body — the place and the e-mail's addresses. */
const assigneeBody = (req: HttpRequest<unknown>) => req.body as { workspaceId?: string; projectId?: string; emails?: string[] };

interface Setup {
  mode?: ActionItemFormMode;
  workspaces?: Reply;
}

async function setup(opts: Setup = {}) {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      AddinFormState,
      FakeOutlookMailService,
      { provide: OutlookMailService, useExisting: FakeOutlookMailService },
      { provide: AddinSessionService, useValue: { context: signal(o3().contextAll.data) } },
    ],
  });
  const fake = TestBed.inject(FakeOutlookMailService);
  fake.delayMs = 0;
  const email = ((await fake.read()) as { email: OutlookEmail }).email;
  const forms = TestBed.inject(AddinFormState);
  forms.enter();

  const backend = new FakeBackend(TestBed.inject(HttpTestingController))
    .on(route('GET', '/outlook-addin/targets/workspaces'), opts.workspaces ?? { body: o5().workspacesItem })
    .on(route('GET', '/outlook-addin/targets/projects', ['page', '1']), { body: o5().projectsPage1 })
    .on(route('GET', '/outlook-addin/targets/projects', ['page', '2']), { body: o5().projectsPage2 })
    .on(route('GET', /\/outlook-addin\/targets\/projects\/[^/]+\/milestones$/),
      req => ({ body: req.url.includes(P2.projectId) ? o5().milestonesNoGeneral : o5().milestones }))
    .on(ASSIGNEES, req => ({ body: assigneeBody(req).projectId ? o5().assigneesProject : o5().assignees }))
    .on(route('GET', /\/(workspaces|projects)\/[^/]+\/calendar$/), { body: o5().calendar })
    .on(route('GET', /\/workspaces\/[^/]+\/tags$/), { body: ok([]) })
    .on(LINKS, { body: o4().linksNone })
    .on(CONVERT, { body: o5().itemCreated });

  const f = TestBed.createComponent(AddinActionItemFormComponent);
  f.componentRef.setInput('email', email);
  f.componentRef.setInput('mode', opts.mode ?? 'standalone');
  const created: ConvertResultView[] = [];
  f.componentInstance.created.subscribe(v => created.push(v));
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  await backend.run(f);
  return { f, fake, forms, backend, created, email };
}

const q = <T extends HTMLElement = HTMLElement>(f: ComponentFixture<unknown>, sel: string) =>
  (f.nativeElement as HTMLElement).querySelector(sel) as T | null;
const all = (f: ComponentFixture<unknown>, sel: string) => [...(f.nativeElement as HTMLElement).querySelectorAll(sel)] as HTMLElement[];
const text = (el: Element | null) => (el?.textContent ?? '').replace(/\s+/g, ' ').trim();

function setValue(f: ComponentFixture<unknown>, sel: string, value: string, event = 'input'): void {
  const el = q<HTMLInputElement>(f, sel)!;
  el.value = value;
  el.dispatchEvent(new Event(event));
  f.detectChanges();
}
const choose = (f: ComponentFixture<unknown>, sel: string, value: string) => setValue(f, sel, value, 'change');
function tick(f: ComponentFixture<unknown>, i: number): void {
  const box = q<HTMLInputElement>(f, `#addin-ai-files-${i}`)!;
  box.checked = true;
  box.dispatchEvent(new Event('change'));
  f.detectChanges();
}
function addTag(f: ComponentFixture<unknown>, name: string): void {
  setValue(f, '#addin-ai-tags', name);
  q(f, '#addin-ai-tags')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
  f.detectChanges();
}
const suggestionNames = (f: ComponentFixture<unknown>) => all(f, '#addin-ai-suggestions button').map(text);
function suggest(f: ComponentFixture<unknown>, name: string): void {
  all(f, '#addin-ai-suggestions button').find(b => text(b) === `+ ${name}`)!.click();
  f.detectChanges();
}
async function create(f: ComponentFixture<unknown>, backend: FakeBackend): Promise<void> {
  q(f, '#addin-create')!.click();
  await backend.run(f);
}

const payloadOf = (req: HttpRequest<unknown>) => JSON.parse((req.body as FormData).get('payload') as string);
const filesOf = (req: HttpRequest<unknown>) => (req.body as FormData).getAll('files').map(x => (x as File).name);

/** A filled form ready for Create: Digital Services, planned end 14 Jan 2027, Sara assigned. */
async function ready(opts: Setup = {}) {
  const s = await setup(opts);
  choose(s.f, '#addin-ai-workspace', DS);
  await s.backend.run(s.f);
  setValue(s.f, '#addin-ai-end', '2027-01-14');
  suggest(s.f, 'Sara Facilities');
  return s;
}

describe('AddinActionItemFormComponent — Create action item (WO-2026-13 O-5)', () => {
  beforeEach(forgetRememberedWorkspaces);
  afterEach(forgetRememberedWorkspaces);
  afterEach(() => {
    document.querySelectorAll('app-addin-action-item-form, .modal, .modal-backdrop').forEach(e => e.remove());
    document.body.classList.remove('modal-open');
  });

  it('opens with the subject and the text; of two workspaces none is chosen; before Create only the addresses go out', async () => {
    const { f, backend, forms, email } = await setup();
    expect(q<HTMLInputElement>(f, '#addin-convert-first')!.value).toBe('Library wing refit — revised floor plan <phase 2>');
    expect(q<HTMLTextAreaElement>(f, '#addin-ai-description')!.value).toBe(email.bodyText!);
    expect(q<HTMLSelectElement>(f, '#addin-ai-workspace')!.value).toBe('');
    expect(all(f, '#addin-ai-workspace option').map(text)).toEqual(['Choose a workspace', 'Digital Services', 'Library Office (private)']);
    expect(backend.log.map(r => r.urlWithParams)).toEqual([jasmine.stringMatching(/targets\/workspaces\?for=actionItem$/)]);
    expect(forms.dirty()).toBeFalse();
    expect(text(q(f, '#addin-ai-kept'))).toContain("the e-mail's text is kept with it");

    choose(f, '#addin-ai-workspace', DS);
    await backend.run(f);
    const pool = backend.sent(ASSIGNEES);
    expect(pool.length).toBe(1);
    // O-6-02: a POST — the place and the addresses in the body, nothing in the address.
    expect(pool[0].urlWithParams).toMatch(/\/outlook-addin\/targets\/assignees$/);
    expect(pool[0].params.keys()).toEqual([]);
    expect(assigneeBody(pool[0])).toEqual({
      workspaceId: DS,
      emails: [
        'sara.facilities@ku-sample.invalid', 'mariam.pane@ku-sample.invalid', 'omar.planning@ku-sample.invalid',
        'library.office@ku-sample.invalid',
      ],
    });
    for (const r of backend.log) expect(r.urlWithParams).withContext('no address in any request address').not.toContain('@');
    expect(backend.sent(route('GET', `/workspaces/${DS}/calendar`)).length).toBe(1);
    for (const r of backend.log) {
      const sent = r.urlWithParams + JSON.stringify(r.body ?? '');
      expect(sent).not.toContain('Library wing');
      expect(sent).not.toContain('floor plan');
      expect(sent).not.toContain('sample-standard-0001');
    }
    expect(forms.dirty()).withContext('choosing a workspace is a change').toBeTrue();
  });

  it('preselects the only workspace, or the one used last while it is still offered — not a change', async () => {
    let { f, forms } = await setup({ workspaces: { body: o5().workspacesItemOne } });
    expect(q<HTMLSelectElement>(f, '#addin-ai-workspace')!.value).toBe(DS);
    expect(forms.dirty()).toBeFalse();
    f.destroy();
    TestBed.resetTestingModule();

    localStorage.setItem(REMEMBER_KEY('actionItem'), LIB);
    ({ f, forms } = await setup());
    expect(q<HTMLSelectElement>(f, '#addin-ai-workspace')!.value).toBe(LIB);
    expect(forms.dirty()).toBeFalse();
  });

  it('no workspace to create in: says so', async () => {
    const { f } = await setup({ workspaces: { body: o5().workspacesNone } });
    expect(text(q(f, '#addin-ai-no-workspace'))).toBe('There is no workspace where you can create an action item.');
  });

  it('Q7: the sender and recipients who can be assigned are offered, sender first; nobody is assigned until tapped', async () => {
    const { f, backend } = await setup();
    choose(f, '#addin-ai-workspace', DS);
    await backend.run(f);
    expect(suggestionNames(f)).toEqual(['+ Sara Facilities', '+ Mariam Pane', '+ Omar Planning']);
    expect(q(f, '#addin-ai-suggestions button')!.getAttribute('aria-label')).toBe('Assign Sara Facilities');
    expect(all(f, 'app-person-picker .chip, app-person-picker [class*="chip"]').length).toBe(0);
    suggest(f, 'Sara Facilities');
    expect(suggestionNames(f)).toEqual(['+ Mariam Pane', '+ Omar Planning']);
    expect(text(q(f, 'app-person-picker'))).toContain('Sara Facilities');
  });

  it('Create checks in the form\'s order and puts focus on the first problem; nothing is sent', async () => {
    const { f, backend } = await setup();
    await create(f, backend);
    expect(document.activeElement).toBe(q(f, '#addin-ai-workspace'));
    expect(text(q(f, '#addin-ai-workspace-error'))).toBe('Choose a workspace.');

    choose(f, '#addin-ai-workspace', DS);
    await backend.run(f);
    setValue(f, '#addin-convert-first', '   ');
    await create(f, backend);
    expect(document.activeElement).withContext('a title of spaces is no title').toBe(q(f, '#addin-convert-first'));
    expect(text(q(f, '#addin-ai-title-error'))).toBe('Enter a title.');
    setValue(f, '#addin-convert-first', 'Floor plan');
    setValue(f, '#addin-convert-first', 'x'.repeat(256));
    await create(f, backend);
    expect(text(q(f, '#addin-ai-title-error'))).toBe('At most 255 characters (now 256).');
    setValue(f, '#addin-convert-first', 'Floor plan');

    await create(f, backend);
    expect(document.activeElement).toBe(q(f, '#addin-ai-end'));
    expect(text(q(f, '#addin-ai-end-error'))).toBe('Choose the planned end.');

    setValue(f, '#addin-ai-end', '2026-12-02');
    await create(f, backend);
    expect(text(q(f, '#addin-create-error'))).toContain('Planned end 2026-12-02 (Wednesday) is not a working day');
    expect(document.activeElement).toBe(q(f, '#addin-ai-end'));

    setValue(f, '#addin-ai-end', '2027-01-14');
    await create(f, backend);
    expect(document.activeElement).toBe(q(f, '#addin-ai-assignees'));
    expect(text(q(f, 'app-person-picker'))).toContain('Choose at least one assignee.');

    expect(backend.sent(LINKS).length + backend.sent(CONVERT).length).toBe(0);
  });

  it('the request: the web create body with the e-mail beside it, only the ticked files; the workspace is remembered', async () => {
    const { f, backend, created, forms, email } = await ready();
    addTag(f, 'facilities');
    tick(f, 1);
    tick(f, 0);
    expect(q<HTMLInputElement>(f, '#addin-ai-files-2')!.disabled).withContext('a picture').toBeTrue();
    expect(q<HTMLInputElement>(f, '#addin-ai-files-3')!.disabled).withContext('too large').toBeTrue();
    expect(q<HTMLInputElement>(f, '#addin-ai-files-4')!.disabled).withContext('an attached e-mail').toBeTrue();
    const from = backend.log.length;
    await create(f, backend);

    const [links] = backend.sent(LINKS, from);
    expect(links.body).withContext('O-6: the message id goes in the body').toEqual({ internetMessageId: email.internetMessageId });
    expect(links.urlWithParams).not.toContain('internetMessageId');
    const [post] = backend.sent(CONVERT, from);
    expect(backend.log.indexOf(links)).toBeLessThan(backend.log.indexOf(post));
    expect(payloadOf(post)).toEqual({
      title: 'Library wing refit — revised floor plan <phase 2>',
      description: email.bodyText,
      workspaceId: DS,
      assigneeIds: ['u-sara'],
      priority: ActionPriority.Medium,
      status: ActionStatus.ToDo,
      startDate: null,
      dueDate: '2027-01-14',
      progress: 0,
      tags: ['facilities'],
      email: {
        internetMessageId: email.internetMessageId,
        conversationId: email.conversationId,
        subject: email.subject,
        senderName: 'Sara Facilities',
        senderEmail: 'sara.facilities@ku-sample.invalid',
        receivedAt: email.receivedAt,
        bodyText: email.bodyText,
      },
    });
    expect(filesOf(post)).toEqual(['Floor plan phase 2.pdf', 'Cost sheet.xlsx']);

    expect(created.length).toBe(1);
    expect(created[0]).toEqual(jasmine.objectContaining({
      type: 'ActionItem', code: 'ACT-160', statusLabel: 'To Do', recovered: false,
      url: `${BASE}/actions/${o5().itemCreated.data.actionItem.id}/view`,
    }));
    expect(created[0].files.map(x => [x.name, x.attached])).toEqual([['Floor plan phase 2.pdf', true], ['Cost sheet.xlsx', true]]);
    expect(localStorage.getItem(REMEMBER_KEY('actionItem'))).toBe(DS);
    expect(forms.dirty()).toBeFalse();
    expect(forms.busy()).toBeFalse();
  });

  it('nothing ticked: no file is read or sent', async () => {
    const { f, backend, fake } = await ready();
    spyOn(fake, 'readAttachment').and.callThrough();
    await create(f, backend);
    expect(fake.readAttachment).not.toHaveBeenCalled();
    expect(filesOf(backend.sent(CONVERT)[0])).toEqual([]);
  });

  it('files: one Outlook does not give is named with its reason, the others still go', async () => {
    const { f, backend, fake, created } = await ready();
    const read = fake.readAttachment.bind(fake);
    spyOn(fake, 'readAttachment').and.callFake((e, id) =>
      id === 'att-2' ? Promise.reject(new MailAttachmentError(ATTACHMENT_EMAIL_CHANGED_MESSAGE)) : read(e, id));
    const answer = o5().itemCreated;
    answer.data.files = answer.data.files.slice(0, 1);
    backend.on(CONVERT, { body: answer });
    tick(f, 0);
    tick(f, 1);
    await create(f, backend);
    expect(filesOf(backend.sent(CONVERT)[0])).toEqual(['Floor plan phase 2.pdf']);
    expect(created[0].files).toEqual([
      { name: 'Floor plan phase 2.pdf', size: 2_457_600, attached: true, reason: null },
      { name: 'Cost sheet.xlsx', size: 48_128, attached: false, reason: ATTACHMENT_EMAIL_CHANGED_MESSAGE },
    ]);
  });

  it('files the server could not keep, and cut texts, are reported as the server said', async () => {
    const { f, backend, created } = await ready();
    backend.on(CONVERT, { body: o5().itemPartial });
    tick(f, 0);
    tick(f, 1);
    await create(f, backend);
    expect(created[0].files[1]).toEqual({
      name: 'Cost sheet.xlsx', size: 48_128, attached: false, reason: o5().itemPartial.data.files[1].reason!,
    });
    expect(created[0].descriptionCut).toBeTrue();
    expect(created[0].emailTextCut).toBeTrue();
  });

  it('Q8: made from this e-mail before — asks first; Cancel sends nothing; Create another sends', async () => {
    const { f, backend, created } = await ready();
    backend.on(LINKS, { body: o4().linksSome });
    const dialog = f.debugElement.query(By.directive(ConfirmDialogComponent)).componentInstance as ConfirmDialogComponent;
    spyOn(dialog, 'open');
    await create(f, backend);
    expect(dialog.open).toHaveBeenCalledTimes(1);
    expect(text(document.querySelector('.modal .dialog-title'))).toBe('Already made from this e-mail');
    expect(text(document.querySelector('.modal'))).toContain('An action item was already created from this e-mail (ACT-142). Create another?');
    expect(backend.sent(CONVERT).length).toBe(0);

    dialog.confirmed.emit(false);
    await backend.run(f);
    expect(backend.sent(CONVERT).length).toBe(0);
    expect(document.activeElement).toBe(q(f, '#addin-create'));

    await create(f, backend);
    expect(dialog.open).toHaveBeenCalledTimes(2);
    dialog.confirmed.emit(true);
    await backend.run(f);
    expect(backend.sent(CONVERT).length).toBe(1);
    expect(created.length).toBe(1);
  });

  it('a refusal: the server\'s reason on the form, with focus; the entries stay', async () => {
    const { f, backend, created, forms } = await ready();
    backend.on(CONVERT, { status: 400, body: o5().refusalNonWorking });
    await create(f, backend);
    expect(text(q(f, '#addin-create-error'))).toBe(o5().refusalNonWorking.message!);
    expect(document.activeElement).toBe(q(f, '#addin-create-error'));
    expect(created.length).toBe(0);
    expect(forms.dirty()).toBeTrue();
    expect(forms.busy()).toBeFalse();
    expect(q<HTMLButtonElement>(f, '#addin-create')!.disabled).toBeFalse();
    expect(q<HTMLInputElement>(f, '#addin-ai-end')!.value).toBe('2027-01-14');
  });

  it('a lost answer: the e-mail\'s records say whether it was created', async () => {
    // Created after all: the new record is among the e-mail's records.
    let s = await ready();
    let calls = 0;
    s.backend.on(CONVERT, { status: 0, body: null })
      .on(LINKS, () => ({ body: calls++ === 0 ? o4().linksNone : o5().linksAfterItem }));
    await create(s.f, s.backend);
    expect(s.backend.sent(LINKS).length).toBe(2);
    expect(s.created).toEqual([jasmine.objectContaining({ code: 'ACT-160', recovered: true, files: [] })]);
    s.f.destroy();
    TestBed.resetTestingModule();

    // Not created: nothing new.
    s = await ready();
    s.backend.on(CONVERT, { status: 502, body: null });
    await create(s.f, s.backend);
    expect(s.created.length).toBe(0);
    expect(text(q(s.f, '#addin-create-error'))).toContain('Nothing was created');
    s.f.destroy();
    TestBed.resetTestingModule();

    // Not known: the records cannot be read either.
    s = await ready();
    calls = 0;
    s.backend.on(CONVERT, { status: 0, body: null })
      .on(LINKS, () => (calls++ === 0 ? { body: o4().linksNone } : { status: 0, body: null }));
    await create(s.f, s.backend);
    expect(s.created.length).toBe(0);
    expect(text(q(s.f, '#addin-create-error'))).toContain('Could not tell whether the action item was created');
  });

  it('while it creates: busy for the pane, one request however often Create is pressed', async () => {
    const { f, backend, forms, created } = await ready();
    backend.on(CONVERT, 'hold');
    await create(f, backend);
    expect(forms.busy()).toBeTrue();
    expect(q<HTMLButtonElement>(f, '#addin-create')!.disabled).toBeTrue();
    expect(text(q(f, '#addin-progress'))).toBe('Sending to KUmmand Center…');
    expect(q(f, '#addin-ai-form')!.getAttribute('aria-busy')).toBe('true');
    (f.componentInstance as unknown as { create(): Promise<void> }).create();
    await backend.run(f);
    expect(backend.sent(CONVERT).length).toBe(1);
    backend.held[0].flush(o5().itemCreated);
    await backend.run(f);
    expect(forms.busy()).toBeFalse();
    expect(created.length).toBe(1);
  });
});

describe('AddinActionItemFormComponent — Add action item to a project (WO-2026-13 O-5)', () => {
  beforeEach(forgetRememberedWorkspaces);
  afterEach(forgetRememberedWorkspaces);
  afterEach(() => {
    document.querySelectorAll('app-addin-action-item-form, .modal, .modal-backdrop').forEach(e => e.remove());
    document.body.classList.remove('modal-open');
  });

  const options = (f: ComponentFixture<unknown>) => all(f, '#addin-ai-project-list .addin-option__title').map(text);
  function pick(f: ComponentFixture<unknown>, code: string): void {
    all(f, '#addin-ai-project-list button').find(b => text(b).includes(code))!.click();
    f.detectChanges();
  }

  it('lists the projects the user can add to, page by page; a search asks again', async () => {
    const { f, backend } = await setup({ mode: 'project' });
    const [first] = backend.sent(route('GET', '/outlook-addin/targets/projects'));
    expect(first.params.has('search')).toBeFalse();
    expect(text(q(f, '#addin-ai-project-status'))).toBe('Showing 2 of 3 projects.');
    expect(options(f)).toEqual(['PRJ-2026-021 Campus library refit', 'PRJ-2026-027 Library systems <upgrade>']);
    expect(q(f, '#addin-convert-first')).withContext('the fields come with a project').toBeNull();

    q(f, '#addin-ai-project-more')!.click();
    await backend.run(f);
    expect(options(f).length).toBe(3);
    expect(text(q(f, '#addin-ai-project-status'))).toBe('3 projects.');
    expect(q(f, '#addin-ai-project-more')).toBeNull();

    const from = backend.log.length;
    setValue(f, '#addin-ai-project-search', ' refit ');
    await new Promise(r => setTimeout(r, 350));
    await backend.run(f);
    const [searched] = backend.sent(route('GET', '/outlook-addin/targets/projects'), from);
    expect(searched.params.get('search')).toBe('refit');
    expect(searched.params.get('page')).toBe('1');
  });

  it('Create without a project: focus on the search', async () => {
    const { f, backend } = await setup({ mode: 'project' });
    (f.componentInstance as unknown as { create(): Promise<void> }).create();
    await backend.run(f);
    expect(document.activeElement).toBe(q(f, '#addin-ai-project-search'));
    expect(text(q(f, '#addin-ai-project-error'))).toBe('Choose a project.');
  });

  it('a project: its milestones, General first; the dates limited to the chosen window; the request carries both', async () => {
    const { f, backend, created } = await setup({ mode: 'project' });
    pick(f, P1.projectCode);
    await backend.run(f);
    expect(text(q(f, '#addin-ai-project-chosen'))).toContain(`${P1.projectCode} ${P1.name}`);
    expect(backend.sent(route('GET', `/workspaces/${P1.workspaceId}/calendar`)).length).toBe(1);
    expect(assigneeBody(backend.sent(ASSIGNEES)[0])).toEqual(jasmine.objectContaining({ projectId: P1.projectId }));
    expect(Object.keys(assigneeBody(backend.sent(ASSIGNEES)[0]))).toEqual(['projectId', 'emails']);
    expect(all(f, '#addin-ai-milestone option').map(text)).toEqual(['General', `Design (MS-002) · ${DESIGN.statusLabel}`]);
    expect(text(q(f, '#addin-ai-milestone-hint'))).toBe("Planned dates between 1 Dec 2026 and 30 Jun 2027 (the project's planned dates).");
    expect(q(f, '#addin-ai-start')!.getAttribute('min')).toBe('2026-12-01');
    expect(q(f, '#addin-ai-end')!.getAttribute('max')).toBe('2027-06-30');

    choose(f, '#addin-ai-milestone', DESIGN.milestoneId);
    expect(text(q(f, '#addin-ai-milestone-hint'))).toBe("Planned dates between 4 Jan 2027 and 26 Feb 2027 (the milestone's planned dates).");
    expect(q(f, '#addin-ai-end')!.getAttribute('min')).toBe('2027-01-04');
    expect(q(f, '#addin-ai-end')!.getAttribute('max')).toBe('2027-02-26');

    expect(suggestionNames(f)).withContext('Sara is not in the project pool').toEqual(['+ Mariam Pane', '+ Omar Planning']);
    suggest(f, 'Omar Planning');
    setValue(f, '#addin-ai-end', '2027-01-14');
    expect(text(q(f, '#addin-create'))).toBe('Add action item');
    backend.on(CONVERT, { body: o5().itemInProject });
    await create(f, backend);
    const body = payloadOf(backend.sent(CONVERT)[0]);
    expect(body.projectId).toBe(P1.projectId);
    expect(body.milestoneId).toBe(DESIGN.milestoneId);
    expect(body.workspaceId).toBe(P1.workspaceId);
    expect(body.assigneeIds).toEqual(['u-omar']);
    expect(created[0].code).toBe('ACT-162');
    expect(localStorage.getItem(REMEMBER_KEY('actionItem'))).withContext('a project is not a workspace choice').toBeNull();
  });

  it('General chosen: no milestone is sent (the server places it)', async () => {
    const { f, backend } = await setup({ mode: 'project' });
    pick(f, P1.projectCode);
    await backend.run(f);
    suggest(f, 'Omar Planning');
    setValue(f, '#addin-ai-end', '2027-01-14');
    await create(f, backend);
    expect(Object.keys(payloadOf(backend.sent(CONVERT)[0]))).not.toContain('milestoneId');
  });

  it('a project reached only through a project role: calendar and people through the project, no workspace route', async () => {
    const { f, backend } = await setup({ mode: 'project' });
    pick(f, P2.projectCode);
    await backend.run(f);
    q(f, '#addin-ai-tags')!.dispatchEvent(new Event('focus'));
    await backend.run(f);
    expect(backend.sent(route('GET', `/projects/${P2.projectId}/calendar`)).length).toBe(1);
    expect(assigneeBody(backend.sent(ASSIGNEES)[0]).projectId).toBe(P2.projectId);
    expect(backend.log.filter(r => r.url.includes('/workspaces/')).map(r => r.url)).toEqual([]);
    expect(text(q(f, '#addin-ai-milestone option'))).toBe('General (made when the item is saved)');
  });

  it('Choose another project: back to the list; people chosen for the old project are dropped', async () => {
    const { f, backend } = await setup({ mode: 'project' });
    pick(f, P1.projectCode);
    await backend.run(f);
    suggest(f, 'Omar Planning');
    q(f, '#addin-ai-project-change')!.click();
    await backend.run(f);
    expect(document.activeElement).toBe(q(f, '#addin-ai-project-search'));
    expect(options(f).length).toBe(2);
    pick(f, P2.projectCode);
    await backend.run(f);
    expect(text(q(f, 'app-person-picker'))).not.toContain('Omar Planning');
  });
});
