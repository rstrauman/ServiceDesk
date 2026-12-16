import { EnvironmentProviders, inject, provideEnvironmentInitializer } from '@angular/core';
import { MatIconRegistry } from '@angular/material/icon';
import { DomSanitizer } from '@angular/platform-browser';

/**
 * Material Symbols (Rounded) registration (DESIGN_SYSTEM §2.3).
 *
 * Icons are individual SVG files from `@material-symbols/svg-400`, inlined at build time as text,
 * so only icons that are imported somewhere end up in a bundle, and there is no icon font or CDN
 * (CSP). Each area registers its own set from its lazy route, so area icons stay in area chunks.
 * Shared components register the icons they render themselves (`registerIcons`), so they work in
 * any area, dialog or test, and their icons ship in the same lazy chunk as the component.
 */
export type IconSet = Readonly<Record<string, string>>;

/** Sets already registered with a given registry (the registry is a root singleton). */
const registered = new WeakMap<MatIconRegistry, WeakSet<IconSet>>();

/**
 * Registers icons by name with `MatIconRegistry`.
 *
 * `addSvgIconLiteral` only accepts `SafeHtml`, so this is the single place that marks markup as
 * trusted (D-045). It is safe because the input is restricted to the `IconSet` constants in the
 * app: static SVG files from a pinned, first-party-reviewed package, bundled at build time. Never
 * pass runtime or user-supplied data here.
 */
function addIcons(registry: MatIconRegistry, sanitizer: DomSanitizer, icons: IconSet): void {
  let done = registered.get(registry);
  if (!done) {
    done = new WeakSet();
    registered.set(registry, done);
  }
  if (done.has(icons)) {
    return;
  }
  for (const [name, svg] of Object.entries(icons)) {
    registry.addSvgIconLiteral(name, sanitizer.bypassSecurityTrustHtml(svg));
  }
  done.add(icons);
}

/** Route-level registration (area shells). */
export function provideIcons(icons: IconSet): EnvironmentProviders {
  return provideEnvironmentInitializer(() =>
    addIcons(inject(MatIconRegistry), inject(DomSanitizer), icons),
  );
}

/**
 * Component-level registration, for shared components: call from a field initializer or
 * constructor (an injection context). Idempotent per set, so every instance can call it.
 */
export function registerIcons(icons: IconSet): void {
  addIcons(inject(MatIconRegistry), inject(DomSanitizer), icons);
}
