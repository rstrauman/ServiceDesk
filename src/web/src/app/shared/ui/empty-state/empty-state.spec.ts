import { ChangeDetectionStrategy, Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { axeViolations } from '../../../../testing/axe';
import { setTheme } from '../../../../testing/shell';
import { EmptyState } from './empty-state';

@Component({
  imports: [EmptyState],
  template: `
    <sd-empty-state message="This queue is clear.">
      <button type="button">New ticket</button>
    </sd-empty-state>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
class WithAction {}

describe('EmptyState', () => {
  afterEach(() => setTheme(null));

  it('shows a decorative icon and one sentence', async () => {
    const fixture = TestBed.createComponent(EmptyState);
    fixture.componentRef.setInput('message', 'No tickets waiting on you.');
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('p')?.textContent).toBe('No tickets waiting on you.');
    const icon = root.querySelector('mat-icon');
    expect(icon?.getAttribute('aria-hidden')).toBe('true');
    expect(icon?.getAttribute('data-mat-icon-name')).toBe('inbox');
    expect(root.querySelector('img, svg:not(mat-icon svg)')).toBeNull();
    expect(root.querySelector('.action')?.childNodes.length).toBe(0);
  });

  it('projects an optional action', async () => {
    const fixture = TestBed.createComponent(WithAction);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('.action button')?.textContent).toBe('New ticket');
  });

  describe.each(['light', 'dark'] as const)('axe (%s theme)', (theme) => {
    it('has no violations', async () => {
      setTheme(theme);
      const fixture = TestBed.createComponent(WithAction);
      await fixture.whenStable();
      expect(await axeViolations(fixture.nativeElement)).toEqual([]);
    });
  });
});
