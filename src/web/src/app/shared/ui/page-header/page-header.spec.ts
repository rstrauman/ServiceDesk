import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { focusMainHeading } from '../../../core/a11y/route-focus';
import { axeViolations } from '../../../../testing/axe';
import { setTheme } from '../../../../testing/shell';
import { Clipboard } from '@angular/cdk/clipboard';
import { MATERIAL_ANIMATIONS } from '@angular/material/core';
import { TicketNumber } from '../ticket-number/ticket-number';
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
  imports: [PageHeader, TicketNumber],
  template: `
    <main>
      <sd-page-header heading="Printer on floor 3 is jammed" numberLabel="#1001">
        <sd-ticket-number
          sdPageHeaderNumber
          [number]="1001"
          link="/workspace/tickets/1001"
          ariaHideNumber
        />
      </sd-page-header>
    </main>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
class TicketHost {}

/**
 * Accessible name from content, as a browser computes it for a heading or button: text nodes not
 * inside an `aria-hidden` subtree (visually hidden text counts), or `aria-label` if present.
 */
function accessibleName(el: Element): string {
  const label = el.getAttribute('aria-label');
  if (label) return label;
  const walker = document.createTreeWalker(el, NodeFilter.SHOW_TEXT);
  let name = '';
  for (let node = walker.nextNode(); node; node = walker.nextNode()) {
    if (!node.parentElement?.closest('[aria-hidden="true"]')) name += node.textContent ?? '';
  }
  return name.replace(/\s+/g, ' ').trim();
}

/** Every element a screen reader can reach: the whole tree minus aria-hidden subtrees. */
function exposedText(root: Element): string {
  return accessibleName(root);
}

@Component({
  imports: [PageHeader],
  template: `<main><sd-page-header heading="Users" /></main>`,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
class BareHost {}

describe('PageHeader', () => {
  beforeEach(() =>
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: Clipboard, useValue: { copy: () => true } },
        { provide: MATERIAL_ANIMATIONS, useValue: { animationsDisabled: true } },
      ],
    }),
  );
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
    expect(headings[0].textContent?.trim()).toBe('Printer on floor 3 is jammed');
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

  describe('with a ticket number', () => {
    async function renderTicket() {
      const fixture = TestBed.createComponent(TicketHost);
      await fixture.whenStable();
      return fixture.nativeElement as HTMLElement;
    }

    it('puts the number in the h1 name, visually hidden', async () => {
      const root = await renderTicket();
      const h1 = root.querySelector('h1') as HTMLElement;
      expect(accessibleName(h1)).toBe('#1001 Printer on floor 3 is jammed');
      expect(h1.querySelector('.sd-visually-hidden')?.textContent).toBe('#1001 ');
      // The visible number and its button stay outside the heading.
      expect(h1.querySelector('sd-ticket-number, button')).toBeNull();
    });

    it('reads the number once: the visible copy is hidden from AT', async () => {
      const root = await renderTicket();
      const visible = root.querySelector('sd-ticket-number .number');
      expect(visible?.textContent).toBe('#1001');
      expect(visible?.getAttribute('aria-hidden')).toBe('true');
      const header = root.querySelector('sd-page-header') as HTMLElement;
      expect(exposedText(header).match(/#1001/g)?.length).toBe(1);
    });

    it('keeps the copy button reachable and named', async () => {
      const root = await renderTicket();
      const button = root.querySelector<HTMLButtonElement>('sd-ticket-number button');
      expect(button?.closest('[aria-hidden="true"]')).toBeNull();
      expect(button?.tabIndex).toBe(0);
      expect(accessibleName(button as HTMLButtonElement)).toBe('Copy link to ticket #1001');
      document.body.appendChild(root);
      try {
        button?.focus();
        expect(document.activeElement).toBe(button);
      } finally {
        root.remove();
      }
    });

    it.each(['light', 'dark'] as const)('has no axe violations (%s)', async (theme) => {
      setTheme(theme);
      expect(await axeViolations(await renderTicket())).toEqual([]);
    });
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
