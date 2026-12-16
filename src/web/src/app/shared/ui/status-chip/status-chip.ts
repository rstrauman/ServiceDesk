import {
  ChangeDetectionStrategy,
  Component,
  booleanAttribute,
  computed,
  input,
} from '@angular/core';
import { MatIcon } from '@angular/material/icon';
import checkCircle from '@material-symbols/svg-400/rounded/check_circle.svg';
import fiberNew from '@material-symbols/svg-400/rounded/fiber_new.svg';
import lock from '@material-symbols/svg-400/rounded/lock.svg';
import pauseCircle from '@material-symbols/svg-400/rounded/pause_circle.svg';
import progressActivity from '@material-symbols/svg-400/rounded/progress_activity.svg';
import radioButtonUnchecked from '@material-symbols/svg-400/rounded/radio_button_unchecked.svg';
import { IconSet, registerIcons } from '../../../core/icons/icons';
import { ClosureReason, IncidentStatus, TicketStatus, WaitingReason } from '../ticket-types';

const ICONS: IconSet = {
  check_circle: checkCircle,
  fiber_new: fiberNew,
  lock,
  pause_circle: pauseCircle,
  progress_activity: progressActivity,
  radio_button_unchecked: radioButtonUnchecked,
};

/** The six colour families from DESIGN_SYSTEM §4 (CSS class suffix and token name). */
export type StatusTone = 'new' | 'open' | 'in-progress' | 'waiting' | 'resolved' | 'closed';

export interface StatusPresentation {
  readonly label: string;
  readonly icon: string;
  readonly tone: StatusTone;
}

const TICKET: Record<TicketStatus, StatusPresentation> = {
  new: { label: 'New', icon: 'fiber_new', tone: 'new' },
  open: { label: 'Open', icon: 'radio_button_unchecked', tone: 'open' },
  inProgress: { label: 'In progress', icon: 'progress_activity', tone: 'in-progress' },
  waiting: { label: 'Waiting', icon: 'pause_circle', tone: 'waiting' },
  resolved: { label: 'Resolved', icon: 'check_circle', tone: 'resolved' },
  closed: { label: 'Closed', icon: 'lock', tone: 'closed' },
};

/** Incident statuses reuse the ticket styles (DS §4). */
const INCIDENT: Record<IncidentStatus, StatusPresentation> = {
  investigating: { ...TICKET.waiting, label: 'Investigating' },
  identified: { ...TICKET.inProgress, label: 'Identified' },
  monitoring: { ...TICKET.open, label: 'Monitoring' },
  resolved: TICKET.resolved,
};

/** Requester-facing wording (DESIGN_SYSTEM §6). Anything not listed keeps the staff label. */
function requesterLabel(
  status: TicketStatus,
  waitingReason: WaitingReason | null | undefined,
  closureReason: ClosureReason | null | undefined,
): string {
  switch (status) {
    case 'new':
      return 'Received';
    case 'waiting':
      if (waitingReason === 'onRequester') return 'Waiting on you';
      if (waitingReason === 'onThirdParty') return 'Waiting on a third party';
      return TICKET.waiting.label;
    case 'resolved':
      return 'Resolved — confirm or reopen';
    case 'closed':
      if (closureReason === 'duplicate') return 'Closed — duplicate';
      if (closureReason === 'withdrawn') return 'Withdrawn';
      return TICKET.closed.label;
    default:
      return TICKET[status].label;
  }
}

export function ticketStatusPresentation(
  status: TicketStatus,
  options: {
    requester?: boolean;
    waitingReason?: WaitingReason | null;
    closureReason?: ClosureReason | null;
  } = {},
): StatusPresentation {
  const base = TICKET[status];
  return options.requester
    ? { ...base, label: requesterLabel(status, options.waitingReason, options.closureReason) }
    : base;
}

export function incidentStatusPresentation(status: IncidentStatus): StatusPresentation {
  return INCIDENT[status];
}

/**
 * Status chip (DESIGN_SYSTEM §4, §5.2): icon + label + colour, never colour alone (WCAG 1.4.1).
 * The label is always visible text; the icon is decorative (`aria-hidden`).
 *
 * `requester` switches tickets to the requester wording of DS §6. Incidents use
 * `kind="incident"`; requesters never see incident statuses in a chip (I-1), so they have no
 * requester wording.
 */
@Component({
  selector: 'sd-status-chip',
  imports: [MatIcon],
  template: `
    <mat-icon class="icon" [svgIcon]="view().icon" aria-hidden="true" />
    <span class="label">{{ view().label }}</span>
  `,
  styleUrl: './status-chip.scss',
  host: {
    '[class]': "'tone-' + view().tone",
  },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StatusChip {
  readonly status = input.required<TicketStatus | IncidentStatus>();
  readonly kind = input<'ticket' | 'incident'>('ticket');
  readonly waitingReason = input<WaitingReason | null>(null);
  readonly closureReason = input<ClosureReason | null>(null);
  readonly requester = input(false, { transform: booleanAttribute });

  protected readonly view = computed<StatusPresentation>(() => {
    const status = this.status();
    if (this.kind() === 'incident') {
      return incidentStatusPresentation(status as IncidentStatus);
    }
    return ticketStatusPresentation(status as TicketStatus, {
      requester: this.requester(),
      waitingReason: this.waitingReason(),
      closureReason: this.closureReason(),
    });
  });

  constructor() {
    registerIcons(ICONS);
  }
}
