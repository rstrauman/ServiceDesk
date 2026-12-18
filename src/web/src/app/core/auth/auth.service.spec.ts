import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { USERS, settle } from '../../../testing/shell';
import { HTTP_PROVIDERS } from '../../app.config';
import { AuthService } from './auth.service';

describe('AuthService', () => {
  let auth: AuthService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: '**', children: [] }]),
        HTTP_PROVIDERS,
        provideHttpClientTesting(),
      ],
    });
    auth = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('starts unknown, then holds the /me user as a signal', async () => {
    expect(auth.resolved()).toBe(false);
    expect(auth.user()).toBeNull();

    const loaded = auth.load();
    const me = http.expectOne('/api/auth/me');
    expect(me.request.method).toBe('GET');
    me.flush(USERS.agentAdmin);

    expect(await loaded).toEqual(USERS.agentAdmin);
    expect(auth.resolved()).toBe(true);
    expect(auth.user()).toEqual(USERS.agentAdmin);
    expect(auth.areas()).toEqual(['workspace', 'admin']);
    expect(auth.homeUrl()).toBe('/workspace');
  });

  it('shares one /me request between concurrent callers, and does not ask again once known', async () => {
    const a = auth.load();
    const b = auth.load();
    http.expectOne('/api/auth/me').flush(USERS.requester);
    expect(await a).toEqual(USERS.requester);
    expect(await b).toEqual(USERS.requester);

    expect(await auth.load()).toEqual(USERS.requester);
    http.expectNone('/api/auth/me');
  });

  it('treats 401 from /me as signed out', async () => {
    const loaded = auth.load();
    http
      .expectOne('/api/auth/me')
      .flush({ status: 401, code: 'unauthenticated' }, { status: 401, statusText: 'No' });
    expect(await loaded).toBeNull();
    expect(auth.resolved()).toBe(true);
  });

  it('does not settle the state on a network or server error, so the next guard asks again', async () => {
    const loaded = auth.load();
    http.expectOne('/api/auth/me').error(new ProgressEvent('error'), { status: 0 });
    expect(await loaded).toBeNull();
    expect(auth.resolved()).toBe(false);

    const again = auth.load();
    http.expectOne('/api/auth/me').flush(USERS.agent);
    expect(await again).toEqual(USERS.agent);
  });

  it('does not let a slow /me overwrite a newer sign-in', async () => {
    const loaded = auth.load();
    const me = http.expectOne('/api/auth/me');

    auth.login({ email: 'ada@example.com', password: 'pw', rememberMe: false }).subscribe();
    http.expectOne('/api/auth/login').flush(USERS.agent);
    me.flush({ status: 401 }, { status: 401, statusText: 'No' });

    expect(await loaded).toEqual(USERS.agent);
    expect(auth.user()).toEqual(USERS.agent);
  });

  it('login posts { email, password, rememberMe } and stores the returned user', () => {
    auth.login({ email: 'ada@example.com', password: 'secret', rememberMe: true }).subscribe();
    const req = http.expectOne('/api/auth/login');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      email: 'ada@example.com',
      password: 'secret',
      rememberMe: true,
    });
    req.flush(USERS.agent);
    expect(auth.user()).toEqual(USERS.agent);
  });

  describe('signOut', () => {
    beforeEach(() => auth.set(USERS.agent));

    it('posts logout, clears the user and goes to /login', async () => {
      const router = TestBed.inject(Router);
      await router.navigateByUrl('/workspace');
      auth.signOut().subscribe();
      const req = http.expectOne('/api/auth/logout');
      expect(req.request.method).toBe('POST');
      req.flush(null, { status: 204, statusText: 'No Content' });
      await settle();
      expect(auth.user()).toBeNull();
      expect(auth.resolved()).toBe(true);
      expect(router.url).toBe('/login');
    });

    it('treats 401 (session already gone) as signed out', () => {
      auth.signOut().subscribe();
      http.expectOne('/api/auth/logout').flush(null, { status: 401, statusText: 'No' });
      expect(auth.user()).toBeNull();
    });

    it('keeps the user and reports other failures, since the session may still be valid', () => {
      let failed = false;
      auth.signOut().subscribe({ error: () => (failed = true) });
      http
        .expectOne('/api/auth/logout')
        .flush({ status: 500, code: 'server-error' }, { status: 500, statusText: 'Error' });
      expect(failed).toBe(true);
      expect(auth.user()).toEqual(USERS.agent);
    });
  });
});
