import { Routes } from '@angular/router';
import { devRoutes } from './dev/dev-routes';

/** Each area is lazy-loaded into its own chunk (ARCHITECTURE §2.6). */
export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'portal' },
  {
    path: 'portal',
    loadChildren: () => import('./portal/portal.routes').then((m) => m.portalRoutes),
  },
  {
    path: 'workspace',
    loadChildren: () => import('./workspace/workspace.routes').then((m) => m.workspaceRoutes),
  },
  { path: 'admin', loadChildren: () => import('./admin/admin.routes').then((m) => m.adminRoutes) },
  ...devRoutes,
  {
    path: '**',
    title: 'Page not found',
    loadComponent: () => import('./shared/ui/not-found/not-found-page').then((m) => m.NotFoundPage),
  },
];
