import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatAnchor } from '@angular/material/button';
import { MatIcon } from '@angular/material/icon';
import { ActivatedRoute, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { SkipLink } from '../../shared/ui/skip-link/skip-link';
import { ThemeToggle } from '../../shared/ui/theme-toggle/theme-toggle';
import { MenuLink, UserMenu } from '../../shared/ui/user-menu/user-menu';

/** Content width per route (SCREENS §2): 720 px for forms and detail, 960 px for lists. */
export type PortalContentWidth = 'form' | 'list';

/**
 * Requester portal shell (SCREENS §2): top bar with logo placeholder, provider name, nav and user
 * menu; centered content. Below 600 px "My tickets" and the theme toggle move into the user menu
 * and "New ticket" stays visible as the primary button.
 */
@Component({
  selector: 'app-portal-shell',
  imports: [
    MatAnchor,
    MatIcon,
    RouterLink,
    RouterLinkActive,
    RouterOutlet,
    SkipLink,
    ThemeToggle,
    UserMenu,
  ],
  templateUrl: './portal-shell.html',
  styleUrl: './portal-shell.scss',
  host: { class: 'sd-shell-portal' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PortalShell {
  private readonly route = inject(ActivatedRoute);

  protected readonly compactLinks: readonly MenuLink[] = [
    { label: 'My tickets', link: '/portal/tickets', icon: 'list_alt' },
  ];

  protected readonly contentWidth = signal<PortalContentWidth>('list');

  protected onActivate(): void {
    const width: unknown = this.route.firstChild?.snapshot.data['contentWidth'];
    this.contentWidth.set(width === 'form' ? 'form' : 'list');
  }
}
