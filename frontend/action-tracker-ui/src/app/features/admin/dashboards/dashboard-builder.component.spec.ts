import { ComponentFixture, TestBed, fakeAsync, flush, tick } from '@angular/core/testing';

import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { DashboardBuilderComponent, LOCKED } from './dashboard-builder.component';
import { VERSION_CONFLICT } from './dashboard-draft';
import { ALL_DM, ConfirmDialogStub, FakeApi, LOOKUPS, fakeDashboardsApi } from './testing/fake-dashboards-api';
import { DashboardDetail } from '../../../models/dashboard-admin.model';
import { f8 } from '../../../shared/testing/f8-fixtures';

describe('DashboardBuilderComponent (WO-2026-11 D-4)', () => {
  let api: FakeApi;
  let fixture: ComponentFixture<DashboardBuilderComponent>;
  let host: HTMLElement;

  function render(granted: readonly string[], params?: Record<string, string>): void {
    api = fakeDashboardsApi(granted, params);
    TestBed.configureTestingModule({ imports: [DashboardBuilderComponent], providers: api.providers });
    TestBed.overrideComponent(DashboardBuilderComponent, { remove: { imports: [ConfirmDialogComponent] }, add: { imports: [ConfirmDialogStub] } });
    fixture = TestBed.createComponent(DashboardBuilderComponent);
    host = fixture.nativeElement;
    fixture.detectChanges();
    fixture.detectChanges();
  }

  const $ = <T extends HTMLElement = HTMLElement>(s: string) => host.querySelector<T>(s);
  const text = () => host.textContent!.replace(/\s+/g, ' ');
  const saves = () => api.requests.filter(r => r.method !== 'GET' && !r.url.endsWith('/preview'));
  const rename = (name: string) => {
    const input = $<HTMLInputElement>('#db-name')!;
    input.value = name;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  };

  it('a holder of View only sees everything and can change nothing', () => {
    render(['DashboardManagement.View', ...LOOKUPS]);
    expect($('#db-save')).toBeNull();
    expect($<HTMLInputElement>('#db-name')!.disabled).toBeTrue();
    expect($<HTMLInputElement>('#db-active')!.disabled).toBeTrue();
    expect(text()).toContain(LOCKED.edit);
    expect(host.querySelectorAll('.le-palette__add').length).toBe(0);
    expect($('#db-assign-roles')).withContext('the role picker is read-only (no box)').toBeNull();
    expect(text()).toContain('You can look at this dashboard');
  });

  it('Edit without Assign: the details and layout change, the audience is read-only with the reason', () => {
    render(['DashboardManagement.View', 'DashboardManagement.Edit', ...LOOKUPS]);
    expect($<HTMLInputElement>('#db-name')!.disabled).toBeFalse();
    expect(host.querySelectorAll('.le-palette__add').length).toBeGreaterThan(0);
    expect($('#db-assign-roles')).toBeNull();
    expect(text()).toContain(LOCKED.assign);
  });

  it('Assign without Edit: the audience changes, the details and layout are read-only', () => {
    render(['DashboardManagement.View', 'DashboardManagement.Assign', ...LOOKUPS]);
    expect($<HTMLInputElement>('#db-name')!.disabled).toBeTrue();
    expect(host.querySelectorAll('.le-palette__add').length).toBe(0);
    expect($('#db-assign-roles')).not.toBeNull();
    expect($('#db-save')).not.toBeNull();
  });

  it('a system dashboard is read-only but for its assignments, with the reason and Clone', () => {
    render([...ALL_DM, ...LOOKUPS], { id: '5a5a5a5a-1111-4222-8333-444444444444' });
    expect(text()).toContain(LOCKED.system);
    expect($<HTMLInputElement>('#db-name')!.disabled).toBeTrue();
    expect(host.querySelectorAll('.le-palette__add').length).toBe(0);
    expect($('#db-assign-roles')).withContext('its assignments can change').not.toBeNull();
    expect([...host.querySelectorAll('button')].some(b => b.textContent!.includes('Clone'))).toBeTrue();
  });

  it('a holder without the lookup permissions gets read-only pickers with the reason', () => {
    render(ALL_DM);
    expect($('#db-assign-roles')).toBeNull();
    expect(text()).toContain('Choosing roles needs the Roles.View permission.');
    expect(text()).toContain('Choosing users needs the UserManagement.View permission.');
    expect(api.requests.some(r => r.url.endsWith('/roles'))).withContext('a list whose permission is missing is never requested').toBeFalse();
  });

  it('shows linked workspaces the administrator cannot see only as a count', () => {
    render([...ALL_DM, ...LOOKUPS]);
    expect(text()).toContain('Also limited to 1 workspace you cannot see');
  });

  it('marks targets that no longer exist, with a Remove button', () => {
    render([...ALL_DM, ...LOOKUPS]);
    const gone = $('.tp-gone')!;
    expect(gone.textContent).toContain('This role no longer exists.');
    expect(gone.querySelector('button')?.textContent).toContain('Remove');
  });

  it('saves everything in one request, with the version it was built on, and takes the server\'s answer', () => {
    render([...ALL_DM, ...LOOKUPS]);
    const saved = { ...api.fixtures.detail, name: 'Renamed', version: '999' };
    api.answers.set('PUT /definition', () => ({ data: saved }));
    rename('Renamed');
    expect(text()).toContain('Unsaved changes');
    $<HTMLButtonElement>('#db-save')!.click();
    fixture.detectChanges();

    expect(saves().length).toBe(1);
    const req = saves()[0];
    expect(req.method).toBe('PUT');
    expect(req.url).toContain(`/admin/dashboards/${api.fixtures.detail.id}/definition`);
    const body = req.body as Record<string, unknown>;
    expect(body['version']).toBe(api.fixtures.detail.version);
    expect(body['name']).toBe('Renamed');
    expect((body['widgets'] as unknown[]).length).toBe(5);
    expect(text()).toContain('All changes saved');
  });

  it('a refused save says nothing was saved and keeps the changes; a stale version offers a reload', () => {
    render([...ALL_DM, ...LOOKUPS]);
    api.answers.set('PUT /definition', () => ({ status: 409, message: `${VERSION_CONFLICT} after you opened it. Nothing was saved. Reload it to see their changes.` }));
    rename('Mine');
    $<HTMLButtonElement>('#db-save')!.click();
    fixture.detectChanges();

    expect($('.db-alert')!.textContent).toContain('Nothing was saved.');
    expect($('.db-alert')!.textContent).toContain('Reload the saved dashboard');
    expect(text()).toContain('Unsaved changes');
    expect($<HTMLInputElement>('#db-name')!.value).toBe('Mine');
  });

  it('a refused rule says that nothing was saved, then the server\'s reason', () => {
    render([...ALL_DM, ...LOOKUPS]);
    api.answers.set('PUT /definition', () => ({ status: 400, message: 'Widget 3 ("Recent items"): "topN" of widget "actions.recent" must be a whole number from 1 to 50.' }));
    rename('Mine');
    $<HTMLButtonElement>('#db-save')!.click();
    fixture.detectChanges();
    expect($('.db-alert p')!.textContent!.trim())
      .toBe('Nothing was saved. Widget 3 ("Recent items"): "topN" of widget "actions.recent" must be a whole number from 1 to 50.');
    expect($('.db-alert')!.textContent).not.toContain('Reload the saved dashboard');
    expect(text()).toContain('Unsaved changes');
  });

  it('when the answer is lost it reads the dashboard again and says truthfully whether the save went through', () => {
    render([...ALL_DM, ...LOOKUPS]);
    api.answers.set('PUT /definition', () => ({ status: 0 }));
    rename('Renamed');

    // 1. The stored version is unchanged: nothing was saved.
    $<HTMLButtonElement>('#db-save')!.click();
    fixture.detectChanges();
    expect($('.db-alert')!.textContent).toContain('Nothing was saved: the request failed');

    // 2. It changed, to exactly the draft: saved.
    api.answers.set(`GET /admin/dashboards/${api.fixtures.detail.id}`, () => ({ data: { ...api.fixtures.detail, name: 'Renamed', version: '1001' } }));
    $<HTMLButtonElement>('#db-save')!.click();
    fixture.detectChanges();
    expect($('.db-notice')!.textContent).toContain('it holds your changes');
    expect(text()).toContain('All changes saved');

    // 3. It changed, but not to the draft: someone else saved; nothing of ours is claimed.
    rename('Mine again');
    api.answers.set(`GET /admin/dashboards/${api.fixtures.detail.id}`, () => ({ data: { ...api.fixtures.detail, name: 'Theirs', version: '1002' } }));
    $<HTMLButtonElement>('#db-save')!.click();
    fixture.detectChanges();
    expect($('.db-alert')!.textContent).toContain('changed by someone else meanwhile');
    expect(text()).toContain('Unsaved changes');
  });

  it('builds a layout without dragging: add, move, set the width, remove — all buttons', () => {
    render([...ALL_DM, ...LOOKUPS]);
    const before = host.querySelectorAll('.le-item').length;
    const add = [...host.querySelectorAll<HTMLButtonElement>('.le-palette__add')].find(b => b.getAttribute('aria-label') === 'Add Top active risks')!;
    add.click();
    fixture.detectChanges();
    const items = () => [...host.querySelectorAll('.le-item .le-item__title')].map(e => e.textContent!.trim());
    expect(items().length).toBe(before + 1);
    expect(items().at(-1)).toBe('Top active risks');

    host.querySelector<HTMLButtonElement>('.le-item:last-child [data-move="-1"]')!.click();
    fixture.detectChanges();
    expect(items().at(-2)).toBe('Top active risks');

    const span = host.querySelectorAll<HTMLSelectElement>('.le-span')[items().length - 2];
    span.value = '3';
    span.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    host.querySelectorAll<HTMLButtonElement>('.le-item')[items().length - 2].querySelector<HTMLButtonElement>('.btn-outline-danger')!.click();
    fixture.detectChanges();
    expect(items()).not.toContain('Top active risks');
  });

  it('the D-5 staff widgets can be added like any other (no "Coming soon" any more)', () => {
    render([...ALL_DM, ...LOOKUPS]);
    expect(host.textContent).not.toContain('Coming soon');
    const add = [...host.querySelectorAll<HTMLButtonElement>('.le-palette__add')];
    const staff = add.filter(b => /^Add (On-time completion by person|Overdue by person|Person scorecard)$/.test(b.getAttribute('aria-label')!));
    expect(staff.length).toBe(3);
    expect(staff.every(b => !b.disabled)).toBeTrue();
    staff[2].click();
    fixture.detectChanges();
    const items = [...host.querySelectorAll('.le-item .le-item__title')].map(e => e.textContent!.trim());
    expect(items).toContain('Person scorecard');
  });

  it('asks before leaving with unsaved changes, and not otherwise', fakeAsync(() => {
    render([...ALL_DM, ...LOOKUPS]);
    const builder = fixture.componentInstance;
    expect(builder.canLeave()).toBeTrue();
    rename('Changed');
    const answer = builder.canLeave() as Promise<boolean>;
    expect(answer instanceof Promise).toBeTrue();
    let left: boolean | undefined;
    answer.then(v => left = v);
    builder.confirmed(false);
    tick();
    expect(left).toBeFalse();
    flush();
  }));
});

