import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { createAppHarness, settle, USERS, WARM_UP_TIMEOUT, warmUp } from '../../../testing/shell';
import { HTTP_PROVIDERS } from '../../app.config';
import { AuthService } from '../auth/auth.service';

const ANTIFORGERY = {
  type: '/problems/antiforgery-failed',
  title: 'Antiforgery validation failed.',
  status: 400,
  code: 'antiforgery-failed',
};
const UNAUTHENTICATED = { status: 401, code: 'unauthenticated', title: 'Sign in.' };

function setXsrfCookie(value: string | null): void {
  document.cookie =
    value === null
      ? 'XSRF-TOKEN=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/'
      : `XSRF-TOKEN=${value}; path=/`;
}

// Cold start (lazy chunks, axe) is paid here, not in the first test: see warmUp().
beforeAll(warmUp, WARM_UP_TIMEOUT);

describe('authInterceptor (401 → sign-in, SCREENS §5)', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('clears the user and goes to /login?returnUrl=<current URL> on a 401', async () => {
    const harness = await createAppHarness('/workspace/queues/mine?status=open', 'full');
    const auth = TestBed.inject(AuthService);
    const errors: unknown[] = [];

    TestBed.inject(HttpClient)
      .get('/api/tickets')
      .subscribe({ error: (e: unknown) => errors.push(e) });
    TestBed.inject(HttpTestingController)
      .expectOne('/api/tickets')
      .flush(UNAUTHENTICATED, { status: 401, statusText: 'Unauthorized' });
    await harness.fixture.whenStable();

    expect(auth.user()).toBeNull();
    expect(auth.sessionExpired()).toBe(true);
    const router = TestBed.inject(Router);
    expect(router.url).toBe('/login?returnUrl=%2Fworkspace%2Fqueues%2Fmine%3Fstatus%3Dopen');
    // The caller still gets the error.
    expect((errors[0] as HttpErrorResponse).status).toBe(401);
    // The sign-in page says why (SCREENS §5).
    expect(harness.fixture.nativeElement.querySelector('.messages')?.textContent).toContain(
      'Your session expired',
    );
  });

  it('leaves a 401 from login to the sign-in form', async () => {
    const harness = await createAppHarness('/workspace', 'full');
    const auth = TestBed.inject(AuthService);

    auth.login({ email: 'a@example.com', password: 'wrong', rememberMe: false }).subscribe({
      error: () => undefined,
    });
    TestBed.inject(HttpTestingController)
      .expectOne('/api/auth/login')
      .flush({ status: 401, code: 'invalid-credentials' }, { status: 401, statusText: 'No' });
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/workspace');
    expect(auth.user()).toEqual(USERS.agentAdmin);
  });

  it('treats a 401 from the /me bootstrap as "signed out", without a session notice', async () => {
    const harness = await createAppHarness('/portal/tickets', 'drawer', {
      user: 'unknown',
      noWait: true,
    });
    await settle();
    TestBed.inject(HttpTestingController)
      .expectOne('/api/auth/me')
      .flush(UNAUTHENTICATED, { status: 401, statusText: 'No' });
    await harness.fixture.whenStable();
    const auth = TestBed.inject(AuthService);
    expect(auth.resolved()).toBe(true);
    expect(auth.user()).toBeNull();
    expect(auth.sessionExpired()).toBe(false);
    expect(TestBed.inject(Router).url).toBe('/login?returnUrl=%2Fportal%2Ftickets');
  });

  it('ignores non-API calls and non-401 errors', async () => {
    const harness = await createAppHarness('/workspace', 'full');
    const http = TestBed.inject(HttpTestingController);
    const client = TestBed.inject(HttpClient);
    client.get('/assets/x.json').subscribe({ error: () => undefined });
    http.expectOne('/assets/x.json').flush('', { status: 401, statusText: 'No' });
    client.get('/api/tickets').subscribe({ error: () => undefined });
    http.expectOne('/api/tickets').flush({ code: 'forbidden' }, { status: 403, statusText: 'No' });
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/workspace');
    expect(TestBed.inject(AuthService).user()).not.toBeNull();
  });
});

