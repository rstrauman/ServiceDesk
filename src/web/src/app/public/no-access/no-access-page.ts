import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { AuthService } from '../../core/auth/auth.service';
import { toProblem } from '../../core/http/problem';
import { ProblemBanner } from '../../shared/ui/problem-banner/problem-banner';
import { ProblemDetails } from '../../shared/ui/ticket-types';
import { PublicLayout } from '../public-layout/public-layout';

/**
 * P-8 No access (D-051): where a signed-in staff account with no role lands. It explains why and
 * offers Sign out, which works like the user menu's (POST logout, clear the user, go to
 * `/login`). Guarded by `noAccessGuard`.
 */
@Component({
  selector: 'app-no-access-page',
  imports: [MatButton, ProblemBanner, PublicLayout],
  template: `
    <app-public-layout>
      <h1 tabindex="-1">No access yet</h1>
      <p class="intro">
        Your account doesn't have access to any area yet. Ask your administrator to assign a role.
      </p>
      <div
        #messages
        class="messages"
        tabindex="-1"
        [attr.role]="problem() ? 'group' : null"
        [attr.aria-label]="problem() ? 'Sign-out problem' : null"
      >
        @if (problem(); as p) {
          <sd-problem-banner [problem]="p" live="off" (retry)="signOut()" />
        }
      </div>
      <button
        #signOutButton
        matButton="filled"
        type="button"
        class="sign-out"
        [class.busy]="pending()"
        [attr.aria-disabled]="pending() ? 'true' : null"
        (click)="signOut()"
      >
        Sign out
      </button>
    </app-public-layout>
  `,
  styleUrl: './no-access-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NoAccessPage {
  private readonly auth = inject(AuthService);
  private readonly injector = inject(Injector);

  protected readonly pending = signal(false);
  protected readonly problem = signal<ProblemDetails | null>(null);
  private readonly messages = viewChild.required<ElementRef<HTMLElement>>('messages');
  private readonly signOutButton = viewChild.required('signOutButton', { read: ElementRef });

  protected signOut(): void {
    if (this.pending()) return;
    this.signOutButton().nativeElement.focus(); // Retry in the banner goes away
    this.pending.set(true);
    this.problem.set(null);
    this.auth.signOut().subscribe({
      error: (error: unknown) => {
        this.pending.set(false);
        this.problem.set(toProblem(error));
        afterNextRender(
          { write: () => this.messages().nativeElement.focus() },
          { injector: this.injector },
        );
      },
    });
  }
}
