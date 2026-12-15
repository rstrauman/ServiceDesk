import { Routes } from '@angular/router';
import add from '@material-symbols/svg-400/rounded/add.svg';
import assignmentInd from '@material-symbols/svg-400/rounded/assignment_ind.svg';
import contactSupport from '@material-symbols/svg-400/rounded/contact_support.svg';
import crisisAlert from '@material-symbols/svg-400/rounded/crisis_alert.svg';
import dashboard from '@material-symbols/svg-400/rounded/dashboard.svg';
import inbox from '@material-symbols/svg-400/rounded/inbox.svg';
import priorityHigh from '@material-symbols/svg-400/rounded/priority_high.svg';
import { provideIcons } from '../core/icons/icons';
import { SHELL_ICONS } from '../core/icons/shell-icons';
import { PlaceholderPage } from '../shared/ui/placeholder-page/placeholder-page';
import { WorkspaceShell } from './shell/workspace-shell';

export const workspaceRoutes: Routes = [
  {
    path: '',
    component: WorkspaceShell,
    data: { area: 'Workspace' },
    providers: [
      provideIcons({
        ...SHELL_ICONS,
        add,
        assignment_ind: assignmentInd,
        contact_support: contactSupport,
        crisis_alert: crisisAlert,
        dashboard,
        inbox,
        priority_high: priorityHigh,
      }),
    ],
    children: [
      { path: '', component: PlaceholderPage, title: 'Dashboard' },
      { path: 'queues/mine', component: PlaceholderPage, title: 'My tickets' },
      { path: 'queues/unassigned', component: PlaceholderPage, title: 'Unassigned in my teams' },
      { path: 'queues/urgent', component: PlaceholderPage, title: 'Urgent' },
      { path: 'incidents', component: PlaceholderPage, title: 'Incidents' },
      { path: 'my-requests', component: PlaceholderPage, title: 'My requests' },
      { path: 'tickets/new', component: PlaceholderPage, title: 'New ticket' },
      { path: 'account', component: PlaceholderPage, title: 'Account' },
    ],
  },
];
