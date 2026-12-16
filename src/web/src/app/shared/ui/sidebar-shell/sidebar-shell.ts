import { BreakpointObserver } from '@angular/cdk/layout';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  input,
  viewChild,
} from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { MatIconButton } from '@angular/material/button';
import { MatIcon } from '@angular/material/icon';
import { MatSidenav, MatSidenavContainer, MatSidenavContent } from '@angular/material/sidenav';
import { MatTooltip } from '@angular/material/tooltip';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { SkipLink } from '../skip-link/skip-link';
import { ThemeToggle } from '../theme-toggle/theme-toggle';
import { UserMenu } from '../user-menu/user-menu';

export interface NavItem {
  readonly label: string;
  readonly link: string;
  readonly icon: string;
  /** Match the link exactly (area home), not as a prefix. */
  readonly exact?: boolean;
}

export interface NavGroup {
  readonly group: string;
  readonly items: readonly NavItem[];
}

export type NavEntry = NavItem | NavGroup;

export type SidebarLayout = 'full' | 'rail' | 'drawer';

/** SCREENS §6: full sidebar ≥ 1440 px, icon rail 1024–1439 px, drawer below 1024 px. */
export const SIDEBAR_BREAKPOINTS = {
  full: '(min-width: 1440px)',
  rail: '(min-width: 1024px)',
} as const;

/**
 * Shell shared by the workspace and admin areas (SCREENS §2): skip link, left sidebar, top bar
 * (search placeholder, theme toggle, user menu) and the `main` landmark with the router outlet.
 */
@Component({
  selector: 'app-sidebar-shell',
  imports: [
    MatIcon,
    MatIconButton,
    MatSidenav,
    MatSidenavContainer,
    MatSidenavContent,
    MatTooltip,
    NgTemplateOutlet,
    RouterLink,
    RouterLinkActive,
    RouterOutlet,
    SkipLink,
    ThemeToggle,
    UserMenu,
  ],
  templateUrl: './sidebar-shell.html',
  styleUrl: './sidebar-shell.scss',
  host: {
    class: 'sd-density-compact',
    '[attr.data-layout]': 'layout()',
  },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SidebarShell {
  /** Area name, e.g. "Workspace"; used for the nav landmark label and the brand line. */
  readonly area = input.required<string>();
  readonly nav = input.required<readonly NavEntry[]>();
  /** Route of the area home, for the brand link. */
  readonly homeLink = input.required<string>();
  readonly accountLink = input<string | null>(null);

  private readonly sidenav = viewChild.required(MatSidenav);
  private readonly scroller = viewChild(MatSidenavContent);

  constructor() {
    // The content pane is the scroller, so the router's window scrolling doesn't reach it.
    // Reset it to the top on every navigation. This runs synchronously on NavigationEnd, before
    // route focus moves to the new h1 after render (with preventScroll).
    inject(Router)
      .events.pipe(
        filter((e) => e instanceof NavigationEnd),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => {
        const scroller = this.scroller()?.getElementRef().nativeElement;
        if (scroller) {
          scroller.scrollTop = 0; // instant, so nothing to animate under reduced motion
        }
      });
  }

  readonly layout = toSignal(
    inject(BreakpointObserver)
      .observe([SIDEBAR_BREAKPOINTS.full, SIDEBAR_BREAKPOINTS.rail])
      .pipe(
        map((state): SidebarLayout => {
          if (state.breakpoints[SIDEBAR_BREAKPOINTS.full]) return 'full';
          if (state.breakpoints[SIDEBAR_BREAKPOINTS.rail]) return 'rail';
          return 'drawer';
        }),
      ),
    { initialValue: 'drawer' as SidebarLayout },
  );

  protected readonly isDrawer = computed(() => this.layout() === 'drawer');
  protected readonly isRail = computed(() => this.layout() === 'rail');

  protected isGroup(entry: NavEntry): entry is NavGroup {
    return 'group' in entry;
  }

  protected openDrawer(): void {
    void this.sidenav().open('keyboard');
  }

  /** In drawer mode, picking a destination closes the drawer (focus then moves to the h1). */
  protected onNavigate(): void {
    if (this.isDrawer()) {
      void this.sidenav().close();
    }
  }
}
