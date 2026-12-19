import { Routes } from '@angular/router';
import visibility from '@material-symbols/svg-400/rounded/visibility.svg';
import visibilityOff from '@material-symbols/svg-400/rounded/visibility_off.svg';
import { guestGuard, noAccessGuard } from '../core/auth/guards';
import { provideIcons } from '../core/icons/icons';
import { SHELL_ICONS } from '../core/icons/shell-icons';
import { LoginPage } from './login/login-page';
import { NoAccessPage } from './no-access/no-access-page';

/**
 * Public pages, in one chunk so the areas' code isn't loaded to sign in:
 * P-1 sign-in (SCREENS §3.1) and P-8 no access (D-051).
 */
export const loginRoutes: Routes = [
  {
    path: '',
    component: LoginPage,
    title: 'Sign in',
    canActivate: [guestGuard],
    providers: [provideIcons({ ...SHELL_ICONS, visibility, visibility_off: visibilityOff })],
  },
];

export const noAccessRoutes: Routes = [
  {
    path: '',
    component: NoAccessPage,
    title: 'No access yet',
    canActivate: [noAccessGuard],
    providers: [provideIcons(SHELL_ICONS)],
  },
];
