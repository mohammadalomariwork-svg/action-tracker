import { ComponentFixture, TestBed } from '@angular/core/testing';

import { DashboardContextSettings, DashboardDataContext, DashboardWorkspaceOption } from '../../../models/dashboard-widget.model';
import { db1 } from '../../../shared/testing/db1-fixtures';
import { f8 } from '../../../shared/testing/f8-fixtures';
import { DashboardAddress } from './dashboard-address';
import { DashboardFilterBarComponent } from './dashboard-filter-bar.component';

const A1 = 'f8000000-0000-4000-8000-0000000000a1';
const A2 = 'f8000000-0000-4000-8000-0000000000a2';

describe('DashboardFilterBarComponent (WO-2026-12 F-8)', () => {
  let fixture: ComponentFixture<DashboardFilterBarComponent>;
  let emitted: { what: string; value: unknown }[];
  let fx: ReturnType<typeof f8>;

  function make(
    settings: DashboardContextSettings | null, context: DashboardDataContext | null, values: DashboardAddress = {},
    workspaces: DashboardWorkspaceOption[] = [], workspaceId = '',
  ): void {
    fixture = TestBed.createComponent(DashboardFilterBarComponent);
    fixture.componentRef.setInput('settings', settings);
    fixture.componentRef.setInput('context', context);
    fixture.componentRef.setInput('values', values);
    fixture.componentRef.setInput('workspaces', workspaces);
    fixture.componentRef.setInput('workspaceId', workspaceId);
    const c = fixture.componentInstance;
    emitted = [];
    for (const what of ['workspace', 'department', 'projectType', 'rag', 'period', 'refresh'] as const) {
      c[what].subscribe((value: unknown) => emitted.push({ what, value }));
    }
    fixture.detectChanges();
  }
  beforeEach(() => fx = f8());

  const el = () => fixture.nativeElement as HTMLElement;
  const depts = () => [...el().querySelectorAll<HTMLButtonElement>('.fb-dept')];
  const pressed = () => depts().filter(b => b.getAttribute('aria-pressed') === 'true').map(b => b.textContent!.trim());
  const select = (id: string, value: string) => {
    const s = el().querySelector<HTMLSelectElement>(`#${id}`)!;
    s.value = value;
    s.dispatchEvent(new Event('change'));
    fixture.detectChanges();
  };

  describe('department tabs', () => {
    it('"All departments", the tabs in the server\'s order, "Other" named after the office — All chosen without a department', () => {
      make(fx.viewPortfolio.context!, fx.contextReady);
      expect(depts().map(b => b.textContent!.trim())).toEqual(['All departments', 'Academic <Affairs>', 'Finance', 'Office of the <President>']);
      expect(pressed()).toEqual(['All departments']);
    });

    it('the chosen one is pressed and the one Tab stop; choosing another reports its key, All reports none', () => {
      make(fx.viewPortfolio.context!, fx.contextOther, { dept: 'other' });
      expect(pressed()).toEqual(['Office of the <President>']);
      expect(depts().map(b => b.tabIndex)).toEqual([-1, -1, -1, 0]);
      depts()[1].click();
      depts()[0].click();
      depts()[3].click();
      expect(emitted).withContext('choosing the chosen one again reports nothing')
        .toEqual([{ what: 'department', value: A1 }, { what: 'department', value: null }]);
    });

    it('a department the server answered as not available presses none; Tab reaches the first', () => {
      make(fx.viewPortfolio.context!, fx.contextDepartmentUnavailable, { dept: 'f8000000-0000-4000-8000-0000000000ff' });
      expect(pressed()).toEqual([]);
      expect(depts().map(b => b.tabIndex)).toEqual([0, -1, -1, -1]);
    });

    it('a dashboard that requires a department has no "All departments"', () => {
      make(fx.viewDepartment.context!, fx.contextDepartment, { dept: A1 });
      expect(depts().map(b => b.textContent!.trim())).toEqual(['Academic <Affairs>', 'Finance', 'Office of the <President>']);
    });

    it('the arrow keys, Home and End move between the tabs and wrap', () => {
      make(fx.viewPortfolio.context!, fx.contextReady);
      document.body.appendChild(el());
      const key = (i: number, k: string) => depts()[i].dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true }));
      depts()[0].focus();
      key(0, 'ArrowRight');
      expect(document.activeElement).toBe(depts()[1]);
      key(1, 'ArrowLeft');
      key(0, 'ArrowLeft');
      expect(document.activeElement).withContext('wraps').toBe(depts()[3]);
      key(3, 'Home');
      expect(document.activeElement).toBe(depts()[0]);
      key(0, 'End');
      expect(document.activeElement).toBe(depts()[3]);
      key(3, 'ArrowDown');
      expect(document.activeElement).toBe(depts()[0]);
      el().remove();
    });

    it('not shown when the dashboard does not switch them on, or before there is anything to choose', () => {
      make(fx.viewTracker.context!, fx.contextReady);
      expect(depts().length).toBe(0);
      make(fx.viewDepartment.context!, null);
      expect(depts().length).withContext('requires a department, no answer yet').toBe(0);
      make(fx.viewPortfolio.context!, null);
      expect(depts().map(b => b.textContent!.trim())).toEqual(['All departments']);
    });
  });

  describe('type, RAG and period', () => {
    it('each only when switched on', () => {
      make(fx.viewTracker.context!, fx.contextReady);
      expect(el().querySelector('#fb-type')).toBeNull();
      expect(el().querySelector('#fb-rag')).toBeNull();
      expect(el().querySelector('#fb-period')).not.toBeNull();
    });

    it('type and RAG show the address\'s value and report a choice (All = none)', () => {
      make(fx.viewPortfolio.context!, fx.contextFiltered, { type: 'Strategic', rag: 'Amber', period: '2026-01-01..2026-06-30' });
      expect(el().querySelector<HTMLSelectElement>('#fb-type')!.value).toBe('Strategic');
      expect(el().querySelector<HTMLSelectElement>('#fb-rag')!.value).toBe('Amber');
      expect([...el().querySelectorAll<HTMLOptionElement>('#fb-rag option')].map(o => o.textContent!.trim())).toEqual(['All', 'Red', 'Amber', 'Green']);
      select('fb-type', 'Operational');
      select('fb-rag', '');
      expect(emitted).toEqual([{ what: 'projectType', value: 'Operational' }, { what: 'rag', value: null }]);
    });

    it('a named period reports itself; this quarter (the default) reports none', () => {
      make(fx.viewPortfolio.context!, fx.contextReady);
      expect(el().querySelector<HTMLSelectElement>('#fb-period')!.value).toBe('thisQuarter');
      expect(el().querySelector('#fb-period-days')!.textContent!.trim()).toBe('1 Oct 2026 – 31 Dec 2026');
      select('fb-period', 'thisYear');
      fixture.componentRef.setInput('values', { period: 'thisYear' });
      fixture.detectChanges();
      select('fb-period', 'thisQuarter');
      expect(emitted).toEqual([{ what: 'period', value: 'thisYear' }, { what: 'period', value: null }]);
    });

    it('a range of days: two dates and Apply, checked by the server\'s rules before anything is asked', () => {
      make(fx.viewPortfolio.context!, fx.contextReady);
      select('fb-period', 'custom');
      expect(emitted).withContext('nothing until Apply').toEqual([]);
      const from = el().querySelector<HTMLInputElement>('#fb-from')!;
      const to = el().querySelector<HTMLInputElement>('#fb-to')!;
      expect([from.value, to.value]).withContext('starts from the days shown').toEqual(['2026-10-01', '2026-12-31']);
      const set = (input: HTMLInputElement, value: string) => { input.value = value; input.dispatchEvent(new Event('input')); };
      const apply = () => { el().querySelector<HTMLButtonElement>('.fb-range button[type=submit]')!.click(); fixture.detectChanges(); };
      set(from, '2027-01-01');
      apply();
      expect(el().querySelector('#fb-range-error')!.textContent!.trim()).toBe('A period cannot end before it starts.');
      expect(from.getAttribute('aria-invalid')).toBe('true');
      set(from, '2023-12-31');
      apply();
      expect(el().querySelector('#fb-range-error')!.textContent!.trim()).toBe('A period can be at most 3 years long.');
      set(from, '2024-01-01');
      apply();
      expect(el().querySelector('#fb-range-error')!.textContent!.trim()).toBe('');
      expect(emitted).toEqual([{ what: 'period', value: '2024-01-01..2026-12-31' }]);
      set(from, '2024-02-29');
      set(to, '2027-02-28');
      apply();
      expect(el().querySelector('#fb-range-error')!.textContent!.trim())
        .withContext('29 February plus three years is 28 February, as on the server').toBe('A period can be at most 3 years long.');
      set(to, '');
      apply();
      expect(el().querySelector('#fb-range-error')!.textContent!.trim()).toBe('Choose the first and the last day of the period.');
      expect(emitted.length).toBe(1);
    });

    it('a range in the address shows as the range, with its days', () => {
      make(fx.viewPortfolio.context!, fx.contextFiltered, { period: '2026-01-01..2026-06-30' });
      expect(el().querySelector<HTMLSelectElement>('#fb-period')!.value).toBe('custom');
      expect(el().querySelector<HTMLInputElement>('#fb-from')!.value).toBe('2026-01-01');
      expect(el().querySelector<HTMLInputElement>('#fb-to')!.value).toBe('2026-06-30');
    });

    it('a range in the address shows its own days before its answer arrives (not the days of the answer shown)', () => {
      // Still showing this quarter's answer, or none yet: the two days come from the address.
      make(fx.viewPortfolio.context!, { ...fx.contextFiltered, period: 'thisQuarter', periodFrom: '2026-10-01', periodTo: '2026-12-31' }, { period: '2026-02-01..2026-03-15' });
      expect(el().querySelector<HTMLInputElement>('#fb-from')!.value).toBe('2026-02-01');
      expect(el().querySelector<HTMLInputElement>('#fb-to')!.value).toBe('2026-03-15');
      make(fx.viewPortfolio.context!, null, { period: '2026-02-01..2026-03-15' });
      expect(el().querySelector<HTMLInputElement>('#fb-from')!.value).toBe('2026-02-01');
      expect(el().querySelector<HTMLInputElement>('#fb-to')!.value).toBe('2026-03-15');
    });
  });

  describe('Data as of and Refresh', () => {
    it('the time the figures were computed, and Refresh', () => {
      make(fx.viewTracker.context!, fx.contextReady);
      const asOf = el().querySelector('.fb-asof time')!;
      expect(asOf.getAttribute('datetime')).toBe('2026-12-09T07:45:00.250Z');
      expect(el().querySelector('.fb-asof')!.textContent).toContain('Data as of');
      el().querySelector<HTMLButtonElement>('#fb-refresh')!.click();
      expect(emitted).toEqual([{ what: 'refresh', value: undefined }]);
    });

    it('Refresh waits while the figures are being refreshed', () => {
      make(fx.viewTracker.context!, fx.contextReady);
      fixture.componentRef.setInput('refreshing', true);
      fixture.detectChanges();
      expect(el().querySelector<HTMLButtonElement>('#fb-refresh')!.disabled).toBeTrue();
    });

    it('no time before the first answer', () => {
      make(fx.viewTracker.context!, null);
      expect(el().querySelector('.fb-asof time')).toBeNull();
    });
  });

  it('keeps the department of the answer even when another arrives for the other department (A2)', () => {
    make(fx.viewPortfolio.context!, { ...fx.contextReady, departmentId: A2, departmentName: 'Finance' }, { dept: A2 });
    expect(pressed()).toEqual(['Finance']);
  });

  describe('WO-2026-15 DB-1: the workspace', () => {
    const { workspacesTwo: two, workspacesOne: one } = db1();
    const [FIN, RES] = two.map(w => w.id);
    const ws = () => el().querySelector<HTMLSelectElement>('#fb-workspace');
    const options = () => [...ws()!.options].map(o => `${o.textContent!.trim()}${o.selected ? '*' : ''}`);

    it('from two: a selector, "All workspaces" first and chosen without one; a choice is reported, the same one is not', () => {
      make(null, null, {}, two);
      expect(ws()!.getAttribute('aria-label')).toBe('Workspace to show this dashboard for');
      expect(options()).toEqual(['All workspaces*', 'Finance Office', 'Research <Office>']);
      select('fb-workspace', RES);
      fixture.componentRef.setInput('workspaceId', RES);   // as the page answers the choice
      fixture.detectChanges();
      select('fb-workspace', '');
      fixture.componentRef.setInput('workspaceId', FIN);
      fixture.detectChanges();
      expect(options()).toEqual(['All workspaces', 'Finance Office*', 'Research <Office>']);
      select('fb-workspace', FIN);
      expect(emitted).toEqual([{ what: 'workspace', value: RES }, { what: 'workspace', value: '' }]);
    });

    it('from one: named, not chosen', () => {
      make(null, null, {}, one);
      expect(ws()).toBeNull();
      expect(el().querySelector('#fb-workspace-one')!.textContent).toBe('Workspace Finance Office');
    });

    it('none offered: no workspace part', () => {
      make(null, null, {}, []);
      expect(ws()).toBeNull();
      expect(el().querySelector('#fb-workspace-one')).toBeNull();
    });

    it('without the context the bar is the workspace alone — no time, no Refresh', () => {
      make(null, fx.contextReady, {}, two);
      expect(el().querySelectorAll('.fb-row').length).toBe(1);
      expect(el().querySelector('.fb-depts, #fb-type, #fb-rag, #fb-period, .fb-asof, #fb-refresh')).toBeNull();
    });

    it('it opens the filter row; with department tabs it stands above them, as it narrows them', () => {
      make(fx.viewTracker.context!, fx.contextReady, {}, two);
      const row = el().querySelector('.fb-row')!;
      expect(row.firstElementChild!.querySelector('#fb-workspace')).withContext('first in the row').not.toBeNull();
      expect(row.querySelector('#fb-refresh')).not.toBeNull();

      make(fx.viewPortfolio.context!, fx.contextReady, {}, two);
      const parts = [...el().querySelector('.fb')!.children].map(c => c.querySelector('#fb-workspace') ? 'workspace' : c.className);
      expect(parts).toEqual(['workspace', 'fb-depts', 'fb-row']);
    });
  });
});
