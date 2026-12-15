import { Injectable, inject } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { ActivatedRouteSnapshot, RouterStateSnapshot, TitleStrategy } from '@angular/router';

/** Until provider branding loads (B-025), the provider name is the product name. */
export const DEFAULT_PROVIDER_NAME = 'ServiceDesk';

/**
 * Document title on every route (SCREENS §2): `{Page} · {Area} · {Provider}`.
 * The page comes from the deepest route `title`; the area from the nearest `data.area`.
 */
@Injectable({ providedIn: 'root' })
export class PageTitleStrategy extends TitleStrategy {
  private readonly title = inject(Title);

  override updateTitle(snapshot: RouterStateSnapshot): void {
    const page = this.buildTitle(snapshot);
    const area = findArea(snapshot.root);
    const parts = [page, area, DEFAULT_PROVIDER_NAME].filter(
      (part, index, all): part is string => !!part && all.indexOf(part) === index,
    );
    this.title.setTitle(parts.join(' · '));
  }
}

function findArea(route: ActivatedRouteSnapshot): string | undefined {
  let area: string | undefined;
  let current: ActivatedRouteSnapshot | null = route;
  while (current) {
    const value: unknown = current.data['area'];
    if (typeof value === 'string') {
      area = value;
    }
    current = current.firstChild;
  }
  return area;
}
