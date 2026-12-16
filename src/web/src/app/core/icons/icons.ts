import { EnvironmentProviders, inject, provideEnvironmentInitializer } from '@angular/core';
import { MatIconRegistry } from '@angular/material/icon';
import { DomSanitizer } from '@angular/platform-browser';

/**
 * Material Symbols (Rounded) registration (DESIGN_SYSTEM §2.3).
 *
 * Icons are individual SVG files from `@material-symbols/svg-400`, inlined at build time as text,
 * so only icons that are imported somewhere end up in a bundle, and there is no icon font or CDN
 * (CSP). Each area registers its own set from its lazy route, so area icons stay in area chunks.
 */
export type IconSet = Readonly<Record<string, string>>;

/**
 * Registers icons by name with `MatIconRegistry`.
 *
 * `addSvgIconLiteral` only accepts `SafeHtml`, so this is the single place that marks markup as
 * trusted. It is safe because the input is restricted to the `IconSet` constants in this folder:
 * static SVG files from a pinned, first-party-reviewed package, bundled at build time. Never pass
 * runtime or user-supplied data here.
 */
export function provideIcons(icons: IconSet): EnvironmentProviders {
  return provideEnvironmentInitializer(() => {
    const registry = inject(MatIconRegistry);
    const sanitizer = inject(DomSanitizer);
    for (const [name, svg] of Object.entries(icons)) {
      registry.addSvgIconLiteral(name, sanitizer.bypassSecurityTrustHtml(svg));
    }
  });
}
