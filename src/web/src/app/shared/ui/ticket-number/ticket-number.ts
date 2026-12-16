import { Clipboard } from '@angular/cdk/clipboard';
import { LiveAnnouncer } from '@angular/cdk/a11y';
import {
  ChangeDetectionStrategy,
  booleanAttribute,
  Component,
  DOCUMENT,
  computed,
  inject,
  input,
} from '@angular/core';
import { MatIcon } from '@angular/material/icon';
import { MatTooltip } from '@angular/material/tooltip';
import link from '@material-symbols/svg-400/rounded/link.svg';
import { IconSet, registerIcons } from '../../../core/icons/icons';

const ICONS: IconSet = { link };

/** `#1001` for tickets, `INC-12` for incidents (DS §5.2). */
export function formatTicketNumber(kind: 'ticket' | 'incident', number: number): string {
  return kind === 'incident' ? `INC-${number}` : `#${number}`;
}

/**
 * Resolves an app route (`/workspace/tickets/1001`) against `document.baseURI`, so the copied
 * link also works when the app is served under a sub-path (`<base href="/sd/">`).
 */
export function absoluteAppUrl(document: Document, route: string): string {
  return new URL(route.replace(/^\/+/, ''), document.baseURI).href;
}

/**
 * Ticket or incident number in the display font, with a copy-link button (DS §5.2).
 *
 * The button is always in the tab order. It is shown on hover and keyboard focus with a fine
 * pointer, and always on touch (no hover there). Copying goes through the CDK Clipboard and the
 * result is announced politely (WCAG 4.1.3). The tooltip repeats the accessible name, so
 * Material adds no `aria-describedby` and the name isn't read twice.
 */
@Component({
  selector: 'sd-ticket-number',
  imports: [MatIcon, MatTooltip],
  template: `
    <span class="number" [attr.aria-hidden]="ariaHideNumber() ? 'true' : null">{{ text() }}</span>
    <button
      type="button"
      class="copy"
      [attr.aria-label]="copyLabel()"
      [matTooltip]="copyLabel()"
      (click)="copy()"
    >
      <mat-icon svgIcon="link" aria-hidden="true" />
    </button>
  `,
  styleUrl: './ticket-number.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TicketNumber {
  private readonly document = inject(DOCUMENT);
  private readonly clipboard = inject(Clipboard);
  private readonly announcer = inject(LiveAnnouncer);

  readonly number = input.required<number>();
  readonly kind = input<'ticket' | 'incident'>('ticket');
  /** App route of the ticket or incident, e.g. `/workspace/tickets/1001`. */
  readonly link = input.required<string>();
  /**
   * Hide the visible number from assistive technology when it is already announced elsewhere,
   * e.g. in the page `h1` via `sd-page-header`'s `numberLabel`. The copy button stays named.
   */
  readonly ariaHideNumber = input(false, { transform: booleanAttribute });

  protected readonly text = computed(() => formatTicketNumber(this.kind(), this.number()));
  protected readonly copyLabel = computed(() => `Copy link to ${this.kind()} ${this.text()}`);

  protected copy(): void {
    const ok = this.clipboard.copy(absoluteAppUrl(this.document, this.link()));
    void this.announcer.announce(ok ? 'Link copied' : "Couldn't copy the link", 'polite');
  }

  constructor() {
    registerIcons(ICONS);
  }
}
