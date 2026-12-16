import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { focusMainHeading } from '../../../core/a11y/route-focus';
import { axeViolations } from '../../../../testing/axe';
import { setTheme } from '../../../../testing/shell';
import { Breadcrumb, PageHeader } from './page-header';

@Component({
  imports: [PageHeader],
  template: `
    <main>
      <sd-page-header
        [heading]="heading()"
        [backLink]="backLink()"
        backLabel="My tickets"
        [breadcrumbs]="crumbs()"
      >
        <span sdPageHeaderNumber class="num">#1001</span>
        <button sdPageHeaderActions type="button">Reply</button>
      </sd-page-header>
    </main>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
class Host {
  readonly heading = signal('Printer on floor 3 is jammed');
  readonly backLink = signal<string | null>(null);
  readonly crumbs = signal<readonly Breadcrumb[]>([]);
}

@Component({
  imports: [PageHeader],
  template: `<main><sd-page-header heading="Users" /></main>`,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
class BareHost {}

describe('PageHeader', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideRouter([])] }));
  afterEach(() => setTheme(null));

  async function render(setup: (host: Host) => void = () => undefined) {
    const fixture = TestBed.createComponent(Host);
    setup(fixture.componentInstance);
    await fixture.whenStable();
    return { fixture, root: fixture.nativeElement as HTMLElement };
  }

  it('renders the single h1, focusable for route focus', async () => {
    const { root } = await render();
    const headings = root.querySelectorAll('h1');
    expect(headings.length).toBe(1);
    expect(headings[0].textContent).toBe('Printer on floor 3 is jammed');
    expect(headings[0].getAttribute('tabindex')).toBe('-1');

    document.body.appendChild(root);
    try {
      expect(focusMainHeading(document)).toBe(true);
      expect(document.activeElement).toBe(headings[0]);
    } finally {
      root.remove();
    }
  });

  it('projects the number next to the heading (not inside it) and the actions', async () => {
    const { root } = await render();
    const number = root.querySelector('.title > .num');
    expect(number?.textContent).toBe('#1001');
    expect(root.querySelector('h1 .num')).toBeNull();
    expect(root.querySelector('.actions > button')?.textContent).toBe('Reply');
  });

  it('shows a back link naming its destination', async () => {
    const { root } = await render((h) => h.backLink.set('/workspace/queues/mine'));
    const back = root.querySelector<HTMLAnchorElement>('a.back');
    expect(back?.getAttribute('href')).toBe('/workspace/queues/mine');
    expect(back?.textContent?.trim()).toBe('My tickets');
    expect(back?.querySelector('mat-icon')?.getAttribute('aria-hidden')).toBe('true');
    expect(root.querySelector('nav')).toBeNull();
  });

  it('shows breadcrumbs in a nav with aria-current on the last item, instead of a back link', async () => {
    const { root } = await render((h) => {
      h.backLink.set('/admin');
      h.crumbs.set([
        { label: 'Admin', link: '/admin' },
        { label: 'Teams', link: '/admin/teams' },
        { label: 'Service desk' },
      ]);
    });
    const nav = root.querySelector('nav');
    expect(nav?.getAttribute('aria-label')).toBe('Breadcrumb');
    const items = [...(nav?.querySelectorAll('ol > li') ?? [])];
    expect(items.map((li) => li.textContent?.trim())).toEqual(['Admin', 'Teams', 'Service desk']);
    const links = [...(nav?.querySelectorAll('a') ?? [])];
    expect(links.map((a) => a.getAttribute('href'))).toEqual(['/admin', '/admin/teams']);
    const current = nav?.querySelectorAll('[aria-current]');
    expect(current?.length).toBe(1);
    expect(current?.[0].getAttribute('aria-current')).toBe('page');
    expect(current?.[0].textContent).toBe('Service desk');
    // Separators are decorative.
    for (const sep of nav?.querySelectorAll('mat-icon') ?? []) {
      expect(sep.getAttribute('aria-hidden')).toBe('true');
    }
    expect(root.querySelector('a.back')).toBeNull();
  });

  it('collapses the empty action slot', async () => {
    const fixture = TestBed.createComponent(BareHost);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('.actions')?.children.length).toBe(0);
    expect(root.querySelector('nav, a.back')).toBeNull();
  });

  describe.each(['light', 'dark'] as const)('axe (%s theme)', (theme) => {
    it('has no violations with breadcrumbs or a back link', async () => {
      setTheme(theme);
      const withCrumbs = await render((h) =>
        h.crumbs.set([{ label: 'Admin', link: '/admin' }, { label: 'Teams' }]),
      );
      expect(await axeViolations(withCrumbs.root)).toEqual([]);
      const withBack = await render((h) => h.backLink.set('/workspace'));
      expect(await axeViolations(withBack.root)).toEqual([]);
    });
  });
});
