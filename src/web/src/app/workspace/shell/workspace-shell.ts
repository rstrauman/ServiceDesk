import { ChangeDetectionStrategy, Component } from '@angular/core';
import { NavEntry, SidebarShell } from '../../shared/ui/sidebar-shell/sidebar-shell';

/**
 * Sidebar items (SCREENS §2). "One entry per team" under Queues needs the user's teams from the
 * API and arrives with the queue stories.
 */
export const WORKSPACE_NAV: readonly NavEntry[] = [
  { label: 'Dashboard', link: '/workspace', icon: 'dashboard', exact: true },
  {
    group: 'Queues',
    items: [
      { label: 'My tickets', link: '/workspace/queues/mine', icon: 'assignment_ind' },
      { label: 'Unassigned in my teams', link: '/workspace/queues/unassigned', icon: 'inbox' },
      { label: 'Urgent', link: '/workspace/queues/urgent', icon: 'priority_high' },
    ],
  },
  { label: 'Incidents', link: '/workspace/incidents', icon: 'crisis_alert' },
  { label: 'My requests', link: '/workspace/my-requests', icon: 'contact_support' },
  { label: 'New ticket', link: '/workspace/tickets/new', icon: 'add', exact: true },
];

@Component({
  selector: 'app-workspace-shell',
  imports: [SidebarShell],
  template: `<app-sidebar-shell
    area="Workspace"
    homeLink="/workspace"
    accountLink="/workspace/account"
    [nav]="nav"
  />`,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class WorkspaceShell {
  protected readonly nav = WORKSPACE_NAV;
}
