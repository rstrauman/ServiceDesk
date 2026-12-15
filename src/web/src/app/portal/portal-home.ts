import { ChangeDetectionStrategy, Component } from '@angular/core';

/** Placeholder landing page for the portal area; real screens arrive with later stories. */
@Component({
  selector: 'app-portal-home',
  template: '<h1>Portal</h1>',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PortalHome {}
