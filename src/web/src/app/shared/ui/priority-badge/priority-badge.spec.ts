import { TestBed } from '@angular/core/testing';
import { axeViolations } from '../../../../testing/axe';
import { setTheme } from '../../../../testing/shell';
import { PriorityRef } from '../ticket-types';
import { PriorityBadge, priorityStyle } from './priority-badge';

async function render(priority: PriorityRef): Promise<HTMLElement> {
  const fixture = TestBed.createComponent(PriorityBadge);
  fixture.componentRef.setInput('priority', priority);
  await fixture.whenStable();
  return fixture.nativeElement as HTMLElement;
}

describe('PriorityBadge', () => {
  afterEach(() => setTheme(null));

  it.each<[PriorityRef, string, string | null]>([
    [{ name: 'Urgent', isUrgent: true }, 'urgent', 'priority_high'],
    [{ name: 'High', isUrgent: false }, 'high', 'keyboard_double_arrow_up'],
    [{ name: 'Normal', isUrgent: false }, 'normal', null],
    [{ name: 'Low', isUrgent: false }, 'low', 'keyboard_double_arrow_down'],
  ])('%o → %s style', async (priority, style, icon) => {
    const badge = await render(priority);
    expect(badge.classList.contains(`style-${style}`)).toBe(true);
    // The name is always visible text (never colour or icon alone).
    expect(badge.textContent?.trim()).toBe(priority.name);
    const iconEl = badge.querySelector('mat-icon');
    if (icon) {
      expect(iconEl?.getAttribute('data-mat-icon-name')).toBe(icon);
      expect(iconEl?.getAttribute('aria-hidden')).toBe('true');
    } else {
      expect(iconEl).toBeNull();
    }
  });

  it('renders admin-created priorities as Normal, or Urgent if flagged', async () => {
    expect(priorityStyle({ name: 'VIP', isUrgent: false })).toBe('normal');
    expect(priorityStyle({ name: 'Sev 1', isUrgent: true })).toBe('urgent');
    // The flag wins over a seeded name, and the name match is case-insensitive.
    expect(priorityStyle({ name: 'High', isUrgent: true })).toBe('urgent');
    expect(priorityStyle({ name: ' low ', isUrgent: false })).toBe('low');
    expect(priorityStyle({ name: 'Urgent', isUrgent: false })).toBe('normal');

    const badge = await render({ name: 'Sev 1', isUrgent: true });
    expect(badge.textContent?.trim()).toBe('Sev 1');
    expect(badge.querySelector('mat-icon')?.getAttribute('data-mat-icon-name')).toBe(
      'priority_high',
    );
  });

  describe.each(['light', 'dark'] as const)('axe (%s theme)', (theme) => {
    it('has no violations', async () => {
      setTheme(theme);
      for (const name of ['Urgent', 'High', 'Normal', 'Low']) {
        const badge = await render({ name, isUrgent: name === 'Urgent' });
        expect(await axeViolations(badge)).toEqual([]);
      }
    });
  });
});
