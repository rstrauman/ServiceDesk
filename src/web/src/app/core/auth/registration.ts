import type { components } from '../api/schema';

/** Request bodies of consumer registration and email verification (B-014, API_CONTRACTS §2). */
type Schemas = components['schemas'];

/**
 * `POST /api/auth/register` → `202` with an empty body, for every valid input. No password: it
 * is set on the emailed link (D-054).
 */
export type RegisterRequest = Readonly<Schemas['RegisterRequest']>;

/**
 * `POST /api/auth/verify-email` → `204`: sets the password (12–128 characters, sent exactly as
 * typed), confirms the email and ends every other link (D-054). `400 invalid-token` for an
 * invalid, expired or already used link; `400 validation` keyed `password`.
 */
export type VerifyEmailRequest = Readonly<Schemas['VerifyEmailRequest']>;

/** `POST /api/auth/resend-verification` → always `202`. */
export type ResendVerificationRequest = Readonly<Schemas['ResendVerificationRequest']>;
