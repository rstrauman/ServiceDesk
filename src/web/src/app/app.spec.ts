import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { Title } from '@angular/platform-browser';
import { axeViolations } from '../testing/axe';
import { createAppHarness, el, WARM_UP_TIMEOUT, warmUp } from '../testing/shell';

// Cold start (lazy chunks, axe) is paid here, not in the first test: see warmUp().
beforeAll(warmUp, WARM_UP_TIMEOUT);

describe('app routes', () => {
  it('redirects / to /portal', async () => {
    await createAppHarness('/');
    expect(TestBed.inject(Router).url).toBe('/portal');
  });

  it.each([
    ['/portal', 'Home', 'Home · Portal · ServiceDesk'],
    ['/workspace', 'Dashboard', 'Dashboard · Workspace · ServiceDesk'],
    ['/admin', 'Dashboard', 'Dashboard · Admin · ServiceDesk'],
  ])('%s lazy-loads its shell and home page', async (url, heading, title) => {
    const harness = await createAppHarness(url);
    expect(el(harness).querySelector('main h1')?.textContent).toBe(heading);
    expect(TestBed.inject(Title).getTitle()).toBe(title);
  });

  it('moves focus to the page h1 on route change, but not on first load', async () => {
    const harness = await createAppHarness('/workspace');
    expect(document.activeElement).not.toBe(el(harness).querySelector('main h1'));

    await harness.navigateByUrl('/workspace/incidents');
    await harness.fixture.whenStable();
    const h1 = el(harness).querySelector('main h1');
    expect(h1?.textContent).toBe('Incidents');
    expect(document.activeElement).toBe(h1);
  });

  it('shows a Page not found page with landmarks for unknown URLs', async () => {
    const harness = await createAppHarness('/no/such/page');
    const root = el(harness);
    expect(root.querySelector('main#main-content h1')?.textContent).toBe('Page not found');
    expect(root.querySelector('header')).not.toBeNull();
    expect(root.querySelector('a.sd-skip-link')).not.toBeNull();
    expect(TestBed.inject(Title).getTitle()).toBe('Page not found · ServiceDesk');
    expect(await axeViolations()).toEqual([]);
  });
});
