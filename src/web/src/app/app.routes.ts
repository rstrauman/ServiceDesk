import { Routes } from '@angular/router';
import { areaGuard, homeGuard } from './core/auth/guards';
import { devRoutes } from './dev/dev-routes';

/**
 * Each area is lazy-loaded into its own chunk (ARCHITECTURE §2.6) behind an area guard
 * (SCREENS §1). `''` sends the user to their home area, or to sign-in.
 */
export const routes: Routes = [
  { path: '', pathMatch: 'full', canActivate: [homeGuard], children: [] },
  {
    path: 'login',
    loadChildren: () => import('./public/public.routes').then((m) => m.loginRoutes),
  },
  {
    path: 'register',
    loadChildren: () => import('./public/public.routes').then((m) => m.registerRoutes),
  },
  {
    path: 'check-email',
    loadChildren: () => import('./public/public.routes').then((m) => m.checkEmailRoutes),
  },
  {
    path: 'verify-email',
    loadChildren: () => import('./public/public.routes').then((m) => m.verifyEmailRoutes),
  },
  {
    path: 'no-access',
    loadChildren: () => import('./public/public.routes').then((m) => m.noAccessRoutes),
  },
  {
    path: 'portal',
    canMatch: [areaGuard('portal')],
    loadChildren: () => import('./portal/portal.routes').then((m) => m.portalRoutes),
  },
  {
    path: 'workspace',
    canMatch: [areaGuard('workspace')],
    loadChildren: () => import('./workspace/workspace.routes').then((m) => m.workspaceRoutes),
  },
  {
    path: 'admin',
    canMatch: [areaGuard('admin')],
    loadChildren: () => import('./admin/admin.routes').then((m) => m.adminRoutes),
  },
  ...devRoutes,
  {
    path: '**',
    title: 'Page not found',
    loadComponent: () => import('./shared/ui/not-found/not-found-page').then((m) => m.NotFoundPage),
  },
];
