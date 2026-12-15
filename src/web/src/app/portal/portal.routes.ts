import { Routes } from '@angular/router';
import add from '@material-symbols/svg-400/rounded/add.svg';
import listAlt from '@material-symbols/svg-400/rounded/list_alt.svg';
import { provideIcons } from '../core/icons/icons';
import { SHELL_ICONS } from '../core/icons/shell-icons';
import { PlaceholderPage } from '../shared/ui/placeholder-page/placeholder-page';
import { PortalShell } from './shell/portal-shell';

/** Requester portal (SCREENS §3.2). Screens are placeholders until their stories land. */
export const portalRoutes: Routes = [
  {
    path: '',
    component: PortalShell,
    data: { area: 'Portal' },
    providers: [provideIcons({ ...SHELL_ICONS, add, list_alt: listAlt })],
    children: [
      { path: '', component: PlaceholderPage, title: 'Home' },
      { path: 'tickets', component: PlaceholderPage, title: 'My tickets' },
      {
        path: 'tickets/new',
        component: PlaceholderPage,
        title: 'New ticket',
        data: { contentWidth: 'form' },
      },
      {
        path: 'account',
        component: PlaceholderPage,
        title: 'Account',
        data: { contentWidth: 'form' },
      },
    ],
  },
];
