import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Observable, Subject, of } from 'rxjs';

import { CurrentOwnerOrgUnit, OwnerOrgUnitSelectComponent } from './owner-org-unit-select.component';
import { ProjectOrgUnitService } from '../../../services/project-org-unit.service';
import { ProjectOrgUnitOption } from '../../../models/project-org-unit-option.model';
import { f6 } from '../../testing/f6-fixtures';

@Component({
  standalone: true,
  imports: [ReactiveFormsModule, OwnerOrgUnitSelectComponent],
  template: `<app-owner-org-unit-select inputId="oouTest" [formControl]="control" [current]="current()" />`,
})
class HostComponent {
  readonly control = new FormControl<string | null>(null);
  readonly current = signal<CurrentOwnerOrgUnit | null>(null);
}

// WO-2026-12 F-6 step 2 (AM-1): the "Owning org unit" field of the project forms — None plus every live org unit
// indented by depth, the project's current unit kept when it is no longer offered, and a list that failed to load.
describe('OwnerOrgUnitSelectComponent (WO-2026-12 F-6)', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;

  async function render(options: Observable<ProjectOrgUnitOption[] | null>, current: CurrentOwnerOrgUnit | null = null,
    value: string | null = null): Promise<HTMLElement> {
    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [{ provide: ProjectOrgUnitService, useValue: { options: () => options } }],
    }).compileComponents();
    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
    host.current.set(current);
    host.control.setValue(value);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  function select(el: HTMLElement): HTMLSelectElement {
    return el.querySelector<HTMLSelectElement>('#oouTest')!;
  }

  function texts(el: HTMLElement): string[] {
    return Array.from(select(el).options).map(o => o.textContent!);
  }

  it('offers None and every org unit, indented by depth, with its code; the label names the field', async () => {
    const el = await render(of(f6().orgUnits));

    expect(el.querySelector('label[for="oouTest"]')!.textContent!.trim()).toBe('Owning org unit');
    expect(texts(el)).toEqual([
      'None',
      'Khalifa University (OC-1)',
      '   └ Office of the President (OC-2)',
      '   └ Digital Services (OC-7)',
      '      └ Enterprise <Applications>',
    ]);
    expect(select(el).value).toBe('');
    expect(select(el).getAttribute('aria-describedby')).toBe('oouTest-hint');
    expect(el.querySelector('#oouTest-hint')!.textContent).toContain('without one it counts as "Other"');
  });

  it('shows the form value, in any case, and writes the chosen id or null back', async () => {
    const units = f6().orgUnits;
    const el = await render(of(units), null, units[2].id.toUpperCase());
    expect(select(el).selectedOptions[0].textContent).toContain('Digital Services');

    select(el).value = units[1].id;
    select(el).dispatchEvent(new Event('change'));
    expect(host.control.value).toBe(units[1].id);

    select(el).value = '';
    select(el).dispatchEvent(new Event('change'));
    expect(host.control.value).toBeNull();
  });

  it("keeps the project's current unit when it is no longer in the list", async () => {
    const removed = f6().projectOwnerRemoved;
    let el = await render(of(f6().orgUnits), { id: removed.ownerOrgUnitId, name: 'Old Directorate' }, removed.ownerOrgUnitId!);
    expect(texts(el)[1]).toBe('Old Directorate (no longer in the list)');
    expect(select(el).value).toBe(removed.ownerOrgUnitId!);

    TestBed.resetTestingModule();
    el = await render(of(f6().orgUnits), { id: removed.ownerOrgUnitId, name: null }, removed.ownerOrgUnitId!);
    expect(texts(el)[1]).withContext('the response names no removed unit').toBe('Current org unit (no longer in the list)');
  });

  it('keeps the current unit and says so when the list could not be loaded', async () => {
    const owned = f6().projectOwned;
    const el = await render(of(null), { id: owned.ownerOrgUnitId, name: owned.ownerOrgUnitName }, owned.ownerOrgUnitId!);

    expect(texts(el)).toEqual(['None', 'Digital Services']);
    expect(select(el).value).toBe(owned.ownerOrgUnitId!);
    expect(el.querySelector('#oouTest-hint')!.textContent).toContain('The org units could not be loaded. The current one is kept.');
  });

  it('shows the current unit while the list is loading, without the "no longer" note', async () => {
    const pending = new Subject<ProjectOrgUnitOption[] | null>();
    const owned = f6().projectOwned;
    const el = await render(pending, { id: owned.ownerOrgUnitId, name: owned.ownerOrgUnitName }, owned.ownerOrgUnitId!);
    expect(texts(el)).toEqual(['None', 'Digital Services']);

    pending.next(f6().orgUnits);
    fixture.detectChanges();
    expect(texts(el).length).withContext('the loaded list holds it: no extra entry').toBe(5);
    expect(select(el).selectedOptions[0].textContent).toContain('Digital Services (OC-7)');
  });

  it('follows the form control being disabled', async () => {
    const el = await render(of(f6().orgUnits));
    host.control.disable();
    fixture.detectChanges();
    expect(select(el).disabled).toBeTrue();
  });
});

describe('ProjectOrgUnitService (WO-2026-12 F-6)', () => {
  let http: HttpTestingController;
  let service: ProjectOrgUnitService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    service = TestBed.inject(ProjectOrgUnitService);
  });

  afterEach(() => http.verify());

  it('asks once and keeps the list', () => {
    const seen: Array<ProjectOrgUnitOption[] | null> = [];
    service.options().subscribe(v => seen.push(v));
    service.options().subscribe(v => seen.push(v));
    http.expectOne(r => r.url.endsWith('/projects/org-unit-options')).flush({ success: true, data: f6().orgUnits });
    service.options().subscribe(v => seen.push(v));

    expect(seen.length).toBe(3);
    expect(seen.every(v => v?.length === 4)).toBeTrue();
  });

  it('gives null when the request fails and asks again next time', () => {
    let first: ProjectOrgUnitOption[] | null | undefined;
    service.options().subscribe(v => (first = v));
    http.expectOne(r => r.url.endsWith('/projects/org-unit-options')).flush({}, { status: 500, statusText: 'Server Error' });
    expect(first).toBeNull();

    service.options().subscribe();
    http.expectOne(r => r.url.endsWith('/projects/org-unit-options')).flush({ success: true, data: [] });
  });
});
