import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { Observable, Subject, of } from 'rxjs';

import { isShownHere } from '../../../core/http/server-reason';
import { ApiResponse } from '../../../core/models/api-response.model';
import { StrategicObjectiveOption } from '../../../features/projects/models/project.models';
import { ProjectService } from '../../../features/projects/services/project.service';
import { st2 } from '../../testing/st2-fixtures';
import {
  CurrentStrategicObjective, StrategicObjectiveSelectComponent, currentObjectiveOf, objectiveGroups,
} from './strategic-objective-select.component';

@Component({
  standalone: true,
  imports: [ReactiveFormsModule, StrategicObjectiveSelectComponent],
  template: `
    <app-strategic-objective-select inputId="so" [formControl]="control"
      [workspaceId]="workspaceId()" [current]="current()" [locked]="locked()" [showErrors]="showErrors()" />`,
})
class HostComponent {
  readonly control = new FormControl<string | null>(null);
  readonly workspaceId = signal<string | null>(null);
  readonly current = signal<CurrentStrategicObjective | null>(null);
  readonly locked = signal(false);
  readonly showErrors = signal(false);
}

/**
 * WO-2026-15 ST-2 — the one "Strategic Objective" field of the four project edit screens: the objectives of the
 * workspace's linked strategies that are not archived, grouped by strategy; the project's current objective of an
 * archived strategy stays selected, marked, and is not offered again once changed.
 */
