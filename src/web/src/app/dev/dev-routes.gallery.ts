import { Routes } from '@angular/router';

/** Swapped in for `dev-routes.ts` by the `development` and `gallery` configurations only. */
export const devRoutes: Routes = [
  {
    path: 'dev/gallery',
    title: 'Component gallery',
    loadComponent: () => import('./gallery/gallery-page').then((m) => m.GalleryPage),
  },
];
