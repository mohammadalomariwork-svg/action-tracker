import { Component, input, output } from '@angular/core';
import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { BehaviorSubject, of, throwError } from 'rxjs';

import { ProjectDependenciesComponent } from './project-dependencies.component';
import { ProjectDependencyService } from '../../../../services/project-dependency.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { ToastService } from '../../../../core/services/toast.service';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { isShownHere } from '../../../../core/http/server-reason';
import { DependencyCandidateList, ProjectDependency, ProjectDependencyList } from '../../../../models/project-dependency.model';
import { DEPENDENCY_PREDECESSOR_REQUIRED, DEPENDENCY_SELF_LINK } from '../../../../shared/utils/project-dependency.util';
// Generated from the DTOs with the API's JSON options (apishape F4Fixtures) — not written by hand.
import F4 from './testing/api-fixtures-f4.json';

/** Stand-in for the Bootstrap modal. */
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

const PROJECT = F4.managerList.projectId;
const clone = <T>(v: unknown): T => JSON.parse(JSON.stringify(v)) as T;
const managerList = () => clone<ProjectDependencyList>(F4.managerList);
const viewerList = () => clone<ProjectDependencyList>(F4.viewerList);
const closedList = () => clone<ProjectDependencyList>(F4.closedList);
const emptyList = () => clone<ProjectDependencyList>(F4.emptyList);
const candidates = () => clone<DependencyCandidateList>(F4.candidates);
const candidatesMore = () => clone<DependencyCandidateList>(F4.candidatesMore);
const created = () => clone<ProjectDependency>(F4.created);

