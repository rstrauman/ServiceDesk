import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';
import { applyStoredThemePreference } from './app/core/theme/theme-preference';

// No flash of the wrong theme (DESIGN_SYSTEM §3.1). The CSP forbids inline scripts, so:
// - "System" (the default) is pure CSS: `prefers-color-scheme` in _tokens.scss plus
//   <meta name="color-scheme"> in index.html, so the first paint is already correct;
// - an explicit Light/Dark choice is applied here, synchronously, before Angular renders
//   anything into <app-root>.
applyStoredThemePreference();

bootstrapApplication(App, appConfig).catch((err) => console.error(err));
