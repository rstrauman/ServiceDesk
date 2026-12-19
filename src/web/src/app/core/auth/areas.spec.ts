import { USERS } from '../../../testing/shell';
import { areaOfUrl, areasOf, canOpenUrl, homeUrl, postLoginUrl } from './areas';
import { CurrentUser } from './current-user';

describe('areas (SCREENS §1, D-009)', () => {
  it.each([
    ['requester', USERS.requester, ['portal'], '/portal'],
    ['Agent', USERS.agent, ['workspace'], '/workspace'],
    ['Team Lead', USERS.teamLead, ['workspace'], '/workspace'],
    ['Admin only', USERS.admin, ['admin'], '/admin'],
    ['Agent + Admin', USERS.agentAdmin, ['workspace', 'admin'], '/workspace'],
    ['staff without a role (D-051)', USERS.noRole, [], '/no-access'],
  ] as const)('%s → areas %j, home %s', (_case, user, areas, home) => {
    expect(areasOf(user)).toEqual(areas);
    expect(homeUrl(user)).toBe(home);
  });

  it('never gives staff the portal (V-6), even with every role', () => {
    const all: CurrentUser = { ...USERS.agentAdmin, roles: ['Agent', 'TeamLead', 'Admin'] };
    expect(areasOf(all)).toEqual(['workspace', 'admin']);
  });

  it('ignores staff roles on a requester account (requester is exclusive)', () => {
    expect(areasOf({ ...USERS.requester, roles: ['Admin'] })).toEqual(['portal']);
  });

  it('gives an unknown kind no area', () => {
    expect(areasOf({ ...USERS.agent, kind: 'robot' as CurrentUser['kind'] })).toEqual([]);
  });

  it.each([
    ['/portal', 'portal'],
    ['/portal/tickets/1001?x=1#y', 'portal'],
    ['/workspace;a=1/queues', 'workspace'],
    ['/admin', 'admin'],
    ['/login', null],
    ['/', null],
    ['/portalx', null],
    ['/%2F%2Fevil.com', null],
  ])('areaOfUrl(%s) = %s', (url, area) => {
    expect(areaOfUrl(url)).toBe(area);
  });

  it('canOpenUrl checks the target area against the user', () => {
    expect(canOpenUrl(USERS.agent, '/workspace/incidents')).toBe(true);
    expect(canOpenUrl(USERS.agent, '/admin/users')).toBe(false);
    expect(canOpenUrl(USERS.admin, '/workspace')).toBe(false);
    expect(canOpenUrl(USERS.requester, '/workspace')).toBe(false);
    expect(canOpenUrl(USERS.agent, '/portal')).toBe(false);
  });

  describe('postLoginUrl', () => {
    it.each([
      [
        'a requester to a portal ticket',
        USERS.requester,
        '/portal/tickets/1001',
        '/portal/tickets/1001',
      ],
      [
        'an agent to a filtered queue',
        USERS.agent,
        '/workspace/queues/mine?status=open',
        '/workspace/queues/mine?status=open',
      ],
      ['Agent + Admin to admin', USERS.agentAdmin, '/admin/users', '/admin/users'],
    ])('uses the returnUrl for %s', (_case, user, returnUrl, expected) => {
      expect(postLoginUrl(user, returnUrl)).toBe(expected);
    });

    it.each([
      ['a requester asking for the workspace', USERS.requester, '/workspace', '/portal'],
      ['an agent asking for admin', USERS.agent, '/admin', '/workspace'],
      ['an admin asking for the workspace', USERS.admin, '/workspace/queues/mine', '/admin'],
      ['staff asking for the portal (V-6)', USERS.agentAdmin, '/portal', '/workspace'],
      ['a non-area path', USERS.agent, '/login', '/workspace'],
      ['an unknown path', USERS.agent, '/no/such/page', '/workspace'],
      ['//evil.com', USERS.agent, '//evil.com', '/workspace'],
      ['/\\evil.com', USERS.agent, '/\\evil.com', '/workspace'],
      ['https://evil.com', USERS.agent, 'https://evil.com/workspace', '/workspace'],
      ['javascript:', USERS.requester, 'javascript:alert(1)', '/portal'],
      ['%2F%2Fevil.com', USERS.requester, '%2F%2Fevil.com', '/portal'],
      ['no returnUrl', USERS.admin, null, '/admin'],
    ])('falls back to the home area for %s', (_case, user, returnUrl, expected) => {
      expect(postLoginUrl(user, returnUrl)).toBe(expected);
    });

    it('is /no-access for a user with no area, whatever the returnUrl (D-051)', () => {
      expect(postLoginUrl(USERS.noRole, '/workspace')).toBe('/no-access');
      expect(postLoginUrl(USERS.noRole, null)).toBe('/no-access');
    });
  });
});
