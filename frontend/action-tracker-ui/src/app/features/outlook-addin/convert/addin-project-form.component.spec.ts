import { HttpRequest, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { ProjectPeopleValue } from '../../../models/project-people.model';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { f6 } from '../../../shared/testing/f6-fixtures';
import { emptyPeopleValue } from '../../../shared/utils/project-people.util';
import { OutlookEmail } from '../models/outlook-mail.models';
import { AddinFormState } from '../services/addin-form-state.service';
import { AddinSessionService } from '../services/addin-session.service';
import { FakeOutlookMailService } from '../services/fake-outlook-mail.service';
import { OutlookMailService } from '../services/outlook-mail.service';
import { FakeBackend, forgetRememberedWorkspaces, ok, route } from '../testing/o5-backend';
import { o3 } from '../testing/o3-fixtures';
import { o4 } from '../testing/o4-fixtures';
import { o5 } from '../testing/o5-fixtures';
import { ConvertResultView } from './addin-convert-runner';
import { AddinProjectFormComponent } from './addin-project-form.component';
import { PROJECT_FILES_SENTENCE } from './convert-email';

const DS = o5().workspacesProject.data[0].workspaceId;
const LIB = o5().workspacesProject.data[1].workspaceId;
const OBJECTIVE = o5().objectives.data[0];
const BASE = o3().contextAll.data.webAppBaseUrl;
const SPONSOR = o5().peopleLookup.data[0];

const LINKS = route('POST', '/outlook-addin/links');
const CONVERT = route('POST', '/outlook-addin/projects');
const PMS = route('GET', /\/workspaces\/[^/]+\/project-managers$/);

async function setup() {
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
    .on(route('GET', '/outlook-addin/targets/workspaces'), { body: o5().workspacesProject })
    .on(PMS, { body: o5().projectManagers })
    .on(route('GET', /\/workspaces\/[^/]+\/calendar$/), { body: o5().calendar })
    .on(route('GET', /\/workspaces\/[^/]+\/project-classifications$/), { body: o5().classifications })
    .on(route('GET', '/projects/org-unit-options'), { body: ok(f6().orgUnits) })
    .on(route('GET', '/projects/strategic-objectives-for-workspace/'), { body: o5().objectives })
    .on(route('GET', '/projects/people-lookup'), { body: o5().peopleLookup })
    .on(LINKS, { body: o4().linksNone })
    .on(CONVERT, { body: o5().projectCreated });

  const f = TestBed.createComponent(AddinProjectFormComponent);
  f.componentRef.setInput('email', email);
  const created: ConvertResultView[] = [];
  f.componentInstance.created.subscribe(v => created.push(v));
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  await backend.run(f);
  return { f, forms, backend, created, email };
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
function sponsor(f: ComponentFixture<AddinProjectFormComponent>, people: ProjectPeopleValue): void {
  (f.componentInstance as unknown as { setPeople(v: ProjectPeopleValue): void }).setPeople(people);
  f.detectChanges();
}
const withSponsor = () => emptyPeopleValue([{ userId: SPONSOR.id, fullName: SPONSOR.displayName, email: SPONSOR.email }]);
async function create(f: ComponentFixture<unknown>, backend: FakeBackend): Promise<void> {
  q(f, '#addin-create')!.click();
  await backend.run(f);
}
const payloadOf = (req: HttpRequest<unknown>) => JSON.parse((req.body as FormData).get('payload') as string);

/** Digital Services, the user as lead, 4 Jan – 30 Jun 2027, one sponsor. */
async function ready() {
  const s = await setup();
  choose(s.f, '#addin-pr-workspace', DS);
  await s.backend.run(s.f);
  setValue(s.f, '#addin-pr-start', '2027-01-04');
  setValue(s.f, '#addin-pr-end', '2027-06-30');
  sponsor(s.f, withSponsor());
  return s;
}

describe('AddinProjectFormComponent — Create project (WO-2026-13 O-5)', () => {
  beforeEach(forgetRememberedWorkspaces);
  afterEach(forgetRememberedWorkspaces);
  afterEach(() => {
    document.querySelectorAll('app-addin-project-form, .modal, .modal-backdrop').forEach(e => e.remove());
    document.body.classList.remove('modal-open');
  });

  it('opens: a Draft; name and description from the e-mail; the files listed with AM-3\'s sentence, nothing to tick', async () => {
    const { f, backend, email, forms } = await setup();
    expect(text(q(f, '#addin-pr-draft'))).toBe('The project is created as a Draft. Submit it for approval from KUmmand Center.');
    expect(q<HTMLInputElement>(f, '#addin-convert-first')!.value).toBe('Library wing refit — revised floor plan <phase 2>');
    expect(q<HTMLTextAreaElement>(f, '#addin-pr-description')!.value).toBe(email.bodyText!);
    expect(text(q(f, '#addin-pr-files-sentence'))).toBe(PROJECT_FILES_SENTENCE);
    expect(all(f, '#addin-pr-files-list li').length).toBe(5);
    expect(all(f, '#addin-pr-files input').length).toBe(0);
    expect(backend.sent(route('GET', '/outlook-addin/targets/workspaces'))[0].params.get('for')).toBe('project');
    expect(q<HTMLSelectElement>(f, '#addin-pr-workspace')!.value).toBe('');
    expect(text(q(f, '#addin-pr-type-hint'))).toBe('Choose the workspace first.');
    expect(forms.dirty()).toBeFalse();
  });

  it('a workspace: its Project Managers list, the user preselected as lead; Strategic only where it can be', async () => {
    const { f, backend, forms } = await setup();
    choose(f, '#addin-pr-workspace', DS);
    await backend.run(f);
    expect(backend.sent(PMS)[0].url).toContain(`/workspaces/${DS}/project-managers`);
    expect(all(f, '#addin-pr-lead option').map(text)).toEqual(['Choose the lead project manager', 'Omar Planning', 'Mariam Pane']);
    expect(q<HTMLSelectElement>(f, '#addin-pr-lead')!.value).toBe('u-pane');
    expect(q<HTMLInputElement>(f, '#addin-pr-type-strategic')!.disabled).toBeFalse();
    expect(forms.dirty()).withContext('the workspace was chosen by the user').toBeTrue();

    choose(f, '#addin-pr-workspace', LIB);
    await backend.run(f);
    expect(q<HTMLInputElement>(f, '#addin-pr-type-strategic')!.disabled).toBeTrue();
    expect(text(q(f, '#addin-pr-type-hint'))).toBe('Strategic needs a strategic plan with objectives linked to this workspace.');
  });

  it('the remembered workspace is preselected, with the lead — not a change', async () => {
    localStorage.setItem('ku-addin-workspace:project:u-pane', DS);
    const { f, forms } = await setup();
    expect(q<HTMLSelectElement>(f, '#addin-pr-workspace')!.value).toBe(DS);
    expect(q<HTMLSelectElement>(f, '#addin-pr-lead')!.value).toBe('u-pane');
    expect(forms.dirty()).toBeFalse();
  });

  it('the list cannot be read (a workspace seen only through it): the user, who is on it, is the lead, with a note', async () => {
    const { f, backend } = await setup();
    backend.on(PMS, { status: 404, body: null });
    choose(f, '#addin-pr-workspace', LIB);
    await backend.run(f);
    expect(all(f, '#addin-pr-lead option').map(text)).toEqual(['Choose the lead project manager', 'Mariam Pane']);
    expect(q<HTMLSelectElement>(f, '#addin-pr-lead')!.value).toBe('u-pane');
    expect(text(q(f, '#addin-pr-lead-hint'))).toBe("The workspace's Project Managers list could not be loaded; you are on it, so you can be the lead.");
  });

  it('not on the list: no lead is preselected', async () => {
    const { f, backend } = await setup();
    backend.on(PMS, { body: o5().projectManagersWithoutMe });
    choose(f, '#addin-pr-workspace', DS);
    await backend.run(f);
    expect(q<HTMLSelectElement>(f, '#addin-pr-lead')!.value).toBe('');
  });

  it('Create checks in the form\'s order, focus on the first problem; nothing is sent', async () => {
    const { f, backend } = await setup();
    await create(f, backend);
    expect(document.activeElement).toBe(q(f, '#addin-pr-workspace'));
    choose(f, '#addin-pr-workspace', DS);
    await backend.run(f);
    setValue(f, '#addin-convert-first', '  ');
    await create(f, backend);
    expect(document.activeElement).toBe(q(f, '#addin-convert-first'));
    expect(text(q(f, '#addin-pr-name-error'))).toBe('Enter a name.');
    setValue(f, '#addin-convert-first', 'Library wing refit');
    choose(f, '#addin-pr-lead', '');
    await create(f, backend);
    expect(document.activeElement).toBe(q(f, '#addin-pr-lead'));
    choose(f, '#addin-pr-lead', 'u-pane');
    await create(f, backend);
    expect(document.activeElement).toBe(q(f, '#addin-pr-start'));
    setValue(f, '#addin-pr-start', '2027-01-04');
    await create(f, backend);
    expect(document.activeElement).toBe(q(f, '#addin-pr-end'));
    setValue(f, '#addin-pr-end', '2026-12-03');
    await create(f, backend);
    expect(text(q(f, '#addin-create-error'))).toContain('not a working day');
    expect(document.activeElement).toBe(q(f, '#addin-pr-end'));
    setValue(f, '#addin-pr-end', '2027-06-30');
    await create(f, backend);
    expect(document.activeElement).toBe(q(f, '#addin-pr-sponsors'));
    expect(text(q(f, 'app-project-people-fields'))).toContain('At least one sponsor is required.');
    expect(backend.sent(LINKS).length + backend.sent(CONVERT).length).toBe(0);
  });

  it('Strategic: the objective is required and sent', async () => {
    const { f, backend } = await ready();
    q<HTMLInputElement>(f, '#addin-pr-type-strategic')!.click();
    await backend.run(f);
    expect(all(f, '#addin-pr-objective option').map(text)).toEqual(['Choose an objective', `${OBJECTIVE.objectiveCode} — ${OBJECTIVE.statement}`]);
    await create(f, backend);
    expect(document.activeElement).toBe(q(f, '#addin-pr-objective'));
    expect(backend.sent(CONVERT).length).toBe(0);
    choose(f, '#addin-pr-objective', OBJECTIVE.id);
    await create(f, backend);
    const body = payloadOf(backend.sent(CONVERT)[0]);
    expect(body.projectType).toBe('strategic');
    expect(body.strategicObjectiveId).toBe(OBJECTIVE.id);
  });

  it('the request: the web create body with the e-mail beside it and no file (AM-3); the workspace is remembered', async () => {
    const { f, backend, created, email, forms } = await ready();
    await create(f, backend);
    const [post] = backend.sent(CONVERT);
    expect(payloadOf(post)).toEqual({
      name: 'Library wing refit — revised floor plan <phase 2>',
      description: email.bodyText,
      workspaceId: DS,
      projectType: 'operational',
      priority: 'medium',
      projectManagerUserId: 'u-pane',
      sponsorUserIds: [SPONSOR.id],
      plannedStartDate: '2027-01-04',
      plannedEndDate: '2027-06-30',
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
    expect((post.body as FormData).getAll('files')).toEqual([]);
    expect(created).toEqual([jasmine.objectContaining({
      type: 'Project', code: 'PRJ-2026-040', statusLabel: 'Draft', files: [],
      url: `${BASE}/projects/${o5().projectCreated.data.project.id}`,
    })]);
    expect(localStorage.getItem('ku-addin-workspace:project:u-pane')).toBe(DS);
    expect(forms.dirty()).toBeFalse();
  });

  it('chosen classification, owning org unit and other people are sent as the web form sends them', async () => {
    const { f, backend } = await ready();
    const unit = f6().orgUnits[1];
    choose(f, '#addin-pr-classification', o5().classifications.data[0].id);
    choose(f, '#addin-pr-owner', unit.id);
    sponsor(f, { ...withSponsor(), viewers: [{ userId: o5().peopleLookup.data[1].id, fullName: o5().peopleLookup.data[1].displayName }] });
    await create(f, backend);
    const body = payloadOf(backend.sent(CONVERT)[0]);
    expect(body.internalClassificationId).toBe(o5().classifications.data[0].id);
    expect(body.ownerOrgUnitId).toBe(unit.id);
    expect(body.viewerUserIds).toEqual([o5().peopleLookup.data[1].id]);
    expect(Object.keys(body)).not.toContain('teamMemberUserIds');
  });

  it('Q8: a project made from this e-mail before — asks first', async () => {
    const { f, backend } = await ready();
    backend.on(LINKS, { body: o4().linksSome });
    const dialog = f.debugElement.query(By.directive(ConfirmDialogComponent)).componentInstance as ConfirmDialogComponent;
    spyOn(dialog, 'open');
    await create(f, backend);
    expect(dialog.open).toHaveBeenCalledTimes(1);
    expect(text(document.querySelector('.modal'))).toContain('A project was already created from this e-mail (PRJ-2026-031). Create another?');
    expect(backend.sent(CONVERT).length).toBe(0);
    dialog.confirmed.emit(true);
    await backend.run(f);
    expect(backend.sent(CONVERT).length).toBe(1);
  });

  it('a lost answer: found among the e-mail\'s records', async () => {
    const { f, backend, created } = await ready();
    let calls = 0;
    backend.on(CONVERT, { status: 0, body: null })
      .on(LINKS, () => ({ body: calls++ === 0 ? o4().linksNone : o5().linksAfterProject }));
    await create(f, backend);
    expect(created).toEqual([jasmine.objectContaining({ type: 'Project', code: 'PRJ-2026-040', recovered: true })]);
  });

  it('while it creates: busy for the pane, one request however often Create is pressed', async () => {
    const { f, backend, forms, created } = await ready();
    backend.on(CONVERT, 'hold');
    await create(f, backend);
    expect(forms.busy()).toBeTrue();
    expect(q<HTMLButtonElement>(f, '#addin-create')!.disabled).toBeTrue();
    expect(q(f, '#addin-pr-form')!.getAttribute('aria-busy')).toBe('true');
    (f.componentInstance as unknown as { create(): Promise<void> }).create();
    await backend.run(f);
    expect(backend.sent(CONVERT).length).toBe(1);
    backend.held[0].flush(o5().projectCreated);
    await backend.run(f);
    expect(forms.busy()).toBeFalse();
    expect(created.length).toBe(1);
  });
});
