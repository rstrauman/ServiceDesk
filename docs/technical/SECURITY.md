# Security

**Status:** Approved (D-013 – D-018), 2026-12-14. Cookie SameSite mode and starting CSP finalized 2026-12-13 (D-022).
Authorization rules live in `docs/product/ROLES_PERMISSIONS.md`; this document covers mechanisms.

## 1. Authentication (D-013)

- **ASP.NET Core Identity** for user store, password hashing, lockout, tokens.
- **Cookie-based sessions**, same-site deployment (Angular SPA and API on the same origin).
  - Cookie: `HttpOnly`, `Secure`, `SameSite=Strict` (D-022). Email links open the static SPA shell, which needs no cookie, and the SPA's follow-up API calls are same-site. Each email-link flow gets an end-to-end test.
  - **Antiforgery/XSRF** protection enabled; Angular `HttpClient` XSRF support configured to match.
- **No JWTs in browser storage.** Token auth can be added later for non-browser clients.
- **Server-side sessions (D-052):** the cookie holds only a random session key, and the session is stored in `identity.Sessions`. Sign-out deletes the session, so a copied cookie stops working at once (OWASP ASVS V3.3.1). Password change, role change and deactivation end the user's other sessions by deleting their rows.
- **Data Protection keys** (which encrypt the session cookie) are stored in SQL Server, in `identity.DataProtectionKeys` (D-050), so sessions survive restarts and redeploys.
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
| Email verification link | Sets the password (D-054). Single-use, 24-hour expiry; setting the password ends every other link. An expired or used link can be resent. |
| Session | 8-hour sliding expiration |
| "Remember me" | 14-day persistent cookie |
| Absolute session lifetime | 30 days after sign-in, however active; then the user signs in again (D-053) |
| Revocation | Security stamp revalidated every ≤5 min; password change, role change, or deactivation invalidates other sessions |
| Account removal | **Deactivate, never hard-delete** (preserves ticket history) |
| Enumeration | Login, registration, and reset responses must not reveal whether an email exists |

### 2.3 Deferred (D-016)

MFA/TOTP (target: staff, Phase 1.1) · SSO (Microsoft Entra ID / Google) · email address change · breached-password checks.

## 3. Audit logging (D-015)

Recorded in MVP: login success/failure, lockout, logout (D-052), password reset requested/completed, invitation sent/accepted, role changes, account deactivation/reactivation. Each entry: actor, target user, event type, timestamp (UTC), IP address.

## 4. Data protection

- Internal notes excluded at query/projection level for requester views (see `ROLES_PERMISSIONS.md` §5).
- Attachments stored outside webroot; downloaded only through an authorized endpoint with `Content-Disposition: attachment`; file-type allowlist and size limits per REQUIREMENTS N-8.
- No hard delete of tickets; users deactivated (N-9).
- Secrets via .NET user-secrets (dev) and environment/secret store (deployed); never committed.
- **Known gaps (D-018):** GDPR-style erasure/anonymization; attachment malware scanning.

## 5. Application security controls

- Baseline: **OWASP ASVS Level 1** (N-12).
- Rate limiting (ASP.NET Core rate limiter) on login, registration, password reset, and invite acceptance. Per-IP limits (D-045, configurable):
  - `auth-login` (login): 10 per minute.
  - `auth-email` (register, resend verification, forgot password): 10 per 15 minutes.
  - Also a cap per **recipient**: at most 3 self-service auth emails per address per rolling hour. Extra emails are silently not sent, and the response is unchanged (D-055).
  - `auth-token` (verify email, reset password, invitation lookup and accept): 20 per 15 minutes.
- In every **non-Development** environment the app **refuses to start** if the database connection string has `TrustServerCertificate=True` or `Encrypt` other than `Mandatory`/`Strict` (D-045). Both are allowed locally only.
- In every **non-Development** environment the app also **refuses to start** unless SMTP uses TLS (`StartTls` or `SslOnConnect`) (D-047). Development uses Mailpit on localhost without TLS. It also refuses to start if the SMTP host or From address is missing (D-048).
- **Audit email-hash key (D-049):** the HMAC key for unknown-email audit hashes comes from environment variables or user-secrets. Outside Development the app refuses to start without it. Development uses a fixed, non-secret key.
- **First admin (D-047):** a startup seeder creates the first Admin only when no Admin exists. It reads the email and display name from configuration, and the password **only from environment variables or user-secrets**, never `appsettings*.json`; startup fails if it finds one there. The password is checked against the 12–128 rule. If nothing is configured, a warning is logged and the app starts. The seeder never changes an existing user.
- The Angular build disables critical-CSS inlining (`inlineCritical: false`). Its inline `onload` script would be blocked by `script-src 'self'` and leave the app unstyled (D-045).
- **Sanitizer bypass exception (D-045):** exactly one, in `core/icons/icons.ts`. It registers build-time SVG constants from `@material-symbols/svg-400` with `MatIconRegistry`. Never runtime or user data. Any other `bypassSecurityTrust*` needs owner approval.
- Security headers: CSP, HSTS, `X-Content-Type-Options: nosniff`, `Referrer-Policy`, frame-ancestors restriction.
- Starting CSP (D-022):
  `default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'`.
  - `style-src 'unsafe-inline'` is an accepted trade-off: Angular and Material inject component styles. Hardening option: Angular `ngCspNonce` with a per-request nonce.
  - No CDNs; fonts are self-hosted.
- Server-side validation of every input; client validation is UX only.
- Parameterized data access only (EF Core); no string-concatenated SQL.
- Automated dependency vulnerability alerts (Dependabot / `dotnet list package --vulnerable` / `npm audit`).
