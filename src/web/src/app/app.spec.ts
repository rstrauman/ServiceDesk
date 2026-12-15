import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AdminHome } from './admin/admin-home';
import { routes } from './app.routes';
import { PortalHome } from './portal/portal-home';
import { WorkspaceHome } from './workspace/workspace-home';

describe('app routes', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter(routes)] });
  });

  it('redirects / to /portal', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/', PortalHome);
    expect(TestBed.inject(Router).url).toBe('/portal');
  });

  const areas: [string, Type<unknown>, string][] = [
    ['/portal', PortalHome, 'Portal'],
    ['/workspace', WorkspaceHome, 'Workspace'],
    ['/admin', AdminHome, 'Admin'],
  ];

  it.each(areas)('%s lazy-loads its placeholder page', async (url, component, heading) => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(url, component);
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe(heading);
  });
});