describe('StrategicObjectiveSelectComponent (WO-2026-15 ST-2)', () => {
  const F = st2();
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;
  let calls: string[];
  let answer: (workspaceId: string) => Observable<ApiResponse<StrategicObjectiveOption[]>>;

  beforeEach(() => {
    calls = [];
    answer = () => of({ success: true, data: st2().objectiveOptions } as ApiResponse<StrategicObjectiveOption[]>);
    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [{
        provide: ProjectService,
        useValue: { getStrategicObjectivesForWorkspace: (id: string) => { calls.push(id); return answer(id); } },
      }],
    });
    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
  });

  const el = () => fixture.nativeElement as HTMLElement;
  const select = () => el().querySelector('select') as HTMLSelectElement;
  const groupLabels = () => [...el().querySelectorAll('optgroup')].map(g => g.label);
  const optionTexts = () => [...el().querySelectorAll('option')].map(o => o.textContent!.trim());
  const hint = () => el().querySelector('.sos-hint')!.textContent!.replace(/\s+/g, ' ').trim();
  const error = () => el().querySelector('.invalid-feedback')?.textContent?.trim() ?? null;
  function render(setup: () => void) {
    setup();
    fixture.detectChanges();
    fixture.detectChanges();
  }
  function choose(id: string) {
    select().value = id;
    select().dispatchEvent(new Event('change'));
    fixture.detectChanges();
  }

  it('groups the objectives by strategy, in the order the server sent them, and offers none of an archived strategy', () => {
    render(() => host.workspaceId.set(F.workspaceId));
    expect(calls).toEqual([F.workspaceId]);
    expect(groupLabels()).toEqual(['Digital Strategy 2026–2028', 'Student Experience 2027–2029']);
    expect(optionTexts()).toEqual([
      '-- Select --',
      'SO-001 — Move every service online',
      'SO-002 — Retire the legacy data centre',
      'SO-001 — One front door for student services',
    ]);
    expect(select().disabled).toBeFalse();
    expect(hint()).toContain("Objectives of this workspace's strategies that are not archived");
  });

  it('a chosen objective names its strategy and reaches the form control', () => {
    render(() => host.workspaceId.set(F.workspaceId));
    choose(F.objectiveOptions[2].id);
    expect(host.control.value).toBe(F.objectiveOptions[2].id);
    expect(hint()).toContain('Strategy: Student Experience 2027–2029');
    expect(hint()).not.toContain('Archived strategy');
  });

  it("keeps the project's objective of an archived strategy selected and marked, and does not offer it again once changed", () => {
    const p = F.projectArchivedObjective;
    render(() => {
      host.workspaceId.set(p.workspaceId);
      host.current.set(currentObjectiveOf(p));
      host.control.setValue(p.strategicObjectiveId!);
    });
    expect(groupLabels()).withContext('its own group comes first').toEqual(
      ['Research Plan 2023–2025 (archived strategy)', 'Digital Strategy 2026–2028', 'Student Experience 2027–2029']);
    expect(select().value).toBe(p.strategicObjectiveId!);
    expect(select().selectedOptions[0].textContent!.trim()).toBe('Grow external research income (archived strategy)');
    expect(hint()).toContain('Strategy: Research Plan 2023–2025 Archived strategy');
    expect(hint()).toContain('once you choose another, it cannot be chosen again');
    expect(host.control.value).withContext('nothing changed on its own').toBe(p.strategicObjectiveId!);

    choose(F.objectiveOptions[0].id);
    expect(host.control.value).toBe(F.objectiveOptions[0].id);
    expect(groupLabels()).withContext('no longer offered').toEqual(['Digital Strategy 2026–2028', 'Student Experience 2027–2029']);
    expect(optionTexts().some(t => t.includes('Grow external research income'))).toBeFalse();
    choose('');
    expect(optionTexts().some(t => t.includes('Grow external research income'))).withContext('not after clearing either').toBeFalse();
  });

  it('a current objective the list offers is not repeated', () => {
    const p = F.projectActiveObjective;
    render(() => {
      host.workspaceId.set(p.workspaceId);
      host.current.set(currentObjectiveOf(p));
      host.control.setValue(p.strategicObjectiveId!);
    });
    expect(groupLabels()).toEqual(['Digital Strategy 2026–2028', 'Student Experience 2027–2029']);
    expect(optionTexts().filter(t => t.includes('Move every service online')).length).toBe(1);
    expect(hint()).toContain('Strategy: Digital Strategy 2026–2028');
  });

  it("locked (a project-role caller): reads nothing, shows the project's objective and keeps it", () => {
    const p = F.projectViaRole;
    render(() => {
      host.workspaceId.set(p.workspaceId);
      host.locked.set(true);
      host.current.set(currentObjectiveOf(p));
      host.control.setValue(p.strategicObjectiveId!);
    });
    expect(calls).withContext("the workspace's list answers 404 to them").toEqual([]);
    expect(select().disabled).toBeTrue();
    expect(select().value).toBe(p.strategicObjectiveId!);
    expect(hint()).toContain('Archived strategy');
    expect(hint()).toContain('only people who see the workspace can choose another objective');
    expect(error()).toBeNull();
  });

  it('without a workspace: asks for one first and reads nothing', () => {
    render(() => {});
    expect(calls).toEqual([]);
    expect(select().disabled).toBeTrue();
    expect(hint()).toContain('Choose the workspace first.');
  });

  it("without a workspace the project's own objective alone does not open the list", () => {
    const p = F.projectArchivedObjective;
    render(() => {
      host.current.set(currentObjectiveOf(p));
      host.control.setValue(p.strategicObjectiveId!);
    });
    expect(calls).toEqual([]);
    expect(select().options.length).withContext('the kept objective is still drawn').toBeGreaterThan(1);
    expect(select().disabled).toBeTrue();
  });

  it('reads the list again when the workspace changes', () => {
    render(() => host.workspaceId.set('ws-a'));
    answer = () => of({ success: true, data: [st2().objectiveOptions[2]] } as ApiResponse<StrategicObjectiveOption[]>);
    host.workspaceId.set('ws-b');
    fixture.detectChanges();
    expect(calls).toEqual(['ws-a', 'ws-b']);
    expect(groupLabels()).toEqual(['Student Experience 2027–2029']);
  });

  it('says so while loading, and when there is nothing to choose', () => {
    const pending = new Subject<ApiResponse<StrategicObjectiveOption[]>>();
    answer = () => pending;
    render(() => host.workspaceId.set(F.workspaceId));
    expect(hint()).toContain('Loading objectives');
    pending.next({ success: true, data: [] as StrategicObjectiveOption[] } as ApiResponse<StrategicObjectiveOption[]>);
    pending.complete();
    fixture.detectChanges();
    expect(hint()).toContain('this workspace has no linked strategy that is not archived');
    expect(select().disabled).withContext('nothing to choose').toBeTrue();
  });

  it("shows the server's reason in place when the list cannot be loaded, without a toast", () => {
    const err = new HttpErrorResponse({ status: 403, error: { success: false, message: 'Not for you.' } });
    answer = () => new Observable(s => s.error(err));
    render(() => host.workspaceId.set(F.workspaceId));
    expect(el().querySelector('[role="alert"]')!.textContent!.trim()).toBe('Not for you.');
    expect(isShownHere(err)).withContext('the interceptor stays silent').toBeTrue();
  });

  it('says "Required" once touched or when the host tried to save — never on a fresh field, never when locked', () => {
    render(() => host.workspaceId.set(F.workspaceId));
    expect(error()).toBeNull();
    select().dispatchEvent(new Event('blur'));
    fixture.detectChanges();
    expect(error()).toBe('Required for strategic projects.');
    expect(select().getAttribute('aria-invalid')).toBe('true');
    expect(select().getAttribute('aria-describedby')).toBe('so-error so-hint');
    expect(host.control.touched).withContext('the form control is told').toBeTrue();

    host.control.setValue(null);   // the host opens the drawer again
    fixture.detectChanges();
    expect(error()).withContext('a value set by the host starts afresh').toBeNull();
    host.showErrors.set(true);
    fixture.detectChanges();
    expect(error()).toBe('Required for strategic projects.');
    host.locked.set(true);
    fixture.detectChanges();
    expect(error()).toBeNull();
  });

  it('a disabled form control disables the select', () => {
    render(() => host.workspaceId.set(F.workspaceId));
    host.control.disable();
    fixture.detectChanges();
    expect(select().disabled).toBeTrue();
  });
});

