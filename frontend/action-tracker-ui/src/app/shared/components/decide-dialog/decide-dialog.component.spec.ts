import { Component, input, output } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { HttpErrorResponse } from '@angular/common/http';
import { of, throwError } from 'rxjs';

import { DecideDialogComponent } from './decide-dialog.component';
import { DocumentsSectionComponent } from '../documents-section/documents-section.component';
import { ProjectDecisionService } from '../../../services/project-decision.service';
import { ToastService } from '../../../core/services/toast.service';
import { isShownHere } from '../../../core/http/server-reason';
import { ProjectDecision } from '../../../models/project-decision.model';
import { DECISION_TEXT_REQUIRED } from '../../utils/project-decision-rules.util';
// Generated from the DTOs with the API's JSON options (apishape F3Fixtures) — not written by hand.
import F3 from '../../../features/projects/components/project-decisions/testing/api-fixtures-f3.json';

/** Records what the dialog asks of Bootstrap's modal, and fires its events like Bootstrap does. */
class FakeModal {
  static last: FakeModal | null = null;
  shown = 0;
  hidden = 0;
  disposed = false;
  constructor(readonly el: HTMLElement) { FakeModal.last = this; }
  show(): void { this.shown++; this.el.style.display = 'block'; this.el.dispatchEvent(new Event('shown.bs.modal')); }
  hide(): void {
    const hide = new Event('hide.bs.modal', { cancelable: true });
    this.el.dispatchEvent(hide);
    if (hide.defaultPrevented) return;
    this.hidden++;
    this.el.style.display = 'none';
    this.el.dispatchEvent(new Event('hidden.bs.modal'));
  }
  dispose(): void { this.disposed = true; }
}

const clone = <T>(v: unknown): T => JSON.parse(JSON.stringify(v)) as T;

/** Stand-in for the files panel (the real one loads through `DocumentService`). */
@Component({ selector: 'app-documents-section', standalone: true, template: '' })
class StubDocumentsSectionComponent {
  readonly entityType = input('');
  readonly entityId = input('');
  readonly canUpload = input(true);
  readonly canDelete = input(true);
  readonly lockedNote = input<string | null>(null);
  readonly maxFiles = input<number | null>(null);
  readonly compact = input(false);
  readonly countChange = output<number>();
}

