import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { ActivatedRoute } from '@angular/router';

/**
 * Stand-in for screens that arrive in later stories. The heading comes from the route `title`,
 * so every nav target already has a real page `h1` and document title.
 */
@Component({
  selector: 'app-placeholder-page',
  template: `
    <h1 tabindex="-1">{{ heading }}</h1>
    <p class="note">This screen isn't built yet. It arrives in a later release.</p>
  `,
  styles: `
    .note {
      margin: 0;
      color: var(--sd-sys-on-surface-muted);
      font: var(--sd-sys-type-body-lg);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PlaceholderPage {
  protected readonly heading = inject(ActivatedRoute).snapshot.title ?? '';
}