describe('objectiveGroups (WO-2026-15 ST-2)', () => {
  const F = st2();
  const current = currentObjectiveOf(F.projectArchivedObjective)!;

  it('adds the current objective only while it is the value and the list does not hold it', () => {
    expect(objectiveGroups(F.objectiveOptions, current, current.id).map(g => g.key)[0]).toBe('current');
    expect(objectiveGroups(F.objectiveOptions, current, F.objectiveOptions[0].id).some(g => g.key === 'current')).toBeFalse();
    expect(objectiveGroups(F.objectiveOptions, current, null).some(g => g.key === 'current')).toBeFalse();
    const listed = { ...current, id: F.objectiveOptions[0].id };
    expect(objectiveGroups(F.objectiveOptions, listed, listed.id).some(g => g.key === 'current')).toBeFalse();
  });

  it('marks it only when its strategy is archived; a missing name still reads', () => {
    const plain = objectiveGroups(null, { ...current, planArchived: false }, current.id)[0];
    expect(plain.label).toBe('Research Plan 2023–2025');
    expect(plain.choices[0].label).toBe('Grow external research income');
    const unnamed = objectiveGroups(null, { id: 'x', statement: null }, 'x')[0];
    expect(unnamed.label).toBe('Current objective');
    expect(unnamed.choices[0].label).toBe('Current objective');
  });

  it('currentObjectiveOf maps the project response, and nothing without an objective', () => {
    expect(currentObjectiveOf(F.projectOperational)).toBeNull();
    expect(currentObjectiveOf(F.projectArchivedObjective)).toEqual({
      id: F.projectArchivedObjective.strategicObjectiveId!,
      statement: 'Grow external research income',
      planId: F.projectArchivedObjective.strategicObjectivePlanId,
      planName: 'Research Plan 2023–2025',
      planArchived: true,
    });
  });
});