describe('antiforgeryRetryInterceptor (400 antiforgery-failed → one retry)', () => {
  let http: HttpTestingController;
  let client: HttpClient;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), HTTP_PROVIDERS, provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    client = TestBed.inject(HttpClient);
    setXsrfCookie('stale-token');
  });

  afterEach(() => {
    setXsrfCookie(null);
    http.verify();
  });

  function post() {
    const result: { value?: unknown; error?: HttpErrorResponse } = {};
    client.post('/api/tickets', { title: 'Printer' }).subscribe({
      next: (value) => (result.value = value),
      error: (error: HttpErrorResponse) => (result.error = error),
    });
    return result;
  }

  it('fetches a fresh token via GET /api/auth/me, then retries once with it', () => {
    const result = post();

    const first = http.expectOne({ method: 'POST', url: '/api/tickets' });
    expect(first.request.headers.get('X-XSRF-TOKEN')).toBe('stale-token');
    first.flush(ANTIFORGERY, { status: 400, statusText: 'Bad Request' });

    // The Host reissues the cookie on the GET; a 401 (signed out) is fine for this purpose.
    const refresh = http.expectOne({ method: 'GET', url: '/api/auth/me' });
    setXsrfCookie('fresh-token');
    refresh.flush(UNAUTHENTICATED, { status: 401, statusText: 'Unauthorized' });

    const retry = http.expectOne({ method: 'POST', url: '/api/tickets' });
    expect(retry.request.headers.get('X-XSRF-TOKEN')).toBe('fresh-token');
    expect(retry.request.body).toEqual({ title: 'Printer' });
    retry.flush({ number: 1001 });

    expect(result.value).toEqual({ number: 1001 });
    expect(result.error).toBeUndefined();
  });

  it('never retries a second time: a second failure goes to the caller', () => {
    const result = post();

    http
      .expectOne({ method: 'POST', url: '/api/tickets' })
      .flush(ANTIFORGERY, { status: 400, statusText: 'Bad Request' });
    setXsrfCookie('fresh-token');
    http.expectOne('/api/auth/me').flush(USERS.agent);
    http
      .expectOne({ method: 'POST', url: '/api/tickets' })
      .flush(ANTIFORGERY, { status: 400, statusText: 'Bad Request' });

    // No third POST and no second token refresh.
    http.expectNone('/api/tickets');
    http.expectNone('/api/auth/me');
    expect(result.error?.status).toBe(400);
    expect(result.error?.error).toEqual(ANTIFORGERY);
  });

  it('does not retry other 400s', () => {
    const result = post();
    http
      .expectOne('/api/tickets')
      .flush({ status: 400, code: 'validation', errors: {} }, { status: 400, statusText: 'Bad' });
    http.expectNone('/api/auth/me');
    expect(result.error?.status).toBe(400);
  });

  it('surfaces the network failure if the token refresh gets no response', () => {
    const result = post();
    http.expectOne('/api/tickets').flush(ANTIFORGERY, { status: 400, statusText: 'Bad Request' });
    http.expectOne('/api/auth/me').error(new ProgressEvent('error'), { status: 0 });
    http.expectNone('/api/tickets');
    expect(result.error?.status).toBe(0);
  });

  it('a retried request that then gets 401 still triggers the sign-in redirect path', () => {
    const auth = TestBed.inject(AuthService);
    auth.set(USERS.agent);
    const result = post();
    http.expectOne('/api/tickets').flush(ANTIFORGERY, { status: 400, statusText: 'Bad' });
    http.expectOne('/api/auth/me').flush(USERS.agent);
    http.expectOne('/api/tickets').flush(UNAUTHENTICATED, { status: 401, statusText: 'No' });
    expect(result.error?.status).toBe(401);
    expect(auth.user()).toBeNull();
  });
});
