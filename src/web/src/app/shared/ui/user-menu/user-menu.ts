import { LiveAnnouncer } from '@angular/cdk/a11y';
import { BreakpointObserver } from '@angular/cdk/layout';
import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatIconButton } from '@angular/material/button';
import { MatIcon } from '@angular/material/icon';
import { MatMenu, MatMenuItem, MatMenuTrigger } from '@angular/material/menu';
import { MatTooltip } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { ThemeService } from '../../../core/theme/theme.service';

export interface MenuLink {
  readonly label: string;
  readonly link: string;
  readonly icon: string;
}

/** Below 600 px (SCREENS §6 "Compact") the portal nav collapses into the user menu. */
export const COMPACT_QUERY = '(max-width: 599.98px)';

/**
 * User menu — a static placeholder until auth arrives (B-012): no name, no area switcher,
 * and "Sign out" is disabled.
 *
 * `compactLinks` and `compactThemeItem` are only *rendered* below 600 px. They must not merely be
 * hidden with CSS: MatMenu's key manager would still focus them on open and land on them with
 * arrow keys, Home and typeahead.
 */
@Component({
  selector: 'app-user-menu',
  imports: [MatIconButton, MatIcon, MatMenu, MatMenuItem, MatMenuTrigger, MatTooltip, RouterLink],
  template: `
    <button
      mat-icon-button
      type="button"
      aria-label="User menu"
      matTooltip="User menu"
      [matMenuTriggerFor]="menu"
    >
      <mat-icon svgIcon="account_circle" aria-hidden="true" />
    </button>
    <mat-menu #menu="matMenu" xPosition="before">
      @if (compact()) {
        @for (item of compactLinks(); track item.link) {
          <a mat-menu-item [routerLink]="item.link">
            <mat-icon [svgIcon]="item.icon" aria-hidden="true" />
            <span>{{ item.label }}</span>
          </a>
        }
        @if (compactThemeItem()) {
          <button mat-menu-item type="button" (click)="cycleTheme()">
            <mat-icon [svgIcon]="theme.icon()" aria-hidden="true" />
            <span>{{ theme.actionLabel() }}</span>
          </button>
        }
      }
      @if (accountLink(); as link) {
        <a mat-menu-item [routerLink]="link">
          <mat-icon svgIcon="manage_accounts" aria-hidden="true" />
          <span>Account</span>
        </a>
      }
      <button mat-menu-item type="button" disabled>
        <mat-icon svgIcon="logout" aria-hidden="true" />
        <span>Sign out</span>
      </button>
    </mat-menu>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UserMenu {
  protected readonly theme = inject(ThemeService);
  private readonly announcer = inject(LiveAnnouncer);

  readonly accountLink = input<string | null>(null);
  readonly compactLinks = input<readonly MenuLink[]>([]);
  readonly compactThemeItem = input(false);

  protected readonly compact = toSignal(
    inject(BreakpointObserver)
      .observe(COMPACT_QUERY)
      .pipe(map((state) => state.matches)),
    { initialValue: false },
  );

  protected cycleTheme(): void {
    this.theme.cycle();
    void this.announcer.announce(`${this.theme.label()} theme`, 'polite');
  }
}
