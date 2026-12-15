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
import { SIDEBAR_BREAKPOINTS, SidebarLayout } from '../app/shared/ui/sidebar-shell/sidebar-shell';

/** Fakes the CDK BreakpointObserver (jsdom has no `matchMedia`) for a given sidebar layout. */
export function fakeBreakpoints(layout: SidebarLayout): Provider {
  const state: BreakpointState = {
    matches: layout !== 'drawer',
    breakpoints: {
      [SIDEBAR_BREAKPOINTS.full]: layout === 'full',
      [SIDEBAR_BREAKPOINTS.rail]: layout !== 'drawer',
    },
  };
  return { provide: BreakpointObserver, useValue: { observe: () => of(state) } };
}

/** The real app router config, title strategy and route focus, with animations off. */
export async function createAppHarness(
  url: string,
  layout: SidebarLayout = 'drawer',
): Promise<RouterTestingHarness> {
  TestBed.configureTestingModule({
    providers: [
      provideRouter(routes),
      { provide: TitleStrategy, useClass: PageTitleStrategy },
      provideRouteFocus(),
      fakeBreakpoints(layout),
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
