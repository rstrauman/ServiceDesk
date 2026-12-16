import { ChangeDetectionStrategy, Component, Injectable, inject, isDevMode } from '@angular/core';
import { MatButton } from '@angular/material/button';
import {
  MAT_DIALOG_DATA,
  MatDialog,
  MatDialogActions,
  MatDialogClose,
  MatDialogContent,
  MatDialogTitle,
} from '@angular/material/dialog';
import { Observable, map } from 'rxjs';

export interface ConfirmOptions {
  readonly title: string;
  readonly body: string;
  /** Names the action ("Withdraw ticket"). Never "OK" (DESIGN_SYSTEM §5.2). */
  readonly confirmLabel: string;
  /** Destructive or irreversible: danger styling, `alertdialog`, initial focus on Cancel. */
  readonly destructive?: boolean;
  /** Defaults to "Cancel". */
  readonly cancelLabel?: string;
}

/** Labels that don't name the action. Rejected in dev mode so they never reach review. */
const VAGUE_LABELS = /^(ok|okay|yes|confirm)$/i;

export function assertConfirmLabel(label: string): void {
  const trimmed = label?.trim() ?? '';
  if (trimmed === '' || VAGUE_LABELS.test(trimmed)) {
    throw new Error(
      `sd-confirm-dialog: confirmLabel "${label}" doesn't name the action. ` +
        'Use a verb phrase such as "Withdraw ticket" (DESIGN_SYSTEM §5.2).',
    );
  }
}

let nextId = 0;

interface DialogData extends ConfirmOptions {
  readonly bodyId: string;
}

/** The dialog body. Opened only through `ConfirmDialogService`. */
@Component({
  selector: 'sd-confirm-dialog',
  imports: [MatButton, MatDialogActions, MatDialogClose, MatDialogContent, MatDialogTitle],
  template: `
    <h2 mat-dialog-title>{{ data.title }}</h2>
    <mat-dialog-content>
      <p [id]="data.bodyId" class="body">{{ data.body }}</p>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button matButton type="button" data-sd-cancel [mat-dialog-close]="false">
        {{ data.cancelLabel || 'Cancel' }}
      </button>
      <button
        matButton="filled"
        type="button"
        data-sd-confirm
        [class.danger]="data.destructive"
        [mat-dialog-close]="true"
      >
        {{ data.confirmLabel }}
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    .body {
      margin: 0;
      font: var(--sd-sys-type-body-lg);
    }

    .danger {
      --mat-button-filled-container-color: var(--sd-sys-danger);
      --mat-button-filled-label-text-color: var(--sd-sys-on-danger);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConfirmDialog {
  protected readonly data = inject<DialogData>(MAT_DIALOG_DATA);
}

/**
 * Confirmation for destructive or irreversible actions (DESIGN_SYSTEM §5.2): withdraw, close,
 * deactivate, mark duplicate, bulk resolve.
 *
 * Emits `true` once if confirmed, `false` on Cancel, Escape or a backdrop click, then completes.
 * Focus is trapped while open and returns to the trigger on close (SCREENS §7).
 *
 * Destructive dialogs use `role="alertdialog"`: they interrupt the user and need a response, which
 * is what that role tells screen readers; the body is the description, read on open. Initial
 * focus goes to Cancel, so a stray Enter doesn't destroy anything. Non-destructive confirmations
 * use `role="dialog"` with focus on the confirm button.
 */
@Injectable({ providedIn: 'root' })
export class ConfirmDialogService {
  private readonly dialog = inject(MatDialog);

  open(options: ConfirmOptions): Observable<boolean> {
    if (isDevMode()) {
      assertConfirmLabel(options.confirmLabel);
    }
    const destructive = options.destructive ?? false;
    const bodyId = `sd-confirm-body-${nextId++}`;
    const ref = this.dialog.open<ConfirmDialog, DialogData, boolean>(ConfirmDialog, {
      data: { ...options, bodyId },
      role: destructive ? 'alertdialog' : 'dialog',
      ariaDescribedBy: bodyId,
      autoFocus: destructive ? '[data-sd-cancel]' : '[data-sd-confirm]',
      restoreFocus: true,
      width: '28rem',
      maxWidth: 'calc(100vw - 2rem)',
    });
    return ref.afterClosed().pipe(map((result) => result === true));
  }
}
