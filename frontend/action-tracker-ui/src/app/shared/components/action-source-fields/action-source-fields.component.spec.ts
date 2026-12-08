import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActionSource } from '../../../core/models/action-item.model';
import { ActionSourceFieldsComponent } from './action-source-fields.component';

// WO-2026-12 F-5: the source, reference and source date fields of the action-item forms.
describe('ActionSourceFieldsComponent (WO-2026-12 F-5)', () => {
  let fixture: ComponentFixture<ActionSourceFieldsComponent>;
  let host: HTMLElement;
  let cmp: ActionSourceFieldsComponent;

  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [ActionSourceFieldsComponent] }).compileComponents();
    fixture = TestBed.createComponent(ActionSourceFieldsComponent);
    fixture.componentRef.setInput('idPrefix', 'src');
    fixture.componentRef.setInput('today', '2026-12-08');
    cmp = fixture.componentInstance;
    host = fixture.nativeElement;
    fixture.detectChanges();
  });

  const select = () => host.querySelector<HTMLSelectElement>('#src-type')!;
  const reference = () => host.querySelector<HTMLInputElement>('#src-reference')!;
  const date = () => host.querySelector<HTMLInputElement>('#src-date')!;

  it('labels every control and starts Manual, blank, no message', () => {
    for (const id of ['src-type', 'src-reference', 'src-date']) {
      expect(host.querySelector(`label[for="${id}"]`)).withContext(id).not.toBeNull();
    }
    expect(Array.from(select().options).map(o => o.textContent?.trim()))
      .toEqual(['Manual', 'Meeting', 'E-mail', 'Project milestone']);
    expect(select().value).toBe(String(ActionSource.Manual));
    expect(reference().getAttribute('maxlength')).toBe('200');
    expect(date().max).toBe('2026-12-08');
    expect(host.querySelector('[role="alert"]')).toBeNull();
  });

  it('writes the chosen values back through the models', () => {
    select().value = String(ActionSource.Email);
    select().dispatchEvent(new Event('change'));
    reference().value = 'RE: budget';
    reference().dispatchEvent(new Event('input'));
    date().value = '2026-12-01';
    date().dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(cmp.source()).toBe(ActionSource.Email);
    expect(cmp.reference()).toBe('RE: budget');
    expect(cmp.date()).toBe('2026-12-01');
    expect(host.querySelector('#src-reference-hint')?.textContent).toContain('10 / 200');
  });

  it('shows the stored values of an item', () => {
    fixture.componentRef.setInput('source', ActionSource.Meeting);
    fixture.componentRef.setInput('reference', 'MoM 03-Nov');
    fixture.componentRef.setInput('date', '2026-11-03');
    fixture.detectChanges();
    expect(select().value).toBe(String(ActionSource.Meeting));
    expect(reference().value).toBe('MoM 03-Nov');
    expect(date().value).toBe('2026-11-03');
  });

  it('names a date after today, but not an unchanged stored one', () => {
    fixture.componentRef.setInput('date', '2026-12-09');
    fixture.detectChanges();
    expect(host.querySelector('[role="alert"]')?.textContent)
      .toContain('The source date cannot be after today (2026-12-08).');
    fixture.componentRef.setInput('originalDate', '2026-12-09');
    fixture.detectChanges();
    expect(host.querySelector('[role="alert"]')).toBeNull();
  });

  it('can be disabled as a whole', () => {
    fixture.componentRef.setInput('disabled', true);
    fixture.detectChanges();
    expect(host.querySelector('fieldset')?.disabled).toBeTrue();
  });
});
