import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MatIcon } from '@angular/material/icon';
import { DEFAULT_PROVIDER_NAME } from '../../core/routing/page-title-strategy';
import { SkipLink } from '../../shared/ui/skip-link/skip-link';
import { ThemeToggle } from '../../shared/ui/theme-toggle/theme-toggle';

/**
 * Layout of the public pages (P-1 sign-in, P-8 no access): skip link, a header with the app name
 * and theme toggle, and one narrow, centred column in `main`. Mobile-first: full width from
 * 320 px, a bordered card from 600 px.
 *
 * Branding (logo, provider name) comes with the Configuration story; until then the app name is
 * shown. Pages project their `h1` and content; `public-page.scss` styles the heading and intro.
 */
@Component({
  selector: 'app-public-layout',
  imports: [MatIcon, SkipLink, ThemeToggle],
  template: `
    <app-skip-link />
    <header class="topbar">
      <span class="brand">
        <!-- Logo placeholder until provider branding arrives (Configuration story). -->
        <mat-icon class="logo" svgIcon="support_agent" aria-hidden="true" />
        <span>{{ appName }}</span>
      </span>
      <app-theme-toggle />
    </header>
    <main id="main-content" class="main" tabindex="-1">
      <div class="card">
        <ng-content />
      </div>
    </main>
  `,
  styleUrl: './public-layout.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PublicLayout {
  protected readonly appName = DEFAULT_PROVIDER_NAME;
}
