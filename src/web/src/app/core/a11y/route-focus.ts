import {
  DOCUMENT,
  EnvironmentProviders,
  Injector,
  afterNextRender,
  inject,
  provideEnvironmentInitializer,
} from '@angular/core';
import { NavigationEnd, Router } from '@angular/router';
import { filter } from 'rxjs';

/**
 * On route change, focus moves to the page `h1` (SCREENS §7), so screen-reader users hear the new
 * page and keyboard users continue from the top of the content.
 *
 * Scrolling is not done here: the router resets the window (portal), and the sidebar shell
 * resets its own content scroller; the heading is focused with `preventScroll`.
 *
 * The first navigation (page load) is skipped: focus stays at the start of the document, so the
 * skip link is the first Tab stop.
 */
export function provideRouteFocus(): EnvironmentProviders {
  return provideEnvironmentInitializer(() => {
    const router = inject(Router);
    const document = inject(DOCUMENT);
    const injector = inject(Injector);
    let first = true;

    router.events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe(() => {
      if (first) {
        first = false;
        return;
      }
      afterNextRender({ write: () => focusMainHeading(document) }, { injector });
    });
  });
}

export function focusMainHeading(document: Document): boolean {
  const heading = document.querySelector<HTMLElement>('main h1');
  if (!heading) {
    return false;
  }
  if (!heading.hasAttribute('tabindex')) {
    heading.setAttribute('tabindex', '-1');
  }
  // Shells reset their scroll container on navigation; don't let focus scroll it again.
  heading.focus({ preventScroll: true });
  return true;
}
