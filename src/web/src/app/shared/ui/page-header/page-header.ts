import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { MatIcon } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import arrowBack from '@material-symbols/svg-400/rounded/arrow_back.svg';
import chevronRight from '@material-symbols/svg-400/rounded/chevron_right.svg';
import { IconSet, registerIcons } from '../../../core/icons/icons';

const ICONS: IconSet = { arrow_back: arrowBack, chevron_right: chevronRight };

/** A breadcrumb step. The last one is the current page and is not a link. */
export interface Breadcrumb {
  readonly label: string;
  readonly link?: string;
}

/**
 * Page header (DESIGN_SYSTEM §5.2): the page's single `h1` in the display font, an optional
 * number, a back link **or** breadcrumbs, and an action slot.
 *
 * The `h1` has `tabindex="-1"` so route focus (SCREENS §7) can land on it. The visible number
 * sits next to the heading, outside it, so its copy-link button isn't part of the heading. To
 * keep the number in the heading's name ("#1001 Printer on floor 3…"), set `numberLabel`: it is
 * rendered inside the `h1` as visually hidden text. Then mark the visible number `ariaHideNumber`
 * so it isn't read twice; its copy button keeps its own name.
 *
 * ```html
 * <sd-page-header heading="Printer on floor 3 is jammed" numberLabel="#1001"
 *                 backLink="/workspace/queues/mine" backLabel="My tickets">
 *   <sd-ticket-number sdPageHeaderNumber [number]="1001" link="/workspace/tickets/1001"
 *                     ariaHideNumber />
 *   <button sdPageHeaderActions mat-flat-button>Reply</button>
 * </sd-page-header>
 * ```
 */
@Component({
  selector: 'sd-page-header',
  imports: [MatIcon, RouterLink],
  template: `
    @if (breadcrumbs().length > 0) {
      <nav class="crumbs" aria-label="Breadcrumb">
        <ol>
          @for (crumb of breadcrumbs(); track $index; let first = $first, last = $last) {
            <!-- The separator leads the item it introduces, so a line never ends on a chevron. -->
            <li>
              @if (!first) {
                <mat-icon class="sep" svgIcon="chevron_right" aria-hidden="true" />
              }
              @if (last || !crumb.link) {
                <span [attr.aria-current]="last ? 'page' : null">{{ crumb.label }}</span>
              } @else {
                <a [routerLink]="crumb.link">{{ crumb.label }}</a>
              }
            </li>
          }
        </ol>
      </nav>
    } @else if (backLink(); as backLink) {
      <a class="back" [routerLink]="backLink">
        <mat-icon svgIcon="arrow_back" aria-hidden="true" />{{ backLabel() }}
      </a>
    }
    <div class="row">
      <div class="title">
        <ng-content select="[sdPageHeaderNumber]" />
        <h1 tabindex="-1">
          @if (numberLabel(); as numberLabel) {
            <span class="sd-visually-hidden">{{ numberLabel + ' ' }}</span>
          }
          {{ heading() }}
        </h1>
      </div>
      <div class="actions"><ng-content select="[sdPageHeaderActions]" /></div>
    </div>
  `,
  styleUrl: './page-header.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PageHeader {
  readonly heading = input.required<string>();
  /** The number as read in the heading ("#1001", "INC-12"); visually hidden inside the `h1`. */
  readonly numberLabel = input<string | null>(null);
  readonly backLink = input<string | null>(null);
  /** Visible text of the back link; name the destination ("My tickets"), not just "Back". */
  readonly backLabel = input('Back');
  /** Breadcrumbs win over `backLink` if both are given. */
  readonly breadcrumbs = input<readonly Breadcrumb[]>([]);

  constructor() {
    registerIcons(ICONS);
  }
}
