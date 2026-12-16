import { BreakpointObserver, BreakpointState } from '@angular/cdk/layout';
import { Provider } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MATERIAL_ANIMATIONS } from '@angular/material/core';
import { provideRouter, TitleStrategy } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { of } from 'rxjs';
import { routes } from '../app/app.routes';
import { provideRouteFocus } from '../app/core/a11y/route-focus';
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

/** The real app router config, title strategy and route focus, with animations off. */
export async function createAppHarness(
  url: string,
  viewport: Viewport = 'drawer',
): Promise<RouterTestingHarness> {
  TestBed.configureTestingModule({
    providers: [
      provideRouter(routes),
      { provide: TitleStrategy, useClass: PageTitleStrategy },
      provideRouteFocus(),
      fakeBreakpoints(viewport),
      { provide: MATERIAL_ANIMATIONS, useValue: { animationsDisabled: true } },
    ],
  });
  const harness = await RouterTestingHarness.create();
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