// WO-2026-12 F-4: the Dependencies block under the project page's view — what this project
// needs, what needs it and the links inside it, in words with the slack; Add (drawer over the
// server's candidates) and Remove follow the server's flags + Projects.Edit.
describe('ProjectDependenciesComponent (WO-2026-12 F-4)', () => {
  let fixture: ComponentFixture<ProjectDependenciesComponent>;
  let svc: jasmine.SpyObj<ProjectDependencyService>;
  let toast: jasmine.SpyObj<ToastService>;
  let granted: Set<string>;
  let el: HTMLElement;

  beforeEach(() => {
    svc = jasmine.createSpyObj<ProjectDependencyService>('ProjectDependencyService', ['list', 'candidates', 'create', 'delete']);
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error', 'info', 'warning']);
    svc.candidates.and.returnValue(of({ success: true, data: candidates() } as any));
  });

  async function render(list: ProjectDependencyList | null, perms = ['Projects.View', 'Projects.Edit']): Promise<void> {
    granted = new Set(perms);
    if (list) svc.list.and.returnValue(of({ success: true, data: list } as any));
    await TestBed.configureTestingModule({
      imports: [ProjectDependenciesComponent],
      providers: [
        provideRouter([]),
        { provide: ProjectDependencyService, useValue: svc },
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
      .overrideComponent(ProjectDependenciesComponent, {
        remove: { imports: [ConfirmDialogComponent] },
        add: { imports: [StubConfirmDialogComponent] },
      })
      .compileComponents();
    fixture = TestBed.createComponent(ProjectDependenciesComponent);
    fixture.componentRef.setInput('projectId', PROJECT);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    el = fixture.nativeElement as HTMLElement;
  }

  const text = (node: Element | null | undefined) => (node?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const rows = () => Array.from(el.querySelectorAll<HTMLElement>('.pdep-row'));
  const row = (id: string) => el.querySelector<HTMLElement>(`#pdep-${id}`)!;
  const ID = (n: number) => `f4000000-1111-4000-8000-00000000000${n}`;
  const select = (id: string) => el.querySelector<HTMLSelectElement>(`#${id}`)!;
  const choose = (id: string, value: string) => {
    const s = select(id);
    s.value = value;
    s.dispatchEvent(new Event('change'));
    fixture.detectChanges();
  };
  const optionTexts = (id: string) => Array.from(select(id).options).map(o => text(o));
  const dialog = () => fixture.debugElement.query(d => d.componentInstance instanceof StubConfirmDialogComponent).componentInstance as StubConfirmDialogComponent;

  it('lists what the project needs, what needs it and the links inside it, in words, with the slack', async () => {
    await render(managerList());
    expect(svc.list).toHaveBeenCalledOnceWith(PROJECT);
    expect(Array.from(el.querySelectorAll('.pdep-subheading')).map(text))
      .toEqual(['This project needs (2)', 'Needed by (1)', 'Inside this project (1)']);
    expect(text(el.querySelector('#pdep-heading'))).toBe('Dependencies (4)');

    expect(text(row(ID(1)).querySelector('.pdep-sentence')))
      .toBe('this project (starts Jan 29, 2027) needs PRJ-2026-044 Identity platform (ends Feb 3, 2027) to finish first.');
    expect(text(row(ID(2)).querySelector('.pdep-sentence')))
      .toBe('milestone MS-003 Build <phase> (starts Mar 9, 2027) needs PRJ-2026-047 Vendor framework (Completed), milestone · MS-010 Vendor contract signed Gate (due Mar 1, 2027) to finish first.');
    expect(text(row(ID(3)).querySelector('.pdep-sentence')))
      .toContain('PRJ-2026-060');
    expect(text(row(ID(4)).querySelector('.pdep-sentence')))
      .toBe('milestone MS-003 Build <phase> (starts Mar 9, 2027) needs milestone MS-002 Design sign-off Key milestone (due Feb 26, 2027) to finish first.');
  });

  it('marks a conflict and counts it; every slack is the server\'s number in words', async () => {
    await render(managerList());
    expect(row(ID(1)).classList).toContain('pdep-row--conflict');
    expect(text(row(ID(1)).querySelector('.pdep-slack'))).toBe('Conflict: overlaps by 3 working days');
    expect(text(row(ID(2)).querySelector('.pdep-slack'))).toBe('5 working days of slack');
    expect(text(row(ID(3)).querySelector('.pdep-slack'))).toBe('No slack');
    expect(row(ID(2)).classList).not.toContain('pdep-row--conflict');
    expect(text(el.querySelector('.pdep-summary'))).toContain('1 conflict');
  });

  it('links the other project and the milestones; texts are text only', async () => {
    await render(managerList());
    const links = Array.from(row(ID(2)).querySelectorAll<HTMLAnchorElement>('a')).map(a => a.getAttribute('href'));
    expect(links).toEqual([
      `/projects/${PROJECT}/milestones/f4000000-0000-4000-8000-0000000000a3`,
      '/projects/f4000000-0000-4000-8000-000000000004',
      '/projects/f4000000-0000-4000-8000-000000000004/milestones/f4000000-0000-4000-8000-0000000000b1',
    ]);
    expect(el.querySelector('phase')).toBeNull();
    expect(text(row(ID(1)).querySelector('.pdep-text'))).toBe('SSO must be live before the portal opens.');
  });

  it('Add and Remove follow canAdd / canDelete and Projects.Edit', async () => {
    await render(managerList());
    expect(el.querySelector('#pdep-add-btn')).not.toBeNull();
    expect(rows().filter(r => r.querySelector('[id^="pdep-delete-"]')).map(r => r.id))
      .toEqual([`pdep-${ID(1)}`, `pdep-${ID(2)}`, `pdep-${ID(4)}`]);   // not the "needed by" row (another project's)
  });

  it('without Projects.Edit there is no Add and no Remove, whatever the flags', async () => {
    await render(managerList(), ['Projects.View']);
    expect(el.querySelector('#pdep-add-btn')).toBeNull();
    expect(el.querySelector('[id^="pdep-delete-"]')).toBeNull();
    expect(rows().length).toBe(4);
  });

  it('a viewer reads the same rows with no controls', async () => {
    await render(viewerList());
    expect(rows().length).toBe(4);
    expect(el.querySelector('#pdep-add-btn')).toBeNull();
    expect(el.querySelector('[id^="pdep-delete-"]')).toBeNull();
    expect(el.querySelector('.pdep-note')).toBeNull();
  });

  it('a manager of a closed project reads why nothing can be added or removed', async () => {
    await render(closedList());
    expect(text(el.querySelector('.pdep-note'))).toBe('This project is completed: dependencies cannot be added or removed.');
    expect(el.querySelector('#pdep-add-btn')).toBeNull();
    expect(el.querySelector('[id^="pdep-delete-"]')).toBeNull();
  });

  it('says so when there are none, and how to add one when the caller may', async () => {
    await render(emptyList());
    expect(text(el.querySelector('.pdep-empty'))).toContain('No dependencies.');
    expect(text(el.querySelector('.pdep-empty'))).toContain('Add one when');
  });

  it('without Projects.View it shows nothing and asks for nothing', async () => {
    await render(managerList(), []);
    expect(svc.list).not.toHaveBeenCalled();
    expect(el.querySelector('section')).toBeNull();
  });

  it('a failed load offers Try again', async () => {
    svc.list.and.returnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    await render(null);
    expect(text(el.querySelector('.pdep-callout'))).toContain('Dependencies could not be loaded.');
    svc.list.and.returnValue(of({ success: true, data: managerList() } as any));
    (el.querySelector('.pdep-callout button') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(rows().length).toBe(4);
  });

  it('reloads when the page bumps the token (dates changed, so did the slack)', async () => {
    await render(managerList());
    fixture.componentRef.setInput('reloadToken', '1:x');
    fixture.detectChanges();
    await fixture.whenStable();
    expect(svc.list).toHaveBeenCalledTimes(2);
  });

  describe('Add', () => {
    async function openAdd(list = managerList()): Promise<void> {
      await render(list);
      (el.querySelector('#pdep-add-btn') as HTMLButtonElement).click();
      fixture.detectChanges();
      await fixture.whenStable();
      fixture.detectChanges();
    }

    it('offers this project\'s milestones, the other projects and, with two milestones, a link inside it', async () => {
      await openAdd();
      expect(svc.candidates).toHaveBeenCalledWith(PROJECT, '');
      expect(el.querySelector('[role="dialog"]')).not.toBeNull();
      expect(optionTexts('pdep-f-successor')).toEqual([
        'The project itself (its start)',
        'MS-002 · Design sign-off (starts Jan 29, 2027)',
        'MS-003 · Build <phase> (starts Mar 9, 2027)',
      ]);
      expect(optionTexts('pdep-f-project')).toEqual([
        'Choose the project it needs',
        'PRJ-2026-044 · Identity platform',
        'PRJ-2026-047 · Vendor framework (Completed)',
        'This project — another of its milestones',
      ]);
    });

    it('with fewer than two milestones the project cannot link inside itself', async () => {
      const one = candidates();
      one.items[0].milestones = one.items[0].milestones.slice(0, 1);
      svc.candidates.and.returnValue(of({ success: true, data: one } as any));
      await openAdd();
      expect(optionTexts('pdep-f-project')).not.toContain('This project — another of its milestones');
    });

    it('lists the chosen project\'s milestones and sends only what was chosen', async () => {
      await openAdd();
      choose('pdep-f-project', 'f4000000-0000-4000-8000-000000000004');
      expect(optionTexts('pdep-f-pred-ms')).toEqual([
        'The project itself (ends Mar 31, 2027)',
        'MS-010 · Vendor contract signed (due Mar 1, 2027)',
      ]);
      choose('pdep-f-pred-ms', 'f4000000-0000-4000-8000-0000000000b1');
      choose('pdep-f-successor', 'f4000000-0000-4000-8000-0000000000a3');
      const note = el.querySelector<HTMLTextAreaElement>('#pdep-f-note')!;
      note.value = '  Contract first  ';
      note.dispatchEvent(new Event('input'));
      svc.create.and.returnValue(of({ success: true, data: created() } as any));
      (el.querySelector('.pdep-drawer button[type="submit"]') as HTMLButtonElement).click();
      fixture.detectChanges();
      expect(svc.create).toHaveBeenCalledOnceWith(PROJECT, {
        predecessorProjectId: 'f4000000-0000-4000-8000-000000000004',
        predecessorMilestoneId: 'f4000000-0000-4000-8000-0000000000b1',
        successorMilestoneId: 'f4000000-0000-4000-8000-0000000000a3',
        note: 'Contract first',
      });
      expect(toast.success).toHaveBeenCalledWith('Dependency added.');
      expect(el.querySelector('[role="dialog"]')).toBeNull();
      expect(svc.list).toHaveBeenCalledTimes(2);
    });

    it('choosing another project clears the milestone chosen in the first', async () => {
      await openAdd();
      choose('pdep-f-project', 'f4000000-0000-4000-8000-000000000004');
      choose('pdep-f-pred-ms', 'f4000000-0000-4000-8000-0000000000b1');
      choose('pdep-f-project', 'f4000000-0000-4000-8000-000000000002');
      expect(fixture.componentInstance.form().predecessorMilestoneId).toBe('');
      expect(select('pdep-f-pred-ms').value).toBe('');
    });

    it('checks what the server would refuse before sending: no project, or this project to itself', async () => {
      await openAdd();
      (el.querySelector('.pdep-drawer button[type="submit"]') as HTMLButtonElement).click();
      fixture.detectChanges();
      expect(text(el.querySelector('#pdep-problems'))).toBe(DEPENDENCY_PREDECESSOR_REQUIRED);
      choose('pdep-f-project', PROJECT);
      (el.querySelector('.pdep-drawer button[type="submit"]') as HTMLButtonElement).click();
      fixture.detectChanges();
      expect(text(el.querySelector('#pdep-problems'))).toBe(DEPENDENCY_SELF_LINK);
      expect(svc.create).not.toHaveBeenCalled();
    });

    it('inside this project a milestone cannot need itself: the chosen one is not offered again', async () => {
      await openAdd();
      choose('pdep-f-project', PROJECT);
      choose('pdep-f-successor', 'f4000000-0000-4000-8000-0000000000a3');
      expect(optionTexts('pdep-f-pred-ms')).toEqual(['Choose a milestone', 'MS-002 · Design sign-off (due Feb 26, 2027)']);
    });

    it('shows the server\'s refusal (a loop names it) in the drawer and reloads the list', async () => {
      await openAdd();
      choose('pdep-f-project', 'f4000000-0000-4000-8000-000000000004');
      const err = new HttpErrorResponse({ status: 409, error: { success: false, message: 'This would make a loop: PRJ-2026-051 → PRJ-2026-047 → PRJ-2026-051.' } });
      svc.create.and.returnValue(throwError(() => err));
      (el.querySelector('.pdep-drawer button[type="submit"]') as HTMLButtonElement).click();
      fixture.detectChanges();
      expect(text(el.querySelector('#pdep-form-error'))).toBe('This would make a loop: PRJ-2026-051 → PRJ-2026-047 → PRJ-2026-051.');
      expect(isShownHere(err)).toBeTrue();
      expect(el.querySelector('[role="dialog"]')).not.toBeNull();
      expect(svc.list).toHaveBeenCalledTimes(2);
    });

    it('searches by code or name after a pause, and says when more match', fakeAsync(() => {
      void render(managerList());
      tick();
      (el.querySelector('#pdep-add-btn') as HTMLButtonElement).click();
      fixture.detectChanges();
      tick();
      svc.candidates.calls.reset();
      svc.candidates.and.returnValue(of({ success: true, data: candidatesMore() } as any));
      const input = el.querySelector<HTMLInputElement>('#pdep-f-search')!;
      input.value = 'PRJ';
      input.dispatchEvent(new Event('input'));
      tick(200);
      expect(svc.candidates).not.toHaveBeenCalled();
      tick(150);
      fixture.detectChanges();
      expect(svc.candidates).toHaveBeenCalledOnceWith(PROJECT, 'PRJ');
      expect(text(el.querySelector('#pdep-search-help'))).toBe('More projects match than are listed — type more of the code or name.');
    }));

    it('keeps the chosen project in the list when a new search no longer finds it', async () => {
      await openAdd();
      choose('pdep-f-project', 'f4000000-0000-4000-8000-000000000004');
      fixture.componentInstance.candidates.set({ items: [candidates().items[0]], hasMore: false });
      fixture.detectChanges();
      expect(optionTexts('pdep-f-project')).toContain('PRJ-2026-047 · Vendor framework (Completed)');
      expect(select('pdep-f-project').value).toBe('f4000000-0000-4000-8000-000000000004');
    });

    it('Esc closes it', async () => {
      await openAdd();
      document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
      fixture.detectChanges();
      expect(el.querySelector('[role="dialog"]')).toBeNull();
    });
  });

  describe('Remove', () => {
    it('asks first, then removes and reloads', async () => {
      await render(managerList());
      (el.querySelector(`#pdep-delete-${ID(2)}`) as HTMLButtonElement).click();
      fixture.detectChanges();
      expect(dialog().opened).toBe(1);
      expect(fixture.componentInstance.deleteMessage())
        .toBe('Remove the dependency "milestone MS-003 Build <phase> needs PRJ-2026-047 Vendor framework · MS-010 Vendor contract signed"? No date changes; it can be added again.');
      svc.delete.and.returnValue(of(undefined));
      dialog().confirmed.emit(true);
      fixture.detectChanges();
      expect(svc.delete).toHaveBeenCalledOnceWith(PROJECT, ID(2));
      expect(toast.success).toHaveBeenCalledWith('Dependency removed.');
      expect(svc.list).toHaveBeenCalledTimes(2);
    });

    it('Cancel removes nothing', async () => {
      await render(managerList());
      (el.querySelector(`#pdep-delete-${ID(1)}`) as HTMLButtonElement).click();
      dialog().confirmed.emit(false);
      fixture.detectChanges();
      expect(svc.delete).not.toHaveBeenCalled();
    });

    it('a dependency already gone is said, and the list reloads', async () => {
      await render(managerList());
      (el.querySelector(`#pdep-delete-${ID(1)}`) as HTMLButtonElement).click();
      svc.delete.and.returnValue(throwError(() => new HttpErrorResponse({ status: 404, error: { success: false, message: 'Dependency not found.' } })));
      dialog().confirmed.emit(true);
      fixture.detectChanges();
      expect(toast.error).toHaveBeenCalledWith('Dependency not found.');
      expect(svc.list).toHaveBeenCalledTimes(2);
    });
  });
});
