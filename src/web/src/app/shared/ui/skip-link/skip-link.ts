import { ChangeDetectionStrategy, Component, DOCUMENT, inject, input } from '@angular/core';

/**
 * "Skip to main content" link (SCREENS §2, WCAG 2.4.1). Visually hidden until focused.
 *
 * A plain `href="#id"` would resolve against `<base href="/">` and reload the app, so the click
 * is handled here: focus moves to the target (which has `tabindex="-1"`). The `href` stays so it
 * is a real link for assistive tech.
 */
@Component({
  selector: 'app-skip-link',
  template: `<a class="sd-skip-link" [href]="'#' + target()" (click)="skip($event)"
    >Skip to main content</a
  >`,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SkipLink {
  private readonly document = inject(DOCUMENT);

  /** id of the element to move focus to, normally the shell's `<main>`. */
  readonly target = input('main-content');

  protected skip(event: Event): void {
    const main = this.document.getElementById(this.target());
    if (main) {
      event.preventDefault();
      main.focus();
    }
  }
}
