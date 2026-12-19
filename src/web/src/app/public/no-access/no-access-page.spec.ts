import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { Router } from '@angular/router';
import { axeViolations } from '../../../testing/axe';
import {
  USERS,
  Viewport,
  createAppHarness,
  el,
  setTheme,
  settle,
  WARM_UP_TIMEOUT,
  warmUp,
} from '../../../testing/shell';
import { AuthService } from '../../core/auth/auth.service';

const text = (e: Element | null | undefined) => e?.textContent?.replace(/\s+/g, ' ').trim();

async function open(viewport: Viewport = 'drawer') {
  const harness = await createAppHarness('/no-access', viewport, { user: USERS.noRole });
  return { harness, root: el(harness), http: TestBed.inject(HttpTestingController) };
}

// Cold start (lazy chunks, axe) is paid here, not in the first test: see warmUp().
beforeAll(warmUp, WARM_UP_TIMEOUT);

describe('P-8 NoAccessPage (/no-access, D-051)', () => {
  afterEach(() => {
    setTheme(null);
    TestBed.inject(HttpTestingController).verify();
  });

  it('explains the situation in the public layout', async () => {
    const { root } = await open();
    expect(text(root.querySelector('main h1'))).toBe('No access yet');
    expect(text(root.querySelector('main .intro'))).toBe(
      "Your account doesn't have access to any area yet. Ask your administrator to assign a role.",
    );
    expect(TestBed.inject(Title).getTitle()).toBe('No access yet · ServiceDesk');
    expect(root.querySelector('a.sd-skip-link')).not.toBeNull();
    expect(root.querySelector('header')?.textContent).toContain('ServiceDesk');
    expect(text(root.querySelector('main button'))).toBe('Sign out');
  });

  it('Sign out posts logout, clears the user and goes to /login', async () => {
    const { harness, root, http } = await open();
    (root.querySelector('main button') as HTMLButtonElement).click();
    const req = http.expectOne('/api/auth/logout');
    expect(req.request.method).toBe('POST');
    req.flush(null, { status: 204, statusText: 'No Content' });
    await harness.fixture.whenStable();
    await settle();
    expect(TestBed.inject(AuthService).user()).toBeNull();
    expect(TestBed.inject(Router).url).toBe('/login');
    expect(text(el(harness).querySelector('main h1'))).toBe('Sign in');
  });

  it('keeps the user and shows the problem, focused, if sign-out fails; Retry tries again', async () => {
    const { harness, root, http } = await open();
    const button = root.querySelector('main button') as HTMLButtonElement;
    button.click();
    http.expectOne('/api/auth/logout').error(new ProgressEvent('error'), { status: 0 });
    await harness.fixture.whenStable();

    expect(TestBed.inject(AuthService).user()).toEqual(USERS.noRole);
    const group = root.querySelector('.messages') as HTMLElement;
    expect(group.getAttribute('aria-label')).toBe('Sign-out problem');
    expect(document.activeElement).toBe(group);
    expect(text(group.querySelector('.message'))).toBe(
      "Can't reach ServiceDesk. Check your connection and try again.",
    );

    (group.querySelector('button') as HTMLButtonElement).click();
    expect(document.activeElement).toBe(button);
    http.expectOne('/api/auth/logout').flush(null, { status: 204, statusText: 'No Content' });
    await harness.fixture.whenStable();
    await settle();
    expect(TestBed.inject(Router).url).toBe('/login');
  });

  // Same DOM at every width (only CSS changes), so one viewport per theme.
  it.each(['light', 'dark'] as const)('has no axe violations (%s)', async (theme) => {
    setTheme(theme);
    await open('phone');
    expect(await axeViolations()).toEqual([]);
  });
});
