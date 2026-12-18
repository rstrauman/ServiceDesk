import { DefaultUrlSerializer, PRIMARY_OUTLET } from '@angular/router';
import { CurrentUser } from './current-user';
import { sanitizeReturnUrl } from './return-url';

/** The three signed-in areas (SCREENS §1), in home-area priority order. */
export type Area = 'portal' | 'workspace' | 'admin';

export const AREAS: readonly Area[] = ['portal', 'workspace', 'admin'];

export const AREA_LABELS: Readonly<Record<Area, string>> = {
  portal: 'Portal',
  workspace: 'Workspace',
  admin: 'Admin',
};

const serializer = new DefaultUrlSerializer();

/**
 * Areas a user can open (SCREENS §1, ROLES_PERMISSIONS §1, D-009):
 * - requesters: the portal only;
 * - staff with Agent or Team Lead: the workspace (staff use "My requests" there, never the
 *   portal, V-6);
 * - staff with Admin: admin. Admin alone grants no workspace (D-008).
 *
 * Guards only improve the UX; the API enforces access (ROLES_PERMISSIONS §5).
 */
export function areasOf(user: CurrentUser): Area[] {
  if (user.kind === 'requester') {
    return ['portal'];
  }
  if (user.kind !== 'staff') {
    return [];
  }
  const roles = new Set(user.roles.map((r) => r.toLowerCase()));
  const areas: Area[] = [];
  if (roles.has('agent') || roles.has('teamlead')) areas.push('workspace');
  if (roles.has('admin')) areas.push('admin');
  return areas;
}

/** `/portal`, `/workspace` or `/admin`; `null` for a staff account without any role. */
export function homeUrl(user: CurrentUser): string | null {
  const [home] = areasOf(user);
  return home ? `/${home}` : null;
}

/** The area an in-app URL belongs to, or `null` (public pages, unknown paths, bad input). */
export function areaOfUrl(url: string): Area | null {
  try {
    const first = serializer.parse(url).root.children[PRIMARY_OUTLET]?.segments[0]?.path;
    return AREAS.find((a) => a === first) ?? null;
  } catch {
    return null;
  }
}

export function canOpenUrl(user: CurrentUser, url: string): boolean {
  const area = areaOfUrl(url);
  return area !== null && areasOf(user).includes(area);
}

/**
 * Where to go after sign-in (SCREENS §1): the `returnUrl` if it is a safe same-origin path in an
 * area the user can open, otherwise the user's home area. `null` when the user has no area.
 */
export function postLoginUrl(user: CurrentUser, returnUrl: unknown): string | null {
  const safe = sanitizeReturnUrl(returnUrl);
  if (safe !== null && canOpenUrl(user, safe)) {
    return safe;
  }
  return homeUrl(user);
}
