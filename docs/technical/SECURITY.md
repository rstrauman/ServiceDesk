# Security

**Status:** Approved (D-013 – D-018), 2026-12-14. Implementation specifics (headers, CSP policy, cookie SameSite mode) finalized in step 7.
Authorization rules live in `docs/product/ROLES_PERMISSIONS.md`; this document covers mechanisms.

## 1. Authentication (D-013)

- **ASP.NET Core Identity** for user store, password hashing, lockout, tokens.
- **Cookie-based sessions**, same-site deployment (Angular SPA and API on the same origin).
  - Cookie: `HttpOnly`, `Secure`, `SameSite=Strict` (or `Lax` if email-link flows require it — decide in step 7).
  - **Antiforgery/XSRF** protection enabled; Angular `HttpClient` XSRF support configured to match.
- **No JWTs in browser storage.** Token auth can be added later for non-browser clients.
- API returns `401` for unauthenticated requests (no redirects to a login page from API endpoints).

## 2. Accounts & credentials

### 2.1 Provisioning (D-014)

| User type | Creation path |
|---|---|
| Consumer requester (no org) | Self-registration; **email verification required before first login** |
| Org-member requester (internal/external) | Admin invite → email link → user sets password; admin assigns the organization |
| Staff | Admin invite with role assignment |

- Invite links: single-use, expire after 7 days.
- Email-domain auto-join to organizations: **deferred**. Self-registered users are always consumers.

### 2.2 Credential & session policy (D-015)

| Setting | Value |
|---|---|
| Password length | 12 – 128 characters; no composition rules (NIST SP 800-63B) |
| Lockout | 5 failed attempts → 15-minute lockout |
| Password reset token | Single-use, 1-hour expiry |
| Session | 8-hour sliding expiration |
| "Remember me" | 14-day persistent cookie |
| Revocation | Security stamp revalidated every ≤5 min; password change, role change, or deactivation invalidates other sessions |
| Account removal | **Deactivate, never hard-delete** (preserves ticket history) |
| Enumeration | Login, registration, and reset responses must not reveal whether an email exists |

### 2.3 Deferred (D-016)

MFA/TOTP (target: staff, Phase 1.1) · SSO (Microsoft Entra ID / Google) · email address change · breached-password checks.

## 3. Audit logging (D-015)

Recorded in MVP: login success/failure, lockout, password reset requested/completed, invitation sent/accepted, role changes, account deactivation/reactivation. Each entry: actor, target user, event type, timestamp (UTC), IP address.

## 4. Data protection

- Internal notes excluded at query/projection level for requester views (see `ROLES_PERMISSIONS.md` §5).
- Attachments stored outside webroot; downloaded only through an authorized endpoint with `Content-Disposition: attachment`; file-type allowlist and size limits per REQUIREMENTS N-8.
- No hard delete of tickets; users deactivated (N-9).
- Secrets via .NET user-secrets (dev) and environment/secret store (deployed); never committed.
- **Known gaps (D-018):** GDPR-style erasure/anonymization; attachment malware scanning.

## 5. Application security controls

- Baseline: **OWASP ASVS Level 1** (N-12).
- Rate limiting (ASP.NET Core rate limiter) on login, registration, password reset, and invite acceptance.
- Security headers: CSP, HSTS, `X-Content-Type-Options: nosniff`, `Referrer-Policy`, frame-ancestors restriction.
- Server-side validation of every input; client validation is UX only.
- Parameterized data access only (EF Core); no string-concatenated SQL.
- Automated dependency vulnerability alerts (Dependabot / `dotnet list package --vulnerable` / `npm audit`).
