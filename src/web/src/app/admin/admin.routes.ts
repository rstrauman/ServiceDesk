import { Routes } from '@angular/router';
import apartment from '@material-symbols/svg-400/rounded/apartment.svg';
import category from '@material-symbols/svg-400/rounded/category.svg';
import dashboard from '@material-symbols/svg-400/rounded/dashboard.svg';
import flag from '@material-symbols/svg-400/rounded/flag.svg';
import group from '@material-symbols/svg-400/rounded/group.svg';
import groups from '@material-symbols/svg-400/rounded/groups.svg';
import history from '@material-symbols/svg-400/rounded/history.svg';
import mail from '@material-symbols/svg-400/rounded/mail.svg';
import settings from '@material-symbols/svg-400/rounded/settings.svg';
import { provideIcons } from '../core/icons/icons';
import { SHELL_ICONS } from '../core/icons/shell-icons';
import { PlaceholderPage } from '../shared/ui/placeholder-page/placeholder-page';
import { AdminShell } from './shell/admin-shell';

export const adminRoutes: Routes = [
  {
    path: '',
    component: AdminShell,
    data: { area: 'Admin' },
    providers: [
      provideIcons({
        ...SHELL_ICONS,
        apartment,
        category,
        dashboard,
        flag,
        group,
        groups,
        history,
        mail,
        settings,
      }),
    ],
    children: [
      { path: '', component: PlaceholderPage, title: 'Dashboard' },
      { path: 'users', component: PlaceholderPage, title: 'Users' },
      { path: 'invitations', component: PlaceholderPage, title: 'Invitations' },
      { path: 'organizations', component: PlaceholderPage, title: 'Organizations' },
      { path: 'teams', component: PlaceholderPage, title: 'Teams' },
      { path: 'categories', component: PlaceholderPage, title: 'Categories' },
      { path: 'priorities', component: PlaceholderPage, title: 'Priorities' },
      { path: 'settings', component: PlaceholderPage, title: 'Settings & branding' },
      { path: 'audit-log', component: PlaceholderPage, title: 'Audit log' },
    ],
  },
];
