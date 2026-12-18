import { HttpContextToken } from '@angular/common/http';

/** API_CONTRACTS §1.2: the Host's readable cookie, echoed back in a header on unsafe calls. */
export const XSRF_COOKIE_NAME = 'XSRF-TOKEN';
export const XSRF_HEADER_NAME = 'X-XSRF-TOKEN';

/**
 * Set on calls that handle `401` themselves, so the auth interceptor doesn't redirect to sign-in:
 * the `/me` bootstrap (401 just means "signed out"), login (401 is a wrong password) and logout.
 */
export const SKIP_AUTH_REDIRECT = new HttpContextToken<boolean>(() => false);

/** Set on the one retry after `400 antiforgery-failed`, so it is never retried again. */
export const XSRF_RETRIED = new HttpContextToken<boolean>(() => false);
