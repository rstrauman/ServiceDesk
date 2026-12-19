import { BreakpointObserver, BreakpointState } from '@angular/cdk/layout';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { Provider } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MATERIAL_ANIMATIONS } from '@angular/material/core';
import { provideRouter, TitleStrategy } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { of } from 'rxjs';
import { HTTP_PROVIDERS } from '../app/app.config';
import { routes } from '../app/app.routes';
import { axeViolations } from './axe';
import { provideRouteFocus } from '../app/core/a11y/route-focus';
import { areaOfUrl } from '../app/core/auth/areas';
import { AuthService } from '../app/core/auth/auth.service';
import { CurrentUser } from '../app/core/auth/current-user';
import { PageTitleStrategy } from '../app/core/routing/page-title-strategy';
import { SidebarLayout } from '../app/shared/ui/sidebar-shell/sidebar-shell';

/** Test viewports: the sidebar layouts at 1440, 1024 and 800 px, plus a 360 px phone. */
export type Viewport = SidebarLayout | 'phone';

const VIEWPORT_WIDTHS: Record<Viewport, number> = {
  full: 1440,
  rail: 1024,
  drawer: 800,
  phone: 360,
};

/** Evaluates `(min-width: Npx)` / `(max-width: Npx)` queries against a fixed width. */
function matchesWidth(query: string, width: number): boolean {
  const parts = [...query.matchAll(/\((min|max)-width:\s*([\d.]+)px\)/g)];
  return (
    parts.length > 0 &&
    parts.every(([, kind, value]) => (kind === 'min' ? width >= +value : width <= +value))
  );
}

/**
 * Fakes the CDK BreakpointObserver (jsdom has no `matchMedia`): every width query is answered
 * as a browser at the given viewport width would answer it.
 */
export function fakeBreakpoints(viewport: Viewport): Provider {
  const width = VIEWPORT_WIDTHS[viewport];
  const observe = (value: string | readonly string[]) => {
    const queries = typeof value === 'string' ? [value] : [...value];
    const breakpoints = Object.fromEntries(queries.map((q) => [q, matchesWidth(q, width)]));
    const state: BreakpointState = {
      matches: Object.values(breakpoints).some(Boolean),
      breakpoints,
    };
    return of(state);
  };
  return { provide: BreakpointObserver, useValue: { observe } };
}

/** Test users (ids are fixed GUIDs; emails use the reserved example.com domain). */
export const USERS = {
  requester: user('requester', [], 'Riya Requester'),
  agent: user('staff', ['Agent'], 'Ada Agent'),
  teamLead: user('staff', ['TeamLead'], 'Theo Lead'),
  admin: user('staff', ['Admin'], 'Alex Admin'),
  agentAdmin: user('staff', ['Agent', 'Admin'], 'Sam Both'),
  noRole: user('staff', [], 'Nora Norole'),
} as const satisfies Record<string, CurrentUser>;

function user(kind: CurrentUser['kind'], roles: string[], displayName: string): CurrentUser {
  return {
    id: '3f2504e0-4f89-41d3-9a0c-0305e82c3301',
    email: `${displayName.split(' ')[0].toLowerCase()}@example.com`,
    displayName,
    kind,
    roles,
    organizationId: kind === 'requester' ? 7 : null,
    teams: roles.length
      ? [{ id: 1, name: 'Service desk', isLead: roles.includes('TeamLead') }]
      : [],
  };
}

/** A user who may open the URL's area: a requester for the portal, Agent + Admin otherwise. */
function defaultUserFor(url: string): CurrentUser {
  return areaOfUrl(url) === 'portal' || url === '/' ? USERS.requester : USERS.agentAdmin;
}

export interface HarnessOptions {
  /**
   * Who is signed in before the first navigation. Omitted: a user who can open the URL's area.
   * `null`: signed out. `'unknown'`: nothing known yet, so guards call `GET /api/auth/me`
   * (answer it through `HttpTestingController`).
   */
  readonly user?: CurrentUser | null | 'unknown';
  /** Don't wait for the first navigation (when a test answers `/me` itself). */
  readonly noWait?: boolean;
}

/**
 * The real app router config, HTTP interceptors, title strategy and route focus, with
 * animations off and HTTP served by `HttpTestingController`.
 */
export async function createAppHarness(
  url: string,
  viewport: Viewport = 'drawer',
  options: HarnessOptions = {},
): Promise<RouterTestingHarness> {
  TestBed.configureTestingModule({
    providers: [
      provideRouter(routes),
      HTTP_PROVIDERS,
      provideHttpClientTesting(),
      { provide: TitleStrategy, useClass: PageTitleStrategy },
      provideRouteFocus(),
      fakeBreakpoints(viewport),
      { provide: MATERIAL_ANIMATIONS, useValue: { animationsDisabled: true } },
    ],
  });
  const signedIn = options.user === undefined ? defaultUserFor(url) : options.user;
  if (signedIn !== 'unknown') {
    TestBed.inject(AuthService).set(signedIn);
  }
  const harness = await RouterTestingHarness.create();
  if (options.noWait) {
    void harness.navigateByUrl(url);
    return harness;
  }
  await harness.navigateByUrl(url);
  await harness.fixture.whenStable();
  return harness;
}

export function setTheme(theme: 'light' | 'dark' | null): void {
  if (theme) {
    document.documentElement.setAttribute('data-theme', theme);
  } else {
    document.documentElement.removeAttribute('data-theme');
  }
}

export function el(harness: RouterTestingHarness): HTMLElement {
  return harness.fixture.nativeElement as HTMLElement;
}

/** A KeyboardEvent with the legacy `keyCode` set, which Material/CDK key handlers still read. */
export function key(type: 'keydown' | 'keyup', name: string, keyCode: number): KeyboardEvent {
  const event = new KeyboardEvent(type, { key: name, bubbles: true, cancelable: true });
  Object.defineProperty(event, 'keyCode', { get: () => keyCode });
  return event;
}

/**
 * Lets pending navigation work (guards, lazy routes) run without `whenStable()`, which would wait
 * for an unanswered HTTP request forever.
 */
export async function settle(rounds = 5): Promise<void> {
  for (let i = 0; i < rounds; i++) {
    await new Promise((resolve) => setTimeout(resolve, 0));
  }
}

/**
 * Generous on purpose: this hook absorbs the per-file cold start under parallel load (see below).
 */
export const WARM_UP_TIMEOUT = 60_000;

/**
 * Pays each test file's one-off costs in a `beforeAll` instead of inside its first test:
 * loading the lazy route chunks (areas and public pages, with their Material modules) and
 * axe-core's first run, which builds its rule cache. Every test file runs in its own module
 * context, so these are cold once per file; on a busy machine with many files in parallel they
 * took several seconds and pushed first tests past the 5 s test timeout.
 *
 * Use as `beforeAll(warmUp, WARM_UP_TIMEOUT)` in specs that create the app harness.
 */
export async function warmUp(): Promise<void> {
  await Promise.all([
    import('../app/portal/portal.routes'),
    import('../app/workspace/workspace.routes'),
    import('../app/admin/admin.routes'),
    import('../app/public/public.routes'),
    import('../app/shared/ui/not-found/not-found-page'),
  ]);
  const probe = document.createElement('div');
  probe.innerHTML = '<button type="button">Warm up</button>';
  document.body.appendChild(probe);
  try {
    await axeViolations(probe, ['region']);
  } finally {
    probe.remove();
  }
}