// WO-2026-12 F-6 step 2 (AM-1): the "Office workspace" card — pin one of the active workspaces the administrator
// sees, or none; a pin they cannot see is kept and never named; Edit is needed and a system dashboard has none.
describe('DashboardBuilderComponent — office workspace (WO-2026-12 F-6)', () => {
  let api: FakeApi;
  let fixture: ComponentFixture<DashboardBuilderComponent>;
  let host: HTMLElement;
  const digital = 'aaaaaaaa-1111-4222-8333-444444444444';
  const facilities = 'aaaaaaab-1111-4222-8333-444444444444';

  function render(granted: readonly string[], pin?: Partial<DashboardDetail>, params?: Record<string, string>,
    before?: (a: FakeApi) => void): void {
    api = fakeDashboardsApi(granted, params);
    if (pin) Object.assign(api.fixtures.detail, pin);
    before?.(api);
    TestBed.configureTestingModule({ imports: [DashboardBuilderComponent], providers: api.providers });
    TestBed.overrideComponent(DashboardBuilderComponent, { remove: { imports: [ConfirmDialogComponent] }, add: { imports: [ConfirmDialogStub] } });
    fixture = TestBed.createComponent(DashboardBuilderComponent);
    host = fixture.nativeElement;
    fixture.detectChanges();
    fixture.detectChanges();
  }

  const $ = <T extends HTMLElement = HTMLElement>(s: string) => host.querySelector<T>(s);
  const select = () => $<HTMLSelectElement>('#db-office')!;
  const options = () => [...select().options].map(o => o.textContent!.trim());
  const saveBodyOf = () => api.requests.filter(r => r.method === 'PUT').at(-1)!.body as Record<string, unknown>;
  const choose = (id: string) => {
    select().value = id;
    select().dispatchEvent(new Event('change'));
    fixture.detectChanges();
  };
  const save = () => {
    api.answers.set('PUT /definition', req => ({ data: { ...api.fixtures.detail, version: '999', ...pinOf(req.body as Record<string, unknown>) } }));
    $<HTMLButtonElement>('#db-save')!.click();
    fixture.detectChanges();
  };
  const pinOf = (body: Record<string, unknown>) => body['officeWorkspaceId']
    ? { officeWorkspaceId: body['officeWorkspaceId'] as string, officeWorkspaceTitle: 'Facilities' }
    : body['clearOfficeWorkspace'] ? { officeWorkspaceId: undefined, officeWorkspaceTitle: undefined } : {};

  it('offers None and the active workspaces the administrator sees; none chosen when not pinned', () => {
    render([...ALL_DM, ...LOOKUPS]);
    expect($('#db-office-title')!.textContent!.trim()).toBe('Office workspace');
    expect(host.querySelector('label[for="db-office"]')!.textContent!.trim()).toBe('Pinned to');
    expect(options()).toEqual(["None — each viewer's own choice", 'Digital Services', 'Facilities', 'Research']);
    expect(select().value).toBe('');
    expect(select().disabled).toBeFalse();
    expect($('#db-office-hint')!.textContent!.trim()).toBe('Active workspaces you can see.');
  });

  it('pins a workspace: an unsaved change, saved with the rest in one request', () => {
    render([...ALL_DM, ...LOOKUPS]);
    choose(facilities);
    expect(host.textContent).toContain('Unsaved changes');

    save();
    const body = saveBodyOf();
    expect(body['officeWorkspaceId']).toBe(facilities);
    expect('clearOfficeWorkspace' in body).toBeFalse();
    expect(host.textContent).toContain('All changes saved');
    expect(select().value).toBe(facilities);
  });

  it('a save that does not touch the pin sends "none" again (the server reads it as no change)', () => {
    render([...ALL_DM, ...LOOKUPS]);
    const name = $<HTMLInputElement>('#db-name')!;
    name.value = 'Renamed';
    name.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    save();
    expect(saveBodyOf()['clearOfficeWorkspace']).toBeTrue();
    expect('officeWorkspaceId' in saveBodyOf()).toBeFalse();
  });

  it('shows the stored pin and clears it with None', () => {
    render([...ALL_DM, ...LOOKUPS], { officeWorkspaceId: digital, officeWorkspaceTitle: 'Digital Services', officeWorkspaceHidden: false });
    expect(select().value).toBe(digital);
    expect(host.textContent).not.toContain('Unsaved changes');

    choose('');
    expect(host.textContent).toContain('Unsaved changes');
    save();
    expect(saveBodyOf()['clearOfficeWorkspace']).toBeTrue();
  });

  it('keeps a stored pin that is no longer offered (an archived workspace), under its name', () => {
    render([...ALL_DM, ...LOOKUPS], { officeWorkspaceId: 'aaaaaaad-1111-4222-8333-444444444444', officeWorkspaceTitle: 'Old <office>', officeWorkspaceHidden: false });
    expect(options()).toEqual(["None — each viewer's own choice", 'Old <office>', 'Digital Services', 'Facilities', 'Research']);
    expect(select().value).toBe('aaaaaaad-1111-4222-8333-444444444444');
  });

  it('a pin the administrator cannot see: no picker, never named, left out of the save', () => {
    render([...ALL_DM, ...LOOKUPS], { officeWorkspaceId: undefined, officeWorkspaceTitle: undefined, officeWorkspaceHidden: true });
    expect($('#db-office')).toBeNull();
    expect($('#db-office-hidden')!.textContent).toContain('Pinned to a workspace you cannot see. It is kept when you save');

    const name = $<HTMLInputElement>('#db-name')!;
    name.value = 'Renamed';
    name.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    save();
    const body = saveBodyOf();
    expect('officeWorkspaceId' in body).toBeFalse();
    expect('clearOfficeWorkspace' in body).toBeFalse();
  });

  it('a hidden pin is not replaced or cleared, not even by a direct call', () => {
    render([...ALL_DM, ...LOOKUPS], { officeWorkspaceId: undefined, officeWorkspaceTitle: undefined, officeWorkspaceHidden: true });
    const c = fixture.componentInstance;
    c.setOffice(facilities);
    c.setOffice('');
    fixture.detectChanges();
    expect(c.draft()!.office).toEqual({ id: null, title: null, hidden: true });
    expect(host.textContent).not.toContain('Unsaved changes');

    const name = $<HTMLInputElement>('#db-name')!;
    name.value = 'Renamed';
    name.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    save();
    const body = saveBodyOf();
    expect('officeWorkspaceId' in body).toBeFalse();
    expect('clearOfficeWorkspace' in body).toBeFalse();
  });

  it('a hidden pin is never offered or named, even if its id came with the answer', () => {
    const secret = 'aaaaaaae-1111-4222-8333-444444444444';
    render([...ALL_DM, ...LOOKUPS], { officeWorkspaceId: secret, officeWorkspaceTitle: 'Secret <office>', officeWorkspaceHidden: true });
    const c = fixture.componentInstance;
    expect(c.officeOptions().map(o => o.id)).not.toContain(secret);
    expect(c.officeOptions().map(o => o.title)).toEqual(['Digital Services', 'Facilities', 'Research']);
    expect(host.textContent).not.toContain('Secret');
    expect($('#db-office')).toBeNull();
  });

  it('needs Edit (disabled with the reason), and a system dashboard has no pin to change', () => {
    render(['DashboardManagement.View', 'DashboardManagement.Assign', ...LOOKUPS]);
    expect(select().disabled).toBeTrue();
    expect($('#db-office-hint')!.textContent!.trim()).toBe(LOCKED.edit);

    TestBed.resetTestingModule();
    render([...ALL_DM, ...LOOKUPS], undefined, { id: '5a5a5a5a-1111-4222-8333-444444444444' });
    expect(select().disabled).toBeTrue();
    expect($('#db-office-hint')!.textContent!.trim()).toBe(LOCKED.system);
  });

  it('says so when the workspaces could not be loaded', () => {
    render([...ALL_DM, ...LOOKUPS], undefined, undefined, a => a.answers.set('GET /workspaces', () => ({ status: 500 })));
    expect(select().disabled).toBeTrue();
    expect($('#db-office-hint')!.textContent!.trim()).toBe('The workspaces could not be loaded.');
  });
});

