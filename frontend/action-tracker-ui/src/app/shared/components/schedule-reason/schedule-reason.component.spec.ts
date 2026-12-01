import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ScheduleReasonComponent } from './schedule-reason.component';
import { BaselineVarianceComponent } from '../baseline-variance/baseline-variance.component';

// WO-2026-11 P-4b: the reason field (D3) and the variance pill (rule 7).
describe('ScheduleReasonComponent (WO-2026-11 P-4b)', () => {
  let fixture: ComponentFixture<ScheduleReasonComponent>;
  let host: HTMLElement;

  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [ScheduleReasonComponent] }).compileComponents();
    fixture = TestBed.createComponent(ScheduleReasonComponent);
    fixture.componentRef.setInput('inputId', 'r1');
    host = fixture.nativeElement;
  });

  it('is optional by default and says the change is listed', () => {
    fixture.detectChanges();
    expect(host.querySelector('label')?.textContent).toContain('(optional)');
    expect(host.querySelector('#r1-note')?.textContent).toContain('Schedule changes');
    expect(host.querySelector('textarea')?.getAttribute('aria-describedby')).toBe('r1-note');
  });

  it('D3: when required, says so after a save attempt and links the message', () => {
    fixture.componentRef.setInput('required', true);
    fixture.detectChanges();
    expect(host.querySelector('[role="alert"]')).toBeNull('no message before a save attempt');
    fixture.componentRef.setInput('showErrors', true);
    fixture.detectChanges();
    const alert = host.querySelector('[role="alert"]');
    expect(alert?.textContent).toContain('the project\'s planned end moves later');
    expect(host.querySelector('textarea')?.getAttribute('aria-invalid')).toBe('true');
    expect(host.querySelector('textarea')?.getAttribute('aria-describedby')).toContain('r1-error');

    fixture.componentInstance.reason.set('Supplier late');
    fixture.detectChanges();
    expect(host.querySelector('[role="alert"]')).toBeNull();
  });
});

describe('BaselineVarianceComponent (WO-2026-11 P-4b)', () => {
  let fixture: ComponentFixture<BaselineVarianceComponent>;
  let host: HTMLElement;

  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [BaselineVarianceComponent] }).compileComponents();
    fixture = TestBed.createComponent(BaselineVarianceComponent);
    host = fixture.nativeElement;
  });

  it('shows days late against the baseline with a screen-reader suffix', () => {
    fixture.componentRef.setInput('days', 5);
    fixture.componentRef.setInput('prefix', 'Planned: ');
    fixture.detectChanges();
    const pill = host.querySelector('.bv')!;
    expect(pill.classList).toContain('bv--late');
    expect(pill.textContent?.replace(/\s+/g, ' ').trim()).toBe('Planned: 5 days late against the baseline');
  });

  it('marks a record added after approval and shows nothing without a baseline', () => {
    fixture.componentRef.setInput('addedAfterBaseline', true);
    fixture.detectChanges();
    expect(host.querySelector('.bv--added')?.textContent).toContain('Added after approval');

    fixture.componentRef.setInput('addedAfterBaseline', false);
    fixture.componentRef.setInput('days', null);
    fixture.detectChanges();
    expect(host.querySelector('.bv')).toBeNull();
  });
});
