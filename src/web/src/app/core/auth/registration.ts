/**
 * Request bodies of consumer registration and email verification (B-014, API_CONTRACTS §2).
 *
 * TEMPORARY: `core/api/schema.ts` doesn't have these schemas yet (the API side is built in
 * parallel). Once it is regenerated, each type here becomes an alias of the generated one, the
 * way `current-user.ts` aliases `schema.ts`:
 *
 *   type Schemas = components['schemas'];
 *   export type RegisterRequest = Readonly<Schemas['RegisterRequest']>;
 *   export type VerifyEmailRequest = Readonly<Schemas['VerifyEmailRequest']>;
 *   export type ResendVerificationRequest = Readonly<Schemas['ResendVerificationRequest']>;
 *
 * Keep all three in this one file so that swap is trivial.
 */

/**
 * `POST /api/auth/register` → `202` with an empty body, for every valid input. No password: it
 * is set on the emailed link (D-054).
 */
export interface RegisterRequest {
  readonly email: string;
  readonly displayName: string;
}

/**
 * `POST /api/auth/verify-email` → `204`: sets the password, confirms the email and ends every
 * other link (D-054). `400 invalid-token` for an invalid, expired or already used link;
 * `400 validation` keyed `password`.
 */
export interface VerifyEmailRequest {
  /** A GUID, from the `userId` query parameter of the emailed link. */
  readonly userId: string;
  /** Base64url, from the `token` query parameter of the emailed link. */
  readonly token: string;
  /** 12–128 characters (D-015), sent exactly as typed (never trimmed). */
  readonly password: string;
}

/** `POST /api/auth/resend-verification` → always `202`. */
export interface ResendVerificationRequest {
  readonly email: string;
}
