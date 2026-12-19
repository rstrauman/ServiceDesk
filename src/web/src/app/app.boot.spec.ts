import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MATERIAL_ANIMATIONS } from '@angular/material/core';
import { Router, provideRouter } from '@angular/router';
import { axeViolations } from '../testing/axe';
import { ManualSchedule } from '../testing/manual-schedule';
import { USERS, WARM_UP_TIMEOUT, fakeBreakpoints, settle, warmUp } from '../testing/shell';
import { App, BOOT_INDICATOR_DELAY_MS } from './app';
import { HTTP_PROVIDERS } from './app.config';
import { routes } from './app.routes';

/**
 * S2: the first load shows a boot indicator if (and only if) it takes longer than the delay.
 * Time is driven by a manual `SCHEDULE`, so the result doesn't depend on how fast the machine is.
 */
describe('App boot indicator', () => {
  let fixture: ComponentFixture<App>;
  let http: HttpTestingController;
  let clock: ManualSchedule;

  beforeAll(warmUp, WARM_UP_TIMEOUT);

  beforeEach(() => {
    clock = new ManualSchedule();
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        HTTP_PROVIDERS,
        provideHttpClientTesting(),
        fakeBreakpoints('full'),
        { provide: MATERIAL_ANIMATIONS, useValue: { animationsDisabled: true } },
        clock.provider,
      ],
    });
    fixture = TestBed.createComponent(App);
    http = TestBed.inject(HttpTestingController);
    void TestBed.inject(Router).navigateByUrl('/workspace'); // the guard asks /me
  });

  afterEach(() => http.verify());

  const root = () => fixture.nativeElement as HTMLElement;
  const label = () => root().querySelector('.boot .label')?.textContent?.trim();

  it('schedules one timer for the delay', async () => {
    expect(clock.scheduled.map((s) => s.ms)).toEqual([BOOT_INDICATOR_DELAY_MS]);
    await settle();
    http.expectOne('/api/auth/me').flush(USERS.agent);
    await fixture.whenStable();
  });

  it('appears once the delay passes while /me is slow, in a polite status, and goes when ready', async () => {
    await settle();
    fixture.detectChanges();
    const me = http.expectOne('/api/auth/me');
    // The status region exists from the start, empty, so the later text is announced.
    expect(root().querySelector('.boot')?.getAttribute('role')).toBe('status');
    expect(label()).toBeUndefined();

    clock.advance(BOOT_INDICATOR_DELAY_MS - 1);
    fixture.detectChanges();
    expect(label()).toBeUndefined(); // not yet

    clock.advance(BOOT_INDICATOR_DELAY_MS);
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

  it('never appears when /me answers before the delay', async () => {
    await settle();
    http.expectOne('/api/auth/me').flush(USERS.agent);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root().querySelector('.boot')).toBeNull();
    expect(clock.scheduled[0].cancelled).toBe(true);

    // Even if the delay "passes" afterwards, the cancelled timer doesn't fire.
    clock.advance(BOOT_INDICATOR_DELAY_MS);
    fixture.detectChanges();
    expect(clock.scheduled[0].ran).toBe(false);
    expect(root().querySelector('.boot')).toBeNull();
    expect(label()).toBeUndefined();
  });
});
