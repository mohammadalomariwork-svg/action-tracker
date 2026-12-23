import { TestBed } from '@angular/core/testing';
import { DemoBannerComponent } from './demo-banner.component';
import { App } from '../../../app';
import { DEMO_MODE } from '../../../../environments/demo-mode';
import { provideRouter } from '@angular/router';

describe('DemoBannerComponent (DEMO-1)', () => {
  it('says DEMO and that nothing is sent', () => {
    const fixture = TestBed.createComponent(DemoBannerComponent);
    fixture.detectChanges();
    const note = (fixture.nativeElement as HTMLElement).querySelector('[role="note"]')!;
    expect(note.getAttribute('aria-label')).toBe('Demo system');
    expect(note.textContent).toContain('DEMO');
    expect(note.textContent).toContain('Nothing is sent.');
  });

  it('is not drawn and the title is unchanged outside the demo build', async () => {
    expect(DEMO_MODE).toBeFalse();
    await TestBed.configureTestingModule({ imports: [App], providers: [provideRouter([])] }).compileComponents();
    const before = document.title;
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).querySelector('app-demo-banner')).toBeNull();
    expect(document.title).toBe(before);
  });
});
