import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';

import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { DashboardsListComponent } from './dashboards-list.component';
import { ALL_DM, ConfirmDialogStub, FakeApi, fakeDashboardsApi } from './testing/fake-dashboards-api';

describe('DashboardsListComponent (WO-2026-11 D-4)', () => {
  let api: FakeApi;
  let fixture: ComponentFixture<DashboardsListComponent>;
  let host: HTMLElement;

  function render(granted: readonly string[]): void {
    api = fakeDashboardsApi(granted);
    TestBed.configureTestingModule({ imports: [DashboardsListComponent], providers: api.providers });
    TestBed.overrideComponent(DashboardsListComponent, { remove: { imports: [ConfirmDialogComponent] }, add: { imports: [ConfirmDialogStub] } });
    fixture = TestBed.createComponent(DashboardsListComponent);
    host = fixture.nativeElement;
    fixture.detectChanges();
  }

  const rows = () => [...host.querySelectorAll<HTMLTableRowElement>('.dl-table tbody tr')];
  const buttons = (row: HTMLElement) => [...row.querySelectorAll('button, a.btn')].map(b => b.textContent!.trim());

  it('lists each dashboard with its badge, assignment summary, workspaces and widget count', () => {
    render(ALL_DM);
    const [system, custom, draft] = rows();
    expect(system.textContent).toContain('Overview');
    expect(system.querySelector('.dl-badge--system')).not.toBeNull();
    expect(system.textContent).toContain('Everyone');
    expect(custom.textContent).toContain('2 roles · 1 user · 1 group');
    expect(custom.textContent).toContain('2 + 1 you cannot see');
    expect(draft.textContent).toContain('Nobody yet');
  });

  it('shows each action only to the holder of its permission, and never deletes or switches off a system dashboard', () => {
    render(ALL_DM);
    const [system, custom] = rows();
    expect(buttons(custom)).toEqual(['Open', 'Clone', 'Delete']);
    expect(custom.querySelector('input[role="switch"]')).not.toBeNull();
    const del = [...system.querySelectorAll<HTMLButtonElement>('button')].find(b => b.textContent!.includes('Delete'))!;
    expect(del.disabled).toBeTrue();
    expect(system.querySelector('input[role="switch"]')).toBeNull();
    expect(host.querySelector('#dl-new')).not.toBeNull();
  });

  it('a holder of View only can open and read, nothing else', () => {
    render(['DashboardManagement.View']);
    expect(host.querySelector('#dl-new')).toBeNull();
    for (const row of rows()) {
      expect(buttons(row)).toEqual(['Open']);
      expect(row.querySelector('input[role="switch"]')).toBeNull();
    }
  });

  it('shows deleted dashboards with Restore for an Edit holder', () => {
    render(ALL_DM);
    api.answers.set('GET /admin/dashboards', () => ({ data: [...api.fixtures.summaries, api.fixtures.deletedSummary] }));
    const toggle = host.querySelector<HTMLInputElement>('#dl-deleted')!;
    toggle.checked = true;
    toggle.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(api.requests.at(-1)!.params.get('includeDeleted')).toBe('true');
    expect(host.querySelector('.dl-deleted')!.textContent).toContain('Old board');
    expect(host.querySelector('.dl-deleted button')!.textContent).toContain('Restore');
  });

  it('New dashboard: checks the name, creates it empty and opens the builder', () => {
    render(ALL_DM);
    const navigate = spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
    host.querySelector<HTMLButtonElement>('#dl-new')!.click();
    fixture.detectChanges();
    host.querySelector<HTMLFormElement>('.dl-dialog form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    expect(host.querySelector('#dl-new-name-error')!.textContent).toContain('Enter a name for the dashboard.');
    expect(api.requests.some(r => r.method === 'POST')).toBeFalse();

    api.answers.set('POST /admin/dashboards', () => ({ data: { ...api.fixtures.detail, id: 'new-id', name: 'Fresh' } }));
    const name = host.querySelector<HTMLInputElement>('#dl-new-name')!;
    name.value = '  Fresh  ';
    name.dispatchEvent(new Event('input'));
    host.querySelector<HTMLFormElement>('.dl-dialog form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    const post = api.requests.find(r => r.method === 'POST')!;
    expect(post.body).toEqual({ name: 'Fresh', description: null, isActive: true });
    expect(navigate).toHaveBeenCalledWith(['/admin/dashboards', 'new-id']);
  });

  it('a refused switch puts the switch back and shows the reason on the page', () => {
    render(ALL_DM);
    api.answers.set('PUT /active', () => ({ status: 403 }));
    const sw = rows()[1].querySelector<HTMLInputElement>('input[role="switch"]')!;
    sw.checked = false;
    sw.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(sw.checked).toBeTrue();
    expect(host.querySelector('.dl-alert')!.textContent).toContain('could not be switched off');
  });
});
