import { LiveAnnouncer } from '@angular/cdk/a11y';
import { BreakpointObserver } from '@angular/cdk/layout';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatIconButton } from '@angular/material/button';
import { MatDivider } from '@angular/material/divider';
import { MatIcon } from '@angular/material/icon';
import { MatMenu, MatMenuItem, MatMenuTrigger } from '@angular/material/menu';
import { MatSnackBar } from '@angular/material/snack-bar';
import { MatTooltip } from '@angular/material/tooltip';
import { NavigationEnd, Router, RouterLink } from '@angular/router';
import adminPanelSettings from '@material-symbols/svg-400/rounded/admin_panel_settings.svg';
import home from '@material-symbols/svg-400/rounded/home.svg';
import supportAgent from '@material-symbols/svg-400/rounded/support_agent.svg';
import { filter, map } from 'rxjs';
import { AREA_LABELS, Area, areaOfUrl } from '../../../core/auth/areas';
import { AuthService } from '../../../core/auth/auth.service';
import { toProblem } from '../../../core/http/problem';
import { IconSet, registerIcons } from '../../../core/icons/icons';
import { ThemeService } from '../../../core/theme/theme.service';
import { problemMessage } from '../problem-banner/problem-messages';

export interface MenuLink {
  readonly label: string;
  readonly link: string;
  readonly icon: string;
}

/** Below 600 px (SCREENS §6 "Compact") the portal nav collapses into the user menu. */
export const COMPACT_QUERY = '(max-width: 599.98px)';

const ICONS: IconSet = {
  admin_panel_settings: adminPanelSettings,
  home,
  support_agent: supportAgent,
};

const AREA_ICONS: Readonly<Record<Area, string>> = {
  portal: 'home',
  workspace: 'support_agent',
  admin: 'admin_panel_settings',
};

let nextId = 0;

/**
 * User menu (SCREENS §2, B-012): who is signed in, the area switcher for users with more than one
 * area (D-009), Account, and Sign out.
 *
 * The signed-in name is shown at the top of the menu and is also the trigger's description
 * ("Signed in as …"), so screen-reader users hear it without opening the menu.
 *
 * `compactLinks` and `compactThemeItem` are only *rendered* below 600 px. They must not merely be
 * hidden with CSS: MatMenu's key manager would still focus them on open and land on them with
 * arrow keys, Home and typeahead.
 */
@Component({
  selector: 'app-user-menu',
  imports: [
    MatDivider,
    MatIconButton,
    MatIcon,
    MatMenu,
    MatMenuItem,
    MatMenuTrigger,
    MatTooltip,
    RouterLink,
  ],
  template: `
    <button
      mat-icon-button
      type="button"
      aria-label="User menu"
      matTooltip="User menu"
      [attr.aria-describedby]="user() ? identityId : null"
      [matMenuTriggerFor]="menu"
    >
      <mat-icon svgIcon="account_circle" aria-hidden="true" />
    </button>
    @if (user(); as u) {
      <span class="sd-visually-hidden" [id]="identityId">Signed in as {{ u.displayName }}</span>
    }
    <mat-menu #menu="matMenu" xPosition="before" class="sd-user-menu">
      @if (user(); as u) {
        <!-- Not a menu item: arrow keys skip it. role="none" keeps the menu's children valid. -->
        <div class="identity" role="none">
          <span class="name">{{ u.displayName }}</span>
          <span class="email">{{ u.email }}</span>
        </div>
        <mat-divider />
      }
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
      @if (switchTargets().length) {
        <!-- D-009 area switcher: its own labelled group between dividers. -->
        <mat-divider />
        <div class="switcher" role="group" aria-labelledby="{{ identityId }}-switch">
          <div class="group-label" id="{{ identityId }}-switch">Switch area</div>
          @for (area of switchTargets(); track area) {
            <a mat-menu-item class="switch" [routerLink]="'/' + area">
              <mat-icon [svgIcon]="areaIcons[area]" aria-hidden="true" />
              <span>Go to {{ areaLabels[area] }}</span>
            </a>
          }
        </div>
        <mat-divider />
      }
      @if (accountLink(); as link) {
        <a mat-menu-item [routerLink]="link">
          <mat-icon svgIcon="manage_accounts" aria-hidden="true" />
          <span>Account</span>
        </a>
      }
      <button mat-menu-item type="button" [disabled]="signingOut()" (click)="signOut()">
        <mat-icon svgIcon="logout" aria-hidden="true" />
        <span>Sign out</span>
      </button>
    </mat-menu>
  `,
  styles: `
    .identity {
      display: flex;
      flex-direction: column;
      max-width: calc(var(--sd-sys-sidebar-width) * 1.25);
      padding: var(--sd-sys-space-2) var(--sd-sys-space-4) var(--sd-sys-space-3);
    }

    .name {
      color: var(--sd-sys-on-surface);
      font: var(--sd-sys-type-body-md);
      font-weight: 600;
      overflow-wrap: anywhere;
    }

    .email {
      color: var(--sd-sys-on-surface-muted);
      font: var(--sd-sys-type-caption);
      overflow-wrap: anywhere;
    }

    .group-label {
      padding: var(--sd-sys-space-2) var(--sd-sys-space-4) var(--sd-sys-space-1);
      color: var(--sd-sys-on-surface-muted);
      font: var(--sd-sys-type-label);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UserMenu {
  protected readonly theme = inject(ThemeService);
  private readonly announcer = inject(LiveAnnouncer);
  private readonly auth = inject(AuthService);
  private readonly snackBar = inject(MatSnackBar);
  private readonly router = inject(Router);

  readonly accountLink = input<string | null>(null);
  readonly compactLinks = input<readonly MenuLink[]>([]);
  readonly compactThemeItem = input(false);

  protected readonly identityId = `sd-user-menu-identity-${nextId++}`;
  protected readonly areaLabels = AREA_LABELS;
  protected readonly areaIcons = AREA_ICONS;
  protected readonly user = this.auth.user;
  protected readonly signingOut = signal(false);

  private readonly currentArea = toSignal(
    this.router.events.pipe(
      filter((e) => e instanceof NavigationEnd),
      map((e) => areaOfUrl(e.urlAfterRedirects)),
    ),
    { initialValue: areaOfUrl(this.router.url) },
  );

  /** D-009: only for users with more than one area; the other areas they can open. */
  protected readonly switchTargets = computed(() => {
    const areas = this.auth.areas();
    return areas.length > 1 ? areas.filter((a) => a !== this.currentArea()) : [];
  });

  protected readonly compact = toSignal(
    inject(BreakpointObserver)
      .observe(COMPACT_QUERY)
      .pipe(map((state) => state.matches)),
    { initialValue: false },
  );

  constructor() {
    registerIcons(ICONS);
  }

  protected cycleTheme(): void {
    this.theme.cycle();
    void this.announcer.announce(`${this.theme.label()} theme`, 'polite');
  }

  /** On success the user lands on `/login`, where route focus moves to the page heading. */
  protected signOut(): void {
    if (this.signingOut()) return;
    this.signingOut.set(true);
    this.auth.signOut().subscribe({
      complete: () => this.signingOut.set(false),
      error: (error: unknown) => {
        this.signingOut.set(false);
        this.snackBar.open(`Couldn't sign out. ${problemMessage(toProblem(error))}`, 'Dismiss', {
          politeness: 'assertive',
        });
      },
    });
  }
}
