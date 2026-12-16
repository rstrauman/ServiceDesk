import { LiveAnnouncer } from '@angular/cdk/a11y';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatIconButton } from '@angular/material/button';
import { MatIcon } from '@angular/material/icon';
import { MatTooltip } from '@angular/material/tooltip';
import { ThemeService } from '../../../core/theme/theme.service';

/**
 * Top-bar theme toggle (DESIGN_SYSTEM §3.1): cycles System → Light → Dark.
 * A native button, so Enter and Space work; the new theme is announced politely (WCAG 4.1.3).
 */
@Component({
  selector: 'app-theme-toggle',
  imports: [MatIconButton, MatIcon, MatTooltip],
  template: `
    <button
      mat-icon-button
      type="button"
      class="theme-toggle"
      [attr.aria-label]="ariaLabel()"
      [matTooltip]="ariaLabel()"
      (click)="cycle()"
    >
      <mat-icon [svgIcon]="icon()" aria-hidden="true" />
    </button>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ThemeToggle {
  private readonly theme = inject(ThemeService);
  private readonly announcer = inject(LiveAnnouncer);

  protected readonly icon = this.theme.icon;
  protected readonly ariaLabel = this.theme.actionLabel;

  protected cycle(): void {
    this.theme.cycle();
    void this.announcer.announce(`${this.theme.label()} theme`, 'polite');
  }
}
