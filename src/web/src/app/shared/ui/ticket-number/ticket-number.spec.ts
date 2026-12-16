import { LiveAnnouncer } from '@angular/cdk/a11y';
import { Clipboard } from '@angular/cdk/clipboard';
import { TestBed } from '@angular/core/testing';
import { MATERIAL_ANIMATIONS } from '@angular/material/core';
import { axeViolations } from '../../../../testing/axe';
import { setTheme } from '../../../../testing/shell';
import { TicketNumber, absoluteAppUrl } from './ticket-number';

describe('TicketNumber', () => {
  let copy: ReturnType<typeof vi.fn>;
  let announce: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    copy = vi.fn().mockReturnValue(true);
    announce = vi.fn().mockResolvedValue(undefined);
    TestBed.configureTestingModule({
      providers: [
        { provide: Clipboard, useValue: { copy } },
        { provide: LiveAnnouncer, useValue: { announce } },
        { provide: MATERIAL_ANIMATIONS, useValue: { animationsDisabled: true } },
      ],
    });
  });

  afterEach(() => {
    setTheme(null);
    document.head.querySelector('base')?.remove();
  });

  async function render(number: number, link: string, kind?: 'ticket' | 'incident') {
    const fixture = TestBed.createComponent(TicketNumber);
    fixture.componentRef.setInput('number', number);
    fixture.componentRef.setInput('link', link);
    if (kind) fixture.componentRef.setInput('kind', kind);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    const button = root.querySelector('button') as HTMLButtonElement;
    return { fixture, root, button };
  }

  it('shows a ticket number in the display-font element', async () => {
    const { root } = await render(1001, '/workspace/tickets/1001');
    expect(root.querySelector('.number')?.textContent).toBe('#1001');
  });

  it('shows an incident number as INC-n', async () => {
    const { root, button } = await render(12, '/workspace/incidents/12', 'incident');
    expect(root.querySelector('.number')?.textContent).toBe('INC-12');
    expect(button.getAttribute('aria-label')).toBe('Copy link to incident INC-12');
  });

  it('has a native, keyboard-reachable copy button with a descriptive name', async () => {
    const { button } = await render(1001, '/workspace/tickets/1001');
    expect(button.type).toBe('button');
    expect(button.tabIndex).toBe(0);
    expect(button.getAttribute('aria-label')).toBe('Copy link to ticket #1001');
    expect(button.querySelector('mat-icon')?.getAttribute('aria-hidden')).toBe('true');
    button.focus();
    expect(document.activeElement).toBe(button);
  });

  it('uses the accessible name as the tooltip, so there is no duplicate description', async () => {
    const { fixture, button } = await render(1001, '/workspace/tickets/1001');
    button.dispatchEvent(new FocusEvent('focus'));
    button.dispatchEvent(new MouseEvent('mouseenter'));
    await fixture.whenStable();
    expect(button.hasAttribute('aria-describedby')).toBe(false);
  });

  it('can hide the visible number from AT while the button stays named', async () => {
    const fixture = TestBed.createComponent(TicketNumber);
    fixture.componentRef.setInput('number', 1001);
    fixture.componentRef.setInput('link', '/workspace/tickets/1001');
    const root = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
    expect(root.querySelector('.number')?.hasAttribute('aria-hidden')).toBe(false);
    fixture.componentRef.setInput('ariaHideNumber', true);
    await fixture.whenStable();
    expect(root.querySelector('.number')?.getAttribute('aria-hidden')).toBe('true');
    const button = root.querySelector('button');
    expect(button?.closest('[aria-hidden="true"]')).toBeNull();
    expect(button?.getAttribute('aria-label')).toBe('Copy link to ticket #1001');
  });

  it('copies the absolute URL and announces it politely', async () => {
    const { button } = await render(1001, '/workspace/tickets/1001');
    button.click();
    expect(copy).toHaveBeenCalledWith(absoluteAppUrl(document, '/workspace/tickets/1001'));
    expect(copy.mock.calls[0][0]).toMatch(/^https?:\/\/[^/]+\/workspace\/tickets\/1001$/);
    expect(announce).toHaveBeenCalledWith('Link copied', 'polite');
  });

  it('announces a failed copy', async () => {
    copy.mockReturnValue(false);
    const { button } = await render(1001, '/portal/tickets/1001');
    button.click();
    expect(announce).toHaveBeenCalledWith("Couldn't copy the link", 'polite');
  });

  it('resolves links against <base href> so sub-path deployments work', () => {
    const base = document.createElement('base');
    base.href = 'https://desk.example.test/sd/';
    document.head.appendChild(base);
    expect(absoluteAppUrl(document, '/portal/tickets/1001')).toBe(
      'https://desk.example.test/sd/portal/tickets/1001',
    );
  });

  describe.each(['light', 'dark'] as const)('axe (%s theme)', (theme) => {
    it('has no violations', async () => {
      setTheme(theme);
      const { root } = await render(1001, '/workspace/tickets/1001');
      expect(await axeViolations(root)).toEqual([]);
    });
  });
});
