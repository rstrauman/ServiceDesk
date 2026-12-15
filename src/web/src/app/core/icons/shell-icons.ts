import accountCircle from '@material-symbols/svg-400/rounded/account_circle.svg';
import brightnessAuto from '@material-symbols/svg-400/rounded/brightness_auto.svg';
import darkMode from '@material-symbols/svg-400/rounded/dark_mode.svg';
import lightMode from '@material-symbols/svg-400/rounded/light_mode.svg';
import logout from '@material-symbols/svg-400/rounded/logout.svg';
import manageAccounts from '@material-symbols/svg-400/rounded/manage_accounts.svg';
import menu from '@material-symbols/svg-400/rounded/menu.svg';
import search from '@material-symbols/svg-400/rounded/search.svg';
import supportAgent from '@material-symbols/svg-400/rounded/support_agent.svg';
import { IconSet } from './icons';

/** Icons every shell uses: theme toggle, user menu, drawer button, search, logo placeholder. */
export const SHELL_ICONS: IconSet = {
  account_circle: accountCircle,
  brightness_auto: brightnessAuto,
  dark_mode: darkMode,
  light_mode: lightMode,
  logout,
  manage_accounts: manageAccounts,
  menu,
  search,
  support_agent: supportAgent,
};
