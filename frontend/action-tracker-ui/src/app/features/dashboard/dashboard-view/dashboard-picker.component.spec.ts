import { ComponentFixture, TestBed } from '@angular/core/testing';

import { DashboardDataContext } from '../../../models/dashboard-widget.model';
import { f8 } from '../../../shared/testing/f8-fixtures';
import { DashboardPickerComponent, pickerKind } from './dashboard-picker.component';

describe('DashboardPickerComponent (WO-2026-12 F-8)', () => {
  let fixture: ComponentFixture<DashboardPickerComponent>;
  let fx: ReturnType<typeof f8>;
  let chosen: { what: string; value: string }[];

  function make(context: DashboardDataContext, workspaces = fx.workspaces): void {
    fixture = TestBed.createComponent(DashboardPickerComponent);
    fixture.componentRef.setInput('context', context);
    fixture.componentRef.setInput('workspaces', workspaces);
    chosen = [];
    for (const what of ['workspace', 'department', 'project'] as const) {
      fixture.componentInstance[what].subscribe((value: string) => chosen.push({ what, value }));
    }
    fixture.detectChanges();
  }
  beforeEach(() => fx = f8());

  const el = () => fixture.nativeElement as HTMLElement;
  const title = () => el().querySelector('.pk__title')!.textContent!.trim();
  const choices = () => [...el().querySelectorAll<HTMLButtonElement>('.pk__choice')].map(b => b.textContent!.replace(/\s+/g, ' ').trim());
  const note = () => el().querySelector('.pk__text--note')?.textContent!.trim() ?? null;

  it('the kind: the office first, then the missing parameter, else nothing', () => {
    expect(pickerKind(null)).toBeNull();
    expect(pickerKind(fx.contextReady)).toBeNull();
    expect(pickerKind(fx.contextMissingDepartment)).toBe('department');
    expect(pickerKind(fx.contextMissingProject)).toBe('project');
    expect(pickerKind(fx.contextChooseWorkspaceMissing)).withContext('nothing to choose from without an office').toBe('office');
    expect(pickerKind(fx.contextNoWorkspace)).toBe('office');
  });

  describe('the office', () => {
    it('several workspaces, none chosen: the server\'s sentence and the workspaces to choose from', () => {
      make(fx.contextChooseWorkspace);
      expect(title()).toBe('Choose a workspace');
      expect(el().querySelector('.pk__text')!.textContent!.trim()).toBe('Choose a workspace to see its figures.');
      expect(choices()).toEqual(['Office of the <President>', 'Digital Services']);
      el().querySelectorAll<HTMLButtonElement>('.pk__choice')[1].click();
      expect(chosen).toEqual([{ what: 'workspace', value: 'f8000000-0000-4000-8000-000000000002' }]);
    });

    it('a workspace that is not available (unknown, hidden, or a pinned office the viewer cannot see): only the sentence', () => {
      make(fx.contextWorkspaceUnavailable);
      expect(title()).toBe('No workspace to show');
      expect(el().querySelector('.pk__text')!.textContent!.trim()).toBe('This workspace is not available to you.');
      expect(choices()).withContext('no choice changes a pin; the page drops an address it does not offer and asks again').toEqual([]);
    });

    it('no workspace at all: only the sentence', () => {
      make(fx.contextNoWorkspace, []);
      expect(el().querySelector('.pk__text')!.textContent!.trim()).toBe('There is no workspace to show figures for.');
      expect(choices()).toEqual([]);
    });
  });

  describe('a required department', () => {
    it('the tabs to choose from, "Other" among them', () => {
      make(fx.contextMissingDepartment);
      expect(title()).toBe('Choose a department');
      expect(note()).toBeNull();
      expect(choices()).toEqual(['Academic <Affairs>', 'Finance', 'Office of the <President>']);
      el().querySelectorAll<HTMLButtonElement>('.pk__choice')[2].click();
      expect(chosen).toEqual([{ what: 'department', value: 'other' }]);
    });

    it('one in the address that is not available: one sentence, no name, and the tabs to choose from', () => {
      make(fx.contextMissingDepartmentUnavailable);
      expect(note()).toBe('The department in the address is not available.');
      expect(choices()).toEqual(['Academic <Affairs>', 'Finance', 'Office of the <President>']);
    });

    it('no department with a project the viewer sees', () => {
      make({ ...fx.contextMissingDepartment, departments: [] });
      expect(el().textContent).toContain('No department holds a project you can see here.');
    });
  });

  describe('a required project', () => {
    it('each project with its code, department and RAG in words', () => {
      make(fx.contextMissingProject);
      expect(title()).toBe('Choose a project');
      expect(choices()).toEqual([
        'PRJ-2026-071, Student <portal> renewal, Academic <Affairs>, Amber',
        'PRJ-2026-072, Budget planning, Finance, Green',
        'PRJ-2026-073, Campus signage, No RAG',
      ]);
      el().querySelectorAll<HTMLButtonElement>('.pk__choice')[1].click();
      expect(chosen).toEqual([{ what: 'project', value: 'f8000000-0000-4000-8000-0000000000b2' }]);
    });

    it('a search box from nine projects on, by code or name', () => {
      make(fx.contextMissingProject);
      expect(el().querySelector('#pk-search')).toBeNull();
      const many = Array.from({ length: 9 }, (_, i) => ({ ...fx.contextMissingProject.projects![0], id: `p${i}`, code: `PRJ-${i}`, name: `Project ${i}` }));
      make({ ...fx.contextMissingProject, projects: many });
      const search = el().querySelector<HTMLInputElement>('#pk-search')!;
      search.value = 'prj-7';
      search.dispatchEvent(new Event('input'));
      fixture.detectChanges();
      expect(choices()).toEqual(['PRJ-7, Project 7, Academic <Affairs>, Amber']);
      search.value = 'zzz';
      search.dispatchEvent(new Event('input'));
      fixture.detectChanges();
      expect(el().textContent).toContain('No project matches "zzz".');
    });

    it('none to choose: says so, mentioning the filters when there are some', () => {
      make(fx.contextMissingProjectNone);
      expect(el().textContent).toContain('There is no project you can see here with these filters.');
    });

    it('one in the address that is not available: one sentence, no name', () => {
      make({ ...fx.contextMissingProject, projectUnavailable: true });
      expect(note()).toBe('The project in the address is not available.');
    });
  });

  it('texts are shown as text', () => {
    make(fx.contextMissingDepartment);
    expect(el().querySelector('affairs')).toBeNull();
    expect(el().textContent).toContain('Academic <Affairs>');
  });
});
