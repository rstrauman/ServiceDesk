import { ChangeDetectionStrategy, Component } from '@angular/core';
import { NavEntry, SidebarShell } from '../../shared/ui/sidebar-shell/sidebar-shell';

/** Sidebar items (SCREENS §2, §3.4). */
export const ADMIN_NAV: readonly NavEntry[] = [
  { label: 'Dashboard', link: '/admin', icon: 'dashboard', exact: true },
  { label: 'Users', link: '/admin/users', icon: 'group' },
  { label: 'Invitations', link: '/admin/invitations', icon: 'mail' },
  { label: 'Organizations', link: '/admin/organizations', icon: 'apartment' },
  { label: 'Teams', link: '/admin/teams', icon: 'groups' },
  { label: 'Categories', link: '/admin/categories', icon: 'category' },
  { label: 'Priorities', link: '/admin/priorities', icon: 'flag' },
  { label: 'Settings & branding', link: '/admin/settings', icon: 'settings' },
  { label: 'Audit log', link: '/admin/audit-log', icon: 'history' },
];

@Component({
  selector: 'app-admin-shell',
  imports: [SidebarShell],
  template: `<app-sidebar-shell area="Admin" homeLink="/admin" [nav]="nav" />`,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AdminShell {
  protected readonly nav = ADMIN_NAV;
}
