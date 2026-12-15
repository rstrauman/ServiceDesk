import { ChangeDetectionStrategy, Component } from '@angular/core';

/** Placeholder landing page for the admin area; real screens arrive with later stories. */
@Component({
  selector: 'app-admin-home',
  template: '<h1>Admin</h1>',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AdminHome {}
