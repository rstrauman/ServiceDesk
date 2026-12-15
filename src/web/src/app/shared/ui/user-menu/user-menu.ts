import { LiveAnnouncer } from '@angular/cdk/a11y';
import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { MatIconButton } from '@angular/material/button';
import { MatIcon } from '@angular/material/icon';
import { MatMenu, MatMenuItem, MatMenuTrigger } from '@angular/material/menu';
import { MatTooltip } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { ThemeService } from '../../../core/theme/theme.service';

export interface MenuLink {
  readonly label: string;
  readonly link: string;
  readonly icon: string;
}

/**
 * User menu — a static placeholder until auth arrives (B-012): no name, no area switcher,
 * and "Sign out" is disabled.
 *
 * `compactLinks` and `compactThemeItem` are only shown below 600 px, where the portal nav
 * collapses into this menu (SCREENS §2).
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
      @for (item of compactLinks(); track item.link) {
        <a mat-menu-item class="compact-only" [routerLink]="item.link">
          <mat-icon [svgIcon]="item.icon" aria-hidden="true" />
          <span>{{ item.label }}</span>
        </a>
      }
      @if (compactThemeItem()) {
        <button mat-menu-item type="button" class="compact-only" (click)="cycleTheme()">
          <mat-icon svgIcon="brightness_auto" aria-hidden="true" />
          <span>Theme: {{ theme.label() }}</span>
        </button>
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
  styles: `
    @media (min-width: 600px) {
      .compact-only {
        display: none;
      }
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UserMenu {
  protected readonly theme = inject(ThemeService);
  private readonly announcer = inject(LiveAnnouncer);

  readonly accountLink = input<string | null>(null);
  readonly compactLinks = input<readonly MenuLink[]>([]);
  readonly compactThemeItem = input(false);

  protected cycleTheme(): void {
    this.theme.cycle();
    void this.announcer.announce(`${this.theme.label()} theme`, 'polite');
  }
}
