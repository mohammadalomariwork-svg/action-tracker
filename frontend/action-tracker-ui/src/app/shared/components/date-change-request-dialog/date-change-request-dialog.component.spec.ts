import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { HttpErrorResponse } from '@angular/common/http';

import { DateChangeRequestDialogComponent } from './date-change-request-dialog.component';
import { WorkflowService } from '../../../services/workflow.service';
import { isShownHere } from '../../../core/http/server-reason';

// WO-2026-11 P-4b (rule 3): the date-change request for a project item.
describe('DateChangeRequestDialogComponent (WO-2026-11 P-4b)', () => {
  let fixture: ComponentFixture<DateChangeRequestDialogComponent>;
  let workflow: jasmine.SpyObj<WorkflowService>;
  let host: HTMLElement;

  beforeEach(async () => {
    workflow = jasmine.createSpyObj<WorkflowService>('WorkflowService', ['createDateChangeRequest']);
    await TestBed.configureTestingModule({
      imports: [DateChangeRequestDialogComponent],
      providers: [{ provide: WorkflowService, useValue: workflow }],
    }).compileComponents();
    fixture = TestBed.createComponent(DateChangeRequestDialogComponent);
    fixture.componentRef.setInput('actionItemId', 'A1');
    fixture.componentRef.setInput('originalStart', '2030-06-03T00:00:00Z');
    fixture.componentRef.setInput('originalEnd', '2030-06-14T00:00:00Z');
    host = fixture.nativeElement;
  });

  function open(): void {
    fixture.componentInstance.open.set(true);
    fixture.detectChanges();
  }

  it('opens as a labelled modal dialog filled with the current dates', () => {
    open();
    const dialog = host.querySelector('[role="dialog"]')!;
    expect(dialog.getAttribute('aria-modal')).toBe('true');
    expect(dialog.getAttribute('aria-labelledby')).toBe('dcr-title');
    expect(fixture.componentInstance.start()).toBe('2030-06-03');
    expect(fixture.componentInstance.end()).toBe('2030-06-14');
  });

  it('asks for a change and a reason before sending', () => {
    open();
    fixture.componentInstance.submit();
    expect(fixture.componentInstance.error()).toBe('Change at least one of the dates.');
    fixture.componentInstance.end.set('2030-06-19');
    fixture.componentInstance.submit();
    expect(fixture.componentInstance.error()).toBe('Give a reason for the request.');
    expect(workflow.createDateChangeRequest).not.toHaveBeenCalled();
  });

  it('sends the request, closes and tells the page', () => {
    workflow.createDateChangeRequest.and.returnValue(of({ success: true } as any));
    let sent = false;
    fixture.componentInstance.submitted.subscribe(() => (sent = true));
    open();
    fixture.componentInstance.end.set('2030-06-19');
    fixture.componentInstance.reason.set('  Parts are late  ');
    fixture.componentInstance.submit();
    expect(workflow.createDateChangeRequest).toHaveBeenCalledWith({
      actionItemId: 'A1', newStartDate: '2030-06-03', newDueDate: '2030-06-19', reason: 'Parts are late',
    });
    expect(sent).toBeTrue();
    expect(fixture.componentInstance.open()).toBeFalse();
  });

  it('shows the server\'s reason in the dialog and keeps the toast away', () => {
    const err = new HttpErrorResponse({ status: 409, error: { message: 'A pending date change request already exists for this action item.' } });
    workflow.createDateChangeRequest.and.returnValue(throwError(() => err));
    open();
    fixture.componentInstance.end.set('2030-06-19');
    fixture.componentInstance.reason.set('r');
    fixture.componentInstance.submit();
    fixture.detectChanges();
    expect(host.querySelector('.dcr__error')?.textContent).toContain('already exists');
    expect(isShownHere(err)).toBeTrue();
    expect(fixture.componentInstance.open()).toBeTrue();
  });
});
