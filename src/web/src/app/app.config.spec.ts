import { HttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { appConfig } from './app.config';

describe('appConfig XSRF', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [...appConfig.providers, provideHttpClientTesting()],
    });
    document.cookie = 'XSRF-TOKEN=token-from-host; path=/';
  });

  afterEach(() => {
    document.cookie = 'XSRF-TOKEN=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/';
    TestBed.inject(HttpTestingController).verify();
  });

  it('echoes the XSRF-TOKEN cookie in X-XSRF-TOKEN on unsafe API calls', () => {
    TestBed.inject(HttpClient).post('/api/tickets', {}).subscribe();

    const request = TestBed.inject(HttpTestingController).expectOne('/api/tickets');
    expect(request.request.headers.get('X-XSRF-TOKEN')).toBe('token-from-host');
    request.flush({});
  });

  it('does not send the header on safe calls', () => {
    TestBed.inject(HttpClient).get('/api/auth/me').subscribe();

    const request = TestBed.inject(HttpTestingController).expectOne('/api/auth/me');
    expect(request.request.headers.has('X-XSRF-TOKEN')).toBe(false);
    request.flush({});
  });
});
