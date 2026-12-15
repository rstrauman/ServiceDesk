import { ChangeDetectionStrategy, Component } from '@angular/core';

/** Placeholder landing page for the workspace area; real screens arrive with later stories. */
@Component({
  selector: 'app-workspace-home',
  template: '<h1>Workspace</h1>',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class WorkspaceHome {}
