import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { MatIcon } from '@angular/material/icon';
import inbox from '@material-symbols/svg-400/rounded/inbox.svg';
import { IconSet, registerIcons } from '../../../core/icons/icons';

const ICONS: IconSet = { inbox };

/**
 * Empty state (DESIGN_SYSTEM §5.2, SCREENS §5): an icon, one plain sentence and an optional
 * next action, projected as content. No illustrations in MVP.
 *
 * The default icon is `inbox`. Another icon must be registered by the area that uses it
 * (`provideIcons` on the area route).
 *
 * ```html
 * <sd-empty-state message="This queue is clear.">
 *   <a mat-stroked-button routerLink="/workspace/tickets/new">New ticket</a>
 * </sd-empty-state>
 * ```
 */
@Component({
  selector: 'sd-empty-state',
  imports: [MatIcon],
  template: `
    <mat-icon class="icon" [svgIcon]="icon()" aria-hidden="true" />
    <p class="message">{{ message() }}</p>
    <div class="action"><ng-content /></div>
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: var(--sd-sys-space-3);
      padding: var(--sd-sys-space-7) var(--sd-sys-space-4);
      text-align: center;
      color: var(--sd-sys-on-surface-muted);
    }

    .icon {
      width: var(--sd-sys-space-7);
      height: var(--sd-sys-space-7);
    }

    .message {
      margin: 0;
      max-width: 40ch;
      color: var(--sd-sys-on-surface);
      font: var(--sd-sys-type-body-lg);
    }

    .action:empty {
      display: none;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EmptyState {
  readonly message = input.required<string>();
  readonly icon = input('inbox');

  constructor() {
    registerIcons(ICONS);
  }
}
