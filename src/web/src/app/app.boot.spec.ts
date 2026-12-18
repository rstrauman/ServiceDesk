import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MATERIAL_ANIMATIONS } from '@angular/material/core';
import { Router, provideRouter } from '@angular/router';
import { axeViolations } from '../testing/axe';
import { USERS, fakeBreakpoints, settle } from '../testing/shell';
import { App, BOOT_INDICATOR_DELAY_MS } from './app';
import { HTTP_PROVIDERS } from './app.config';
import { routes } from './app.routes';

const sleep = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

/** S2: the first load shows a boot indicator if (and only if) it takes longer than the delay. */
describe('App boot indicator', () => {
  let fixture: ComponentFixture<App>;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        HTTP_PROVIDERS,
        provideHttpClientTesting(),
        fakeBreakpoints('full'),
        { provide: MATERIAL_ANIMATIONS, useValue: { animationsDisabled: true } },
      ],
    });
    fixture = TestBed.createComponent(App);
    http = TestBed.inject(HttpTestingController);
    void TestBed.inject(Router).navigateByUrl('/workspace'); // the guard asks /me
  });

  afterEach(() => http.verify());

  const root = () => fixture.nativeElement as HTMLElement;
  const label = () => root().querySelector('.boot .label')?.textContent?.trim();

  it('appears after the delay while /me is slow, in a polite status, and goes when ready', async () => {
    await settle();
    fixture.detectChanges();
    const me = http.expectOne('/api/auth/me');
    // The status region exists from the start, empty, so the later text is announced.
    expect(root().querySelector('.boot')?.getAttribute('role')).toBe('status');
    expect(label()).toBeUndefined();

    await sleep(BOOT_INDICATOR_DELAY_MS + 50);
    fixture.detectChanges();
    expect(label()).toBe('Loading ServiceDesk…');
    expect(root().querySelector('.boot .spinner')?.getAttribute('aria-hidden')).toBe('true');
    expect(await axeViolations(root().querySelector('.boot') as HTMLElement, ['region'])).toEqual(
      [],
    );

    me.flush(USERS.agent);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root().querySelector('.boot')).toBeNull();
    expect(root().querySelector('app-sidebar-shell')).not.toBeNull();
  });

  it('never appears when /me answers quickly', async () => {
    await settle();
    http.expectOne('/api/auth/me').flush(USERS.agent);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root().querySelector('.boot')).toBeNull();

    await sleep(BOOT_INDICATOR_DELAY_MS + 50);
    fixture.detectChanges();
    expect(root().querySelector('.boot')).toBeNull();
    expect(label()).toBeUndefined();
  });
});