// WO-2026-12 F-8: the "Filter bar, drill-down and print" card — switches, the required parameter, the paper and the
// four drill targets (live dashboards; a stored target that is gone stays chosen, named, until another is chosen).
describe('DashboardBuilderComponent — context settings (WO-2026-12 F-8)', () => {
  let api: FakeApi;
  let fixture: ComponentFixture<DashboardBuilderComponent>;
  let host: HTMLElement;
  const D2 = 'f8000000-0000-4000-8000-0000000000d2';
  const D4 = 'f8000000-0000-4000-8000-0000000000d4';
  const D5 = 'f8000000-0000-4000-8000-0000000000d5';
  const D6 = 'f8000000-0000-4000-8000-0000000000d6';
  const SELF = 'd4d4d4d4-1111-4222-8333-444444444444';

  function render(granted: readonly string[], params?: Record<string, string>, before?: (a: FakeApi) => void): void {
    api = fakeDashboardsApi(granted, params);
    const fx = f8();
    api.fixtures.detail.context = fx.detailContext.context;
    const self = api.fixtures.summaries.find(s => s.id === SELF)!;
    api.answers.set('GET /admin/dashboards', () => ({ data: [...fx.adminList.filter(d => d.id !== fx.detailContext.id), self] }));
    before?.(api);
    TestBed.configureTestingModule({ imports: [DashboardBuilderComponent], providers: api.providers });
    TestBed.overrideComponent(DashboardBuilderComponent, { remove: { imports: [ConfirmDialogComponent] }, add: { imports: [ConfirmDialogStub] } });
    fixture = TestBed.createComponent(DashboardBuilderComponent);
    host = fixture.nativeElement;
    fixture.detectChanges();
    fixture.detectChanges();
  }

  const $ = <T extends HTMLElement = HTMLElement>(s: string) => host.querySelector<T>(s);
  const options = (sel: string) => [...$<HTMLSelectElement>(sel)!.options].map(o => o.textContent!.trim());
  const chosen = (sel: string) => $<HTMLSelectElement>(sel)!.selectedOptions[0].textContent!.trim();
  const hint = (key: string) => $(`#db-drill-${key}-hint`)!.textContent!.replace(/\s+/g, ' ').trim();
  const lastSave = () => api.requests.filter(r => r.method === 'PUT').at(-1)!.body as Record<string, unknown>;
  const change = (sel: string, value: string) => {
    const box = $<HTMLSelectElement>(sel)!;
    box.value = value;
    box.dispatchEvent(new Event('change'));
    fixture.detectChanges();
  };
  const save = () => {
    api.answers.set('PUT /definition', () => ({ data: { ...api.fixtures.detail, version: '999' } }));
    $<HTMLButtonElement>('#db-save')!.click();
    fixture.detectChanges();
  };

  it('shows the stored settings: switches, opened with, paper, targets', () => {
    render([...ALL_DM, ...LOOKUPS]);
    const list = api.requests.filter(r => r.method === 'GET' && r.url.split('?')[0].endsWith('/admin/dashboards'));
    expect(list.map(r => r.params.get('includeDeleted') ?? r.url.split('?')[1] ?? ''))
      .withContext('the list with the deleted dashboards: they name a stored target').toEqual([jasmine.stringMatching(/true/) as unknown as string]);
    expect($('#db-context-title')!.textContent!.trim()).toBe('Filter bar, drill-down and print');
    expect(['departments', 'projectType', 'rag', 'period'].map(k => $<HTMLInputElement>(`#db-fb-${k}`)!.checked)).toEqual([true, true, true, true]);
    expect(chosen('#db-requires')).toBe('Nothing — all departments');
    expect(chosen('#db-paper')).toBe('A3 landscape');
    expect(chosen('#db-drill-department')).toBe('Department view');
    expect(chosen('#db-drill-tracker')).toBe('Office action tracker');
    expect(options('#db-drill-department')).toEqual([
      'This dashboard, filtered to it', 'Action Items', 'Department view', 'Draft roadmap (switched off)', 'Office action tracker',
      'Project view', 'Unit performance (this dashboard)',
    ]);
    expect(options('#db-drill-project')[0]).toBe("The project's page");
    expect(options('#db-drill-tracker')[0]).toBe('No button');
  });

  it('a stored target that is deleted stays chosen under its name, with what viewers get meanwhile', () => {
    render([...ALL_DM, ...LOOKUPS]);
    expect(chosen('#db-drill-roadmap')).toBe('Old roadmap (deleted)');
    expect(options('#db-drill-department')).withContext('never offered for a new choice').not.toContain('Old roadmap (deleted)');
    expect(hint('roadmap')).toBe('That dashboard is gone: viewers get the fall-back until you choose another.');

    TestBed.resetTestingModule();
    render([...ALL_DM, ...LOOKUPS], undefined, a => a.fixtures.detail.context!.drillTargets = { roadmap: 'f8000000-0000-4000-8000-00000000ffff' });
    expect(chosen('#db-drill-roadmap')).toBe('A dashboard that no longer exists');
  });

  it('changes are a draft until Save; one request carries them with the stored target that is gone', () => {
    render([...ALL_DM, ...LOOKUPS]);
    $<HTMLInputElement>('#db-fb-rag')!.click();
    change('#db-requires', 'department');
    change('#db-paper', 'a4Landscape');
    change('#db-drill-tracker', D6);
    change('#db-drill-department', '');
    expect(host.textContent).toContain('Unsaved changes');
    save();
    expect(lastSave()['context']).toEqual({
      filterBar: { departments: true, projectType: true, rag: false, period: true },
      requires: 'department',
      drillTargets: { department: null, project: 'f8000000-0000-4000-8000-0000000000d3', tracker: D6, roadmap: D5 },
      paperSize: 'a4Landscape',
    });
  });

  it('a save that does not touch the card sends the stored settings again (the server reads them as no change)', () => {
    render([...ALL_DM, ...LOOKUPS]);
    const name = $<HTMLInputElement>('#db-name')!;
    name.value = 'Renamed';
    name.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    save();
    expect(lastSave()['context']).toEqual({
      filterBar: { departments: true, projectType: true, rag: true, period: true }, requires: 'none',
      drillTargets: { department: D2, project: 'f8000000-0000-4000-8000-0000000000d3', tracker: D4, roadmap: D5 }, paperSize: 'a3Landscape',
    });
  });

  it('needs Edit, and a system dashboard has none to change — disabled, with the reason', () => {
    render(['DashboardManagement.View', 'DashboardManagement.Assign', ...LOOKUPS]);
    const controls = () => [...host.querySelectorAll<HTMLInputElement | HTMLSelectElement>('.db-context input, .db-context select')];
    expect(controls().length).toBe(10);
    expect(controls().every(c => c.disabled)).toBeTrue();
    expect($('#db-context-title')!.parentElement!.querySelector('.db-locked')!.textContent!.trim()).toBe(LOCKED.edit);

    TestBed.resetTestingModule();
    render([...ALL_DM, ...LOOKUPS], { id: '5a5a5a5a-1111-4222-8333-444444444444' });
    expect(controls().every(c => c.disabled)).toBeTrue();
    expect($('#db-context-title')!.parentElement!.querySelector('.db-locked')!.textContent!.trim()).toBe(LOCKED.system);
  });

  it('says so when the dashboards could not be loaded, and keeps the stored targets', () => {
    render([...ALL_DM, ...LOOKUPS], undefined, a => a.answers.set('GET /admin/dashboards', () => ({ status: 500 })));
    expect($<HTMLSelectElement>('#db-drill-department')!.disabled).toBeTrue();
    expect($<HTMLInputElement>('#db-fb-rag')!.disabled).withContext('the rest of the card still works').toBeFalse();
    expect(hint('department')).toBe('The dashboards could not be loaded.');
    $<HTMLInputElement>('#db-fb-rag')!.click();
    fixture.detectChanges();
    save();
    expect((lastSave()['context'] as { drillTargets: unknown }).drillTargets)
      .toEqual({ department: D2, project: 'f8000000-0000-4000-8000-0000000000d3', tracker: D4, roadmap: D5 });
  });
});


