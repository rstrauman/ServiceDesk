import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SkipLink } from '../skip-link/skip-link';

/**
 * Minimal "Page not found" for unknown URLs (SCREENS §3.1 P-7). It has its own skip link,
 * header and main landmarks because it renders outside the area shells. The real screen
 * (also used for invisible tickets) comes with a later story.
 */
@Component({
  selector: 'app-not-found-page',
  imports: [RouterLink, SkipLink],
  template: `
    <app-skip-link />
    <header class="topbar">
      <a class="brand" routerLink="/">ServiceDesk</a>
    </header>
    <main id="main-content" class="main" tabindex="-1">
      <h1 tabindex="-1">Page not found</h1>
      <p class="note">The page you're looking for doesn't exist or has moved.</p>
      <a routerLink="/">Go to the home page</a>
    </main>
  `,
  styles: `
    :host {
      display: block;
      min-height: 100vh;
      min-height: 100dvh;
      background: var(--sd-sys-canvas);
    }

    .topbar {
      display: flex;
      align-items: center;
      min-height: var(--sd-sys-topbar-height);
      padding-inline: var(--sd-sys-space-5);
      border-block-end: var(--sd-sys-border-width) solid var(--sd-sys-border);
      background: var(--sd-sys-surface);
    }

    .brand {
      display: inline-flex;
      align-items: center;
      min-height: var(--sd-sys-target-touch);
      color: var(--sd-sys-on-surface);
      font: var(--sd-sys-type-title-md);
      font-family: var(--sd-sys-font-display);
      text-decoration: none;
    }

    .main {
      max-width: var(--sd-sys-content-form-max);
      margin-inline: auto;
      padding: var(--sd-sys-space-6) var(--sd-sys-space-4);

      &:focus {
        outline: none;
      }
    }

    .note {
      color: var(--sd-sys-on-surface-muted);
      font: var(--sd-sys-type-body-lg);
    }

    a:not(.brand) {
      font: var(--sd-sys-type-body-lg);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NotFoundPage {}
