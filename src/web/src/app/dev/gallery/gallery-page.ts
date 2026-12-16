import {
  ChangeDetectionStrategy,
  Component,
  DOCUMENT,
  afterNextRender,
  inject,
  signal,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { ActivatedRoute } from '@angular/router';
import { ConfirmDialogService } from '../../shared/ui/confirm-dialog/confirm-dialog';
import { EmptyState } from '../../shared/ui/empty-state/empty-state';
import { Breadcrumb, PageHeader } from '../../shared/ui/page-header/page-header';
import { PriorityBadge } from '../../shared/ui/priority-badge/priority-badge';
import { ProblemBanner } from '../../shared/ui/problem-banner/problem-banner';
import { Skeleton } from '../../shared/ui/skeleton/skeleton';
import { StatusChip } from '../../shared/ui/status-chip/status-chip';
import { TicketNumber } from '../../shared/ui/ticket-number/ticket-number';
import {
  ClosureReason,
  IncidentStatus,
  PriorityRef,
  ProblemDetails,
  TicketStatus,
  WaitingReason,
} from '../../shared/ui/ticket-types';

interface ChipCase {
  status: TicketStatus;
  waitingReason?: WaitingReason;
  closureReason?: ClosureReason;
}

/**
 * Dev-only gallery of the shared UI components (`/dev/gallery`, development builds only).
 * Query parameters for screenshots: `theme=light|dark`, `back=1` (back link instead of
 * breadcrumbs), `dialog=destructive|plain` (opens the confirm dialog), `frame=360`.
 */
@Component({
  selector: 'app-gallery-page',
  imports: [
    EmptyState,
    MatButton,
    PageHeader,
    PriorityBadge,
    ProblemBanner,
    Skeleton,
    StatusChip,
    TicketNumber,
  ],
  templateUrl: './gallery-page.html',
  styleUrl: './gallery-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GalleryPage {
  private readonly confirm = inject(ConfirmDialogService);
  private readonly params = inject(ActivatedRoute).snapshot.queryParamMap;

  protected readonly back = this.params.get('back') === '1';
  /** `frame=360`: lay the page out in a 360 px column (headless Chrome can't go below ~500). */
  protected readonly frame = this.params.get('frame') === '360';
  protected readonly crumbs: readonly Breadcrumb[] = [
    { label: 'Workspace', link: '/workspace' },
    { label: 'My tickets', link: '/workspace/queues/mine' },
    { label: 'Printer on floor 3 is jammed and keeps eating paper' },
  ];

  protected readonly statuses: TicketStatus[] = [
    'new',
    'open',
    'inProgress',
    'waiting',
    'resolved',
    'closed',
  ];
  protected readonly requesterCases: ChipCase[] = [
    { status: 'new' },
    { status: 'open' },
    { status: 'inProgress' },
    { status: 'waiting', waitingReason: 'onRequester' },
    { status: 'waiting', waitingReason: 'onThirdParty' },
    { status: 'resolved' },
    { status: 'closed', closureReason: 'resolved' },
    { status: 'closed', closureReason: 'duplicate' },
    { status: 'closed', closureReason: 'withdrawn' },
  ];
  protected readonly incidentStatuses: IncidentStatus[] = [
    'investigating',
    'identified',
    'monitoring',
    'resolved',
  ];
  protected readonly priorities: PriorityRef[] = [
    { name: 'Urgent', isUrgent: true },
    { name: 'High', isUrgent: false },
    { name: 'Normal', isUrgent: false },
    { name: 'Low', isUrgent: false },
    { name: 'VIP', isUrgent: false },
    { name: 'Sev 1', isUrgent: true },
  ];
  protected readonly problems: { problem: ProblemDetails; retryAfter?: number }[] = [
    { problem: { status: 500, code: 'server-error', traceId: '4bf92f3577b34da6a3ce929d0e0e4736' } },
    { problem: { status: 409, code: 'concurrency-conflict' } },
    { problem: { status: 429, code: 'rate-limited' }, retryAfter: 30 },
    { problem: { status: 404, code: 'not-found' } },
    { problem: { status: 0 } },
  ];

  protected readonly lastResult = signal('—');

  constructor() {
    const theme = this.params.get('theme');
    const root = inject(DOCUMENT).documentElement;
    if (theme === 'light' || theme === 'dark') {
      root.setAttribute('data-theme', theme);
    }
    const dialog = this.params.get('dialog');
    if (dialog) {
      afterNextRender(() => this.openConfirm(dialog === 'destructive'));
    }
  }

  protected openConfirm(destructive: boolean): void {
    this.confirm
      .open(
        destructive
          ? {
              title: 'Withdraw this ticket?',
              body: "We'll close it and stop working on it. You can't undo this.",
              confirmLabel: 'Withdraw ticket',
              destructive: true,
            }
          : {
              title: 'Resolve 5 tickets?',
              body: 'The requesters are asked to confirm or reopen.',
              confirmLabel: 'Resolve 5 tickets',
            },
      )
      .subscribe((result) => this.lastResult.set(result ? 'Confirmed' : 'Cancelled'));
  }
}
