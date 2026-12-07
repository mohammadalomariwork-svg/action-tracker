import { ComponentFixture, TestBed, fakeAsync, flush, tick } from '@angular/core/testing';

import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { DashboardBuilderComponent, LOCKED } from './dashboard-builder.component';
import { VERSION_CONFLICT } from './dashboard-draft';
import { ALL_DM, ConfirmDialogStub, FakeApi, LOOKUPS, fakeDashboardsApi } from './testing/fake-dashboards-api';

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
