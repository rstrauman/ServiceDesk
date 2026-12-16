import { Routes } from '@angular/router';

/**
 * Dev-only routes. Empty in production; the `development` and `gallery` build configurations
 * swap in `dev-routes.gallery.ts` (angular.json `fileReplacements`), so nothing here reaches
 * the production bundle.
 */
export const devRoutes: Routes = [];
