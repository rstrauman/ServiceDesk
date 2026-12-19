import { inject } from '@angular/core';
import { CanActivateFn, CanMatchFn, Router, UrlSegment, UrlTree } from '@angular/router';
import { Area, areasOf, homeUrl, postLoginUrl } from './areas';
import { AuthService } from './auth.service';

/*
 * Route guards (SCREENS §1). Guards only improve the UX: the API enforces access
 * (ROLES_PERMISSIONS §5), so nothing here is a security boundary.
 */

/**
 * Area guard, used as `canMatch` so an area's lazy chunk isn't even fetched for a user who can't
 * open it. Waits for the user (one `/me` call), so no shell flashes before it is known.
 * - No session → `/login?returnUrl=<the URL being opened>`.
 * - Signed in, wrong area → the user's home area (`/no-access` for staff with no role, D-051).
 */
export function areaGuard(area: Area): CanMatchFn {
  return async (_route, segments) => {
    const auth = inject(AuthService);
    const router = inject(Router);
    const user = await auth.load();
    if (!user) {
      return router.createUrlTree(['/login'], {
        queryParams: { returnUrl: targetUrl(router, segments) },
      });
    }
    if (areasOf(user).includes(area)) {
      return true;
    }
    return router.parseUrl(homeUrl(user));
  };
}

/** `''` → the home area (`/no-access` without one), or sign-in when there is no session. */
export const homeGuard: CanActivateFn = async () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const user = await auth.load();
  return router.parseUrl(user ? homeUrl(user) : '/login');
};

/**
 * `/login` for a user already known to be signed in → the `returnUrl` (if safe and allowed) or
 * the home area. It does **not** wait for `/me`, so the sign-in page renders at once; the page
 * redirects itself if `/me` later reports a session.
 */
export const guestGuard: CanActivateFn = (route): boolean | UrlTree => {
  const auth = inject(AuthService);
  const user = auth.user();
  const target = user && postLoginUrl(user, route.queryParamMap.get('returnUrl'));
  return target ? inject(Router).parseUrl(target) : true;
};

/** The full URL being navigated to, query string included, for `returnUrl`. */
function targetUrl(router: Router, segments: readonly UrlSegment[]): string {
  const navigation = router.currentNavigation();
  if (navigation) {
    return router.serializeUrl(navigation.extractedUrl);
  }
  return '/' + segments.map((s) => s.path).join('/');
}

/**
 * P-8 `/no-access` (D-051): only for a signed-in user with no area. Anyone with an area goes to
 * their home area; a signed-out user goes to sign-in.
 */
export const noAccessGuard: CanActivateFn = async () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const user = await auth.load();
  if (!user) {
    return router.parseUrl('/login');
  }
  return areasOf(user).length === 0 ? true : router.parseUrl(homeUrl(user));
};
