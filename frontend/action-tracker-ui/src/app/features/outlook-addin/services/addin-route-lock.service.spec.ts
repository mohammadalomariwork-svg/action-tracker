import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { AddinNavigator } from './addin-navigator.service';
import { AddinRouteLock, isPaneUrl } from './addin-route-lock.service';

@Component({ standalone: true, template: '' })
class Blank {}

describe('AddinRouteLock and AddinNavigator (WO-2026-13 O-3)', () => {
  let router: Router;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'outlook-addin', component: Blank, children: [{ path: '**', component: Blank }] },
          { path: '**', component: Blank },
        ]),
      ],
    });
    router = TestBed.inject(Router);
  });

  it('isPaneUrl: only /outlook-addin and below', () => {
    for (const url of ['/outlook-addin', '/outlook-addin/', '/outlook-addin/sign-in', '/outlook-addin?x=1', '/outlook-addin#a']) {
      expect(isPaneUrl(url)).withContext(url).toBeTrue();
    }
    for (const url of ['/', '/login', '/outlook-addins', '/dashboard/outlook-addin', '/outlook-addin-x']) {
      expect(isPaneUrl(url)).withContext(url).toBeFalse();
    }
  });

  it('turns a move to /login (the shared logout) into the pane\'s sign-in screen', async () => {
    TestBed.inject(AddinRouteLock).start();
    await router.navigateByUrl('/outlook-addin/home');
    await router.navigate(['/login']);
    await new Promise(r => setTimeout(r));
    expect(router.url).toBe('/outlook-addin/sign-in');
  });

  it('leaves moves inside the pane alone, and starts once', async () => {
    const lock = TestBed.inject(AddinRouteLock);
    lock.start();
    lock.start();
    const spy = spyOn(router, 'navigateByUrl').and.callThrough();
    await router.navigateByUrl('/outlook-addin/no-access');
    expect(router.url).toBe('/outlook-addin/no-access');
    expect(spy).toHaveBeenCalledTimes(1);
  });

  it('the navigator carries the sentence and Try again, and replaces the history entry', async () => {
    const nav = TestBed.inject(AddinNavigator);
    const spy = spyOn(router, 'navigate').and.callThrough();
    await nav.go({ screen: 'start', message: 'Down.', retry: true });
    expect(spy).toHaveBeenCalledWith(['/outlook-addin'], { replaceUrl: true });
    expect(nav.message()).toBe('Down.');
    expect(nav.retry()).toBeTrue();
    await nav.go({ screen: 'no-access' });
    expect(router.url).toBe('/outlook-addin/no-access');
    expect(nav.message()).toBeNull();
    expect(nav.retry()).toBeFalse();
    nav.go({ screen: 'sign-in', message: 'x' });
    nav.clear();
    expect(nav.message()).toBeNull();
  });
});