// WO-2026-12 F-3: the shared Decide dialog (project page Decisions view, My Approvals).
describe('DecideDialogComponent (WO-2026-12 F-3)', () => {
  let fixture: ComponentFixture<DecideDialogComponent>;
  let svc: jasmine.SpyObj<ProjectDecisionService>;
  let toast: jasmine.SpyObj<ToastService>;
  let realBootstrap: unknown;
  let decided: ProjectDecision[];
  let refused: number[];
  let modal: HTMLElement;

  const decision = () => clone<ProjectDecision>(F3.managerList.items[0]);
  const text = (node: Element | null | undefined) => (node?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const q = <T extends Element>(sel: string) => modal.querySelector<T>(sel);
  const textarea = () => q<HTMLTextAreaElement>('textarea')!;
  const recordBtn = () => Array.from(modal.querySelectorAll<HTMLButtonElement>('.dd-footer button')).find(b => text(b).includes('Record'))!;

  function type(value: string): void {
    textarea().value = value;
    textarea().dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  beforeEach(async () => {
    realBootstrap = (window as any).bootstrap;
    (window as any).bootstrap = { Modal: FakeModal };
    svc = jasmine.createSpyObj<ProjectDecisionService>('ProjectDecisionService', ['decide']);
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error']);
    await TestBed.configureTestingModule({
      imports: [DecideDialogComponent],
      providers: [
        { provide: ProjectDecisionService, useValue: svc },
        { provide: ToastService, useValue: toast },
      ],
    }).overrideComponent(DecideDialogComponent, {
      remove: { imports: [DocumentsSectionComponent] },
      add: { imports: [StubDocumentsSectionComponent] },
    }).compileComponents();
    fixture = TestBed.createComponent(DecideDialogComponent);
    decided = [];
    refused = [];
    fixture.componentInstance.decided.subscribe(d => decided.push(d));
    fixture.componentInstance.refused.subscribe(s => refused.push(s));
    fixture.detectChanges();
    modal = FakeModal.last!.el;
  });

  afterEach(() => {
    fixture.destroy();
    (window as any).bootstrap = realBootstrap;
  });

  it('moves its modal to <body> and removes it again on destroy', () => {
    expect(modal.parentElement).toBe(document.body);
    expect(modal.getAttribute('role')).toBe('dialog');
    expect(modal.getAttribute('aria-labelledby')).toBe(q('.dd-title')!.id);
    fixture.destroy();
    expect(document.body.contains(modal)).toBeFalse();
    expect(FakeModal.last!.disposed).toBeTrue();
  });

  it('shows the decision as text and focuses the decision field', async () => {
    const d = decision();
    d.title = 'Use <i>cloud</i>?';
    fixture.componentInstance.open(d);
    fixture.detectChanges();
    expect(text(q('.dd-title'))).toBe('Decide DEC-001');
    expect(text(q('.dd-decision-title'))).toBe('Use <i>cloud</i>?');
    expect(q('.dd-decision-title i')).toBeNull();
    expect(text(q('.dd-what'))).toContain('Needed by 3 Dec 2026 (overdue)');
    expect(text(q('.dd-impact'))).toBe('Impact if late: Procurement misses the January window.');
    expect(document.activeElement).toBe(textarea());
  });

  it('needs a decision text, then sends it trimmed; success closes, toasts and emits', async () => {
    const d = decision();
    const trigger = document.createElement('button');
    document.body.appendChild(trigger);
    fixture.componentInstance.open(d, trigger);
    fixture.detectChanges();

    recordBtn().click();
    fixture.detectChanges();
    expect(svc.decide).not.toHaveBeenCalled();
    expect(text(q('.dd-problem'))).toBe(DECISION_TEXT_REQUIRED);
    expect(textarea().getAttribute('aria-invalid')).toBe('true');

    svc.decide.and.returnValue(of({ success: true, data: F3.decidedNow } as any));
    type('  Cloud.  ');
    expect(text(q('.dd-count'))).toBe('6 / 4000 characters');
    recordBtn().click();
    fixture.detectChanges();

    expect(svc.decide).toHaveBeenCalledOnceWith(d.projectId, d.id, 'Cloud.');
    expect(FakeModal.last!.hidden).toBe(1);
    expect(toast.success).toHaveBeenCalledWith('DEC-001 decided.');
    expect(decided.map(x => x.status)).toEqual(['decided']);
    // The host moves focus after a decision; the trigger is not refocused.
    expect(document.activeElement).not.toBe(trigger);
    trigger.remove();
  });

  it('cancel hands focus back to the trigger', () => {
    const trigger = document.createElement('button');
    document.body.appendChild(trigger);
    fixture.componentInstance.open(decision(), trigger);
    fixture.detectChanges();
    fixture.componentInstance.cancel();
    expect(document.activeElement).toBe(trigger);
    expect(decided).toEqual([]);
    trigger.remove();
  });

  it('shows a refusal in the dialog (no toast); a 409 also tells the host', () => {
    fixture.componentInstance.open(decision());
    fixture.detectChanges();
    const err = new HttpErrorResponse({ status: 409, error: { success: false, message: 'This decision has already been decided.' } });
    svc.decide.and.returnValue(throwError(() => err));
    type('Cloud.');
    recordBtn().click();
    fixture.detectChanges();

    expect(text(q('.dd-error'))).toBe('This decision has already been decided.');
    expect(q('.dd-error')!.getAttribute('role')).toBe('alert');
    expect(isShownHere(err)).toBeTrue();
    expect(refused).toEqual([409]);
    expect(FakeModal.last!.hidden).toBe(0);
    expect(toast.success).not.toHaveBeenCalled();
  });

  it('a 403 stays in the dialog without asking the host to reload', () => {
    fixture.componentInstance.open(decision());
    fixture.detectChanges();
    svc.decide.and.returnValue(throwError(() => new HttpErrorResponse({ status: 403, error: { message: 'Only the decision owner, a sponsor of the project or an Admin can decide.' } })));
    type('Cloud.');
    recordBtn().click();
    fixture.detectChanges();
    expect(text(q('.dd-error'))).toBe('Only the decision owner, a sponsor of the project or an Admin can decide.');
    expect(refused).toEqual([]);
  });

  it('lists the decision\'s files read-only when it has any (2026-12-08)', () => {
    const d = decision();
    expect(d.documentCount).toBe(1);
    fixture.componentInstance.open(d);
    fixture.detectChanges();
    const files = fixture.debugElement.query(By.directive(StubDocumentsSectionComponent))
      .componentInstance as StubDocumentsSectionComponent;
    expect([files.entityType(), files.entityId(), files.canUpload(), files.canDelete(), files.compact()])
      .toEqual(['ProjectDecision', d.id, false, false, true]);

    const none = clone<ProjectDecision>(F3.managerList.items[1]);
    expect(none.documentCount).toBe(0);
    fixture.componentInstance.open(none);
    fixture.detectChanges();
    expect(fixture.debugElement.query(By.directive(StubDocumentsSectionComponent))).toBeNull();
  });
});
