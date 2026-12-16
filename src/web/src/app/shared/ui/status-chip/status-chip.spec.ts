import { TestBed } from '@angular/core/testing';
import { axeViolations } from '../../../../testing/axe';
import { setTheme } from '../../../../testing/shell';
import { ClosureReason, IncidentStatus, TicketStatus, WaitingReason } from '../ticket-types';
import { StatusChip } from './status-chip';

interface ChipInputs {
  status: TicketStatus | IncidentStatus;
  kind?: 'ticket' | 'incident';
  waitingReason?: WaitingReason | null;
  closureReason?: ClosureReason | null;
  requester?: boolean;
}

async function render(inputs: ChipInputs): Promise<HTMLElement> {
  const fixture = TestBed.createComponent(StatusChip);
  for (const [name, value] of Object.entries(inputs)) {
    fixture.componentRef.setInput(name, value);
  }
  await fixture.whenStable();
  return fixture.nativeElement as HTMLElement;
}

function label(chip: HTMLElement): string {
  return chip.querySelector('.label')?.textContent?.trim() ?? '';
}

/** Icon + label + colour: the three carriers of meaning (WCAG 1.4.1, DS §7). */
function expectIconLabelColour(chip: HTMLElement, text: string, tone: string, icon: string) {
  // Label: visible text, not visually hidden, and it is the chip's whole accessible text.
  const labelEl = chip.querySelector('.label');
  expect(labelEl?.textContent?.trim()).toBe(text);
  expect(labelEl?.classList.contains('sd-visually-hidden')).toBe(false);
  expect(chip.textContent?.trim()).toBe(text);
  // Icon: decorative.
  const iconEl = chip.querySelector('mat-icon');
  expect(iconEl?.getAttribute('aria-hidden')).toBe('true');
  expect(iconEl?.getAttribute('data-mat-icon-name')).toBe(icon);
  // Colour family.
  expect(chip.classList.contains(`tone-${tone}`)).toBe(true);
}

describe('StatusChip', () => {
  afterEach(() => setTheme(null));

  describe('staff wording (internal names)', () => {
    it.each<[TicketStatus, string, string, string]>([
      ['new', 'New', 'new', 'fiber_new'],
      ['open', 'Open', 'open', 'radio_button_unchecked'],
      ['inProgress', 'In progress', 'in-progress', 'progress_activity'],
      ['waiting', 'Waiting', 'waiting', 'pause_circle'],
      ['resolved', 'Resolved', 'resolved', 'check_circle'],
      ['closed', 'Closed', 'closed', 'lock'],
    ])('%s → "%s"', async (status, text, tone, icon) => {
      expectIconLabelColour(await render({ status }), text, tone, icon);
    });

    it('keeps the internal name for staff whatever the reasons', async () => {
      expect(label(await render({ status: 'waiting', waitingReason: 'onRequester' }))).toBe(
        'Waiting',
      );
      expect(label(await render({ status: 'closed', closureReason: 'withdrawn' }))).toBe('Closed');
    });
  });

  // DESIGN_SYSTEM §6, every row of the table.
  describe('requester wording (DS §6)', () => {
    it.each<[string, ChipInputs, string, string]>([
      ['New', { status: 'new' }, 'Received', 'new'],
      ['Open', { status: 'open' }, 'Open', 'open'],
      ['In Progress', { status: 'inProgress' }, 'In progress', 'in-progress'],
      [
        'Waiting (OnRequester)',
        { status: 'waiting', waitingReason: 'onRequester' },
        'Waiting on you',
        'waiting',
      ],
      [
        'Waiting (OnThirdParty)',
        { status: 'waiting', waitingReason: 'onThirdParty' },
        'Waiting on a third party',
        'waiting',
      ],
      ['Resolved', { status: 'resolved' }, 'Resolved — confirm or reopen', 'resolved'],
      ['Closed (Resolved)', { status: 'closed', closureReason: 'resolved' }, 'Closed', 'closed'],
      [
        'Closed (AutoClosed)',
        { status: 'closed', closureReason: 'autoClosed' },
        'Closed',
        'closed',
      ],
      [
        'Closed (Duplicate)',
        { status: 'closed', closureReason: 'duplicate' },
        'Closed — duplicate',
        'closed',
      ],
      [
        'Closed (Withdrawn)',
        { status: 'closed', closureReason: 'withdrawn' },
        'Withdrawn',
        'closed',
      ],
    ])('%s → "%s"', async (_row, inputs, text, tone) => {
      const chip = await render({ ...inputs, requester: true });
      expect(label(chip)).toBe(text);
      expect(chip.classList.contains(`tone-${tone}`)).toBe(true);
      expect(chip.querySelector('mat-icon')?.getAttribute('aria-hidden')).toBe('true');
    });
  });

  describe('incident statuses (DS §4)', () => {
    it.each<[IncidentStatus, string, string]>([
      ['investigating', 'Investigating', 'waiting'],
      ['identified', 'Identified', 'in-progress'],
      ['monitoring', 'Monitoring', 'open'],
      ['resolved', 'Resolved', 'resolved'],
    ])('%s is styled like %s', async (status, text, tone) => {
      const chip = await render({ status, kind: 'incident' });
      expect(label(chip)).toBe(text);
      expect(chip.classList.contains(`tone-${tone}`)).toBe(true);
    });

    it('has no requester wording for incidents', async () => {
      expect(label(await render({ status: 'resolved', kind: 'incident', requester: true }))).toBe(
        'Resolved',
      );
    });
  });

  describe.each(['light', 'dark'] as const)('axe (%s theme)', (theme) => {
    it('has no violations for any status', async () => {
      setTheme(theme);
      const statuses: TicketStatus[] = [
        'new',
        'open',
        'inProgress',
        'waiting',
        'resolved',
        'closed',
      ];
      for (const status of statuses) {
        const chip = await render({ status, requester: true, waitingReason: 'onRequester' });
        expect(await axeViolations(chip)).toEqual([]);
      }
    });
  });
});
