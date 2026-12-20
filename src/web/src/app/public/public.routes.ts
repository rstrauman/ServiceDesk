import { Routes } from '@angular/router';
import checkCircle from '@material-symbols/svg-400/rounded/check_circle.svg';
import error from '@material-symbols/svg-400/rounded/error.svg';
import linkOff from '@material-symbols/svg-400/rounded/link_off.svg';
import markEmailUnread from '@material-symbols/svg-400/rounded/mark_email_unread.svg';
import visibility from '@material-symbols/svg-400/rounded/visibility.svg';
import visibilityOff from '@material-symbols/svg-400/rounded/visibility_off.svg';
import { guestGuard, noAccessGuard } from '../core/auth/guards';
import { IconSet, provideIcons } from '../core/icons/icons';
import { SHELL_ICONS } from '../core/icons/shell-icons';
import { CheckEmailPage } from './check-email/check-email-page';
import { LoginPage } from './login/login-page';
import { NoAccessPage } from './no-access/no-access-page';
import { RegisterPage } from './register/register-page';
import { VerifyEmailPage } from './verify-email/verify-email-page';

const PASSWORD_ICONS: IconSet = { ...SHELL_ICONS, visibility, visibility_off: visibilityOff };
const REGISTER_ICONS: IconSet = { ...PASSWORD_ICONS, check_circle: checkCircle };
const STATUS_ICONS: IconSet = {
  ...SHELL_ICONS,
  check_circle: checkCircle,
  error,
  link_off: linkOff,
  mark_email_unread: markEmailUnread,
};

/**
 * Public pages, in one chunk so the areas' code isn't loaded to sign in (SCREENS §3.1):
 * P-1 sign-in, P-2 create account, P-3 check your inbox, P-4 verify email and P-8 no access
 * (D-051).
 */
export const loginRoutes: Routes = [
  {
    path: '',
    component: LoginPage,
    title: 'Sign in',
    canActivate: [guestGuard],
    providers: [provideIcons(PASSWORD_ICONS)],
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

/** P-2: a signed-in user goes to their home area (`guestGuard`, no `returnUrl` here). */
export const registerRoutes: Routes = [
  {
    path: '',
    component: RegisterPage,
    title: 'Create account',
    canActivate: [guestGuard],
    providers: [provideIcons(REGISTER_ICONS)],
  },
];

/** P-3: no guard; the screen is the same for everyone. */
export const checkEmailRoutes: Routes = [
  {
    path: '',
    component: CheckEmailPage,
    title: 'Check your inbox',
    providers: [provideIcons(STATUS_ICONS)],
  },
];

/** P-4: reachable signed in or not (B-014 AC 11). */
export const verifyEmailRoutes: Routes = [
  {
    path: '',
    component: VerifyEmailPage,
    title: 'Verify email',
    providers: [provideIcons(STATUS_ICONS)],
  },
];
