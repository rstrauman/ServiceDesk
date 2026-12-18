import { provideHttpClient, withInterceptors, withXsrfConfiguration } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter, TitleStrategy, withInMemoryScrolling } from '@angular/router';
import { routes } from './app.routes';
import { provideRouteFocus } from './core/a11y/route-focus';
import { XSRF_COOKIE_NAME, XSRF_HEADER_NAME } from './core/http/http-context';
import { antiforgeryRetryInterceptor, authInterceptor } from './core/http/interceptors';
import { PageTitleStrategy } from './core/routing/page-title-strategy';

/**
 * HTTP setup shared by the app and its tests.
 * - API_CONTRACTS §1.2: the Host's XSRF-TOKEN cookie is echoed in X-XSRF-TOKEN on unsafe calls.
 * - Interceptors, outermost first: 401 → sign-in; then one retry on `antiforgery-failed`. (Angular's
 *   own XSRF interceptor always runs before both.)
 */
export const HTTP_PROVIDERS = provideHttpClient(
  withXsrfConfiguration({ cookieName: XSRF_COOKIE_NAME, headerName: XSRF_HEADER_NAME }),
  withInterceptors([authInterceptor, antiforgeryRetryInterceptor]),
);

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Portal: the window scrolls. New pages start at the top; Back restores the position.
    provideRouter(routes, withInMemoryScrolling({ scrollPositionRestoration: 'enabled' })),
    { provide: TitleStrategy, useClass: PageTitleStrategy },
    provideRouteFocus(),
    // The signed-in user is loaded lazily by the area guards, not here (see AuthService).
    HTTP_PROVIDERS,
  ],
};
