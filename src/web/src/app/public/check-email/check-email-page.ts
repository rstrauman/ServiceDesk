import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatIcon } from '@angular/material/icon';
import { Router, RouterLink } from '@angular/router';
import { PublicLayout } from '../public-layout/public-layout';
import { ResendVerification } from '../resend-verification/resend-verification';

/**
 * P-3 "Check your inbox" (SCREENS §3.1, B-014): the same screen whatever registration did (new,
 * verified or unverified email), so it reveals nothing about the account.
 *
 * The email comes only from the navigation's router state (P-2 sets it), never from the URL.
 * Router state lives in the history entry (`history.state`), so a reload of that same entry still
 * has it; opened directly, from a bookmark or in a new tab there is none, and then the copy stays
 * neutral and resending asks for the address.
 */
@Component({
  selector: 'app-check-email-page',
  imports: [MatIcon, PublicLayout, ResendVerification, RouterLink],
  template: `
    <app-public-layout>
      <mat-icon class="hero" svgIcon="mark_email_unread" aria-hidden="true" />
      <h1 tabindex="-1">Check your inbox</h1>
      @if (email; as address) {
        <p class="intro">
          We've sent an email to <strong class="address">{{ address }}</strong>. Follow the link in
          it to set your password.
        </p>
      } @else {
        <p class="intro">
          If you've just created an account, we've sent you an email. Follow the link in it to set
          your password.
        </p>
      }
      <p class="help">
        The link expires after 24 hours. Didn't get the email? Check your spam folder, or ask for a
        new link.
      </p>
      <app-resend-verification [email]="email" />
      <p class="alternate">Already set your password? <a routerLink="/login">Sign in</a></p>
    </app-public-layout>
  `,
  styleUrl: './check-email-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CheckEmailPage {
  protected readonly email = emailFromState(inject(Router));
}

function emailFromState(router: Router): string | null {
  const value: unknown = router.currentNavigation()?.extras.state?.['email'];
  return typeof value === 'string' && value.trim() ? value.trim() : null;
}