describe('DashboardBuilderComponent � strategy widgets follow the workspaces (WO-2026-15 DB-2)', () => {
  let host: HTMLElement;
  let widgetKeys: string[];
  const digital = { workspaceId: 'aaaaaaaa-1111-4222-8333-444444444444', title: 'Digital Services', isActive: true };

  function render(before: (a: FakeApi) => void = () => {}): void {
    const api = fakeDashboardsApi([...ALL_DM, ...LOOKUPS]);
    before(api);
    widgetKeys = api.fixtures.detail.widgets.map(w => w.widgetKey);
    TestBed.configureTestingModule({ imports: [DashboardBuilderComponent], providers: api.providers });
    TestBed.overrideComponent(DashboardBuilderComponent, { remove: { imports: [ConfirmDialogComponent] }, add: { imports: [ConfirmDialogStub] } });
    const fixture = TestBed.createComponent(DashboardBuilderComponent);
    host = fixture.nativeElement;
    fixture.detectChanges();
    fixture.detectChanges();
  }
  /** Each widget's chips in the layout, by its key (the layout keeps the fixture's order). */
  const chips = () => {
    const rows = [...host.querySelectorAll('.le-item .le-item__chips')].map(c => c.textContent!.replace(/\s+/g, ' '));
    expect(rows.length).toBe(widgetKeys.length);
    return new Map(widgetKeys.map((k, i) => [k, rows[i]]));
  };
  const unlink = (a: FakeApi) => Object.assign(a.fixtures.detail, { workspaces: [], workspaceCount: 0, hiddenWorkspaceCount: 0 });

  it('a linked dashboard: its strategy widget says it shows the strategies linked to the workspaces; no other widget does', () => {
    render();
    const all = chips();
    expect(all.get('strategy.stats')).toContain("Shows the strategies linked to this dashboard's workspaces");
    [...all].filter(([k]) => k !== 'strategy.stats').forEach(([k, c]) => expect(c).withContext(k).not.toContain('strategies linked'));
  });

  it('a strategy widget with workspaces of its own names the widget\'s', () => {
    render(a => { unlink(a); a.fixtures.detail.widgets.find(w => w.widgetKey === 'strategy.stats')!.workspaces = [digital]; });
    expect(chips().get('strategy.stats')).toContain("Shows the strategies linked to this widget's workspaces");
  });

  it('an unlinked dashboard: no note � the widget shows every plan in the viewer\'s scope, as before', () => {
    render(unlink);
    expect(chips().get('strategy.stats')).not.toContain('strategies linked');
  });
});
