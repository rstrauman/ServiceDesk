import { OverlayContainer } from '@angular/cdk/overlay';
import { ChangeDetectionStrategy, Component } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MATERIAL_ANIMATIONS } from '@angular/material/core';
import { axeViolations } from '../../../../testing/axe';
import { key, setTheme } from '../../../../testing/shell';
import { ConfirmDialogService, ConfirmOptions, assertConfirmLabel } from './confirm-dialog';

@Component({
  template: `<button type="button" class="trigger">Withdraw ticket…</button>`,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
class Trigger {}

const WITHDRAW: ConfirmOptions = {
  title: 'Withdraw this ticket?',
  body: "We'll close it and stop working on it. You can't undo this.",
  confirmLabel: 'Withdraw ticket',
  destructive: true,
};

describe('ConfirmDialogService', () => {
  let fixture: ComponentFixture<Trigger>;
  let trigger: HTMLButtonElement;
  let overlay: HTMLElement;
  let service: ConfirmDialogService;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      providers: [{ provide: MATERIAL_ANIMATIONS, useValue: { animationsDisabled: true } }],
    });
    fixture = TestBed.createComponent(Trigger);
    document.body.appendChild(fixture.nativeElement);
    trigger = (fixture.nativeElement as HTMLElement).querySelector('button') as HTMLButtonElement;
    overlay = TestBed.inject(OverlayContainer).getContainerElement();
    service = TestBed.inject(ConfirmDialogService);
    await fixture.whenStable();
  });

  afterEach(() => {
    setTheme(null);
    (fixture.nativeElement as HTMLElement).remove();
  });

  /** Opens from the trigger (focused first, as after a click) and records the result. */
  async function open(options: ConfirmOptions) {
    trigger.focus();
    const results: boolean[] = [];
    let completed = false;
    service.open(options).subscribe({
      next: (r) => results.push(r),
      complete: () => (completed = true),
    });
    await settle();
    const dialog = overlay.querySelector<HTMLElement>(
      'mat-dialog-container, .mat-mdc-dialog-container',
    );
    const surface = overlay.querySelector<HTMLElement>('[role="dialog"], [role="alertdialog"]');
    return { results, isCompleted: () => completed, dialog, surface };
  }

  async function settle() {
    fixture.detectChanges();
    await fixture.whenStable();
    // MatDialog moves focus in a render callback; give it a macrotask.
    await new Promise((r) => setTimeout(r));
    await fixture.whenStable();
  }

  const button = (selector: string) => overlay.querySelector<HTMLButtonElement>(selector);

  it('is an alertdialog named by its title and described by its body', async () => {
    const { surface } = await open(WITHDRAW);
    expect(surface?.getAttribute('role')).toBe('alertdialog');
    // Material hides the rest of the page from AT (instead of aria-modal, which it sets false).
    expect((fixture.nativeElement as HTMLElement).getAttribute('aria-hidden')).toBe('true');
    const title = overlay.querySelector(`#${surface?.getAttribute('aria-labelledby')}`);
    expect(title?.tagName).toBe('H2');
    expect(title?.textContent?.trim()).toBe('Withdraw this ticket?');
    const body = overlay.querySelector(`#${surface?.getAttribute('aria-describedby')}`);
    expect(body?.textContent?.trim()).toBe(WITHDRAW.body);
  });

  it('labels the confirm button with the action and styles it as danger', async () => {
    await open(WITHDRAW);
    const confirm = button('[data-sd-confirm]');
    expect(confirm?.textContent?.trim()).toBe('Withdraw ticket');
    expect(confirm?.classList.contains('danger')).toBe(true);
    expect(button('[data-sd-cancel]')?.textContent?.trim()).toBe('Cancel');
  });

  it('puts initial focus on Cancel for destructive actions', async () => {
    await open(WITHDRAW);
    expect(document.activeElement).toBe(button('[data-sd-cancel]'));
  });

  it('uses role="dialog" and focuses the confirm button for non-destructive actions', async () => {
    const { surface } = await open({ ...WITHDRAW, destructive: false, confirmLabel: 'Send now' });
    expect(surface?.getAttribute('role')).toBe('dialog');
    expect(document.activeElement).toBe(button('[data-sd-confirm]'));
    expect(button('[data-sd-confirm]')?.classList.contains('danger')).toBe(false);
  });

  it('emits true once and completes on confirm; focus returns to the trigger', async () => {
    const { results, isCompleted } = await open(WITHDRAW);
    button('[data-sd-confirm]')?.click();
    await settle();
    expect(results).toEqual([true]);
    expect(isCompleted()).toBe(true);
    expect(document.activeElement).toBe(trigger);
  });

  it('emits false on Cancel', async () => {
    const { results } = await open(WITHDRAW);
    button('[data-sd-cancel]')?.click();
    await settle();
    expect(results).toEqual([false]);
    expect(document.activeElement).toBe(trigger);
  });

  it('cancels on Escape and returns focus to the trigger', async () => {
    const { results } = await open(WITHDRAW);
    (document.activeElement as HTMLElement).dispatchEvent(key('keydown', 'Escape', 27));
    await settle();
    expect(overlay.querySelector('[role="alertdialog"]')).toBeNull();
    expect(results).toEqual([false]);
    expect(document.activeElement).toBe(trigger);
  });

  it('keeps Tab inside the dialog (focus trap anchors present)', async () => {
    await open(WITHDRAW);
    expect(overlay.querySelectorAll('.cdk-focus-trap-anchor').length).toBe(2);
  });

  it.each(['OK', 'ok', ' Okay ', 'Yes', 'Confirm', '', '  '])(
    'rejects the vague confirm label %j in dev mode',
    (label) => {
      expect(() => assertConfirmLabel(label)).toThrow(/doesn't name the action/);
      expect(() => service.open({ ...WITHDRAW, confirmLabel: label })).toThrow(
        /doesn't name the action/,
      );
      expect(overlay.querySelector('[role="alertdialog"]')).toBeNull();
    },
  );

  it('accepts labels that name the action', () => {
    for (const label of [
      'Withdraw ticket',
      'Close ticket',
      'Deactivate user',
      'Resolve 5 tickets',
    ]) {
      expect(() => assertConfirmLabel(label)).not.toThrow();
    }
  });

  describe.each(['light', 'dark'] as const)('axe (%s theme)', (theme) => {
    it('has no violations', async () => {
      setTheme(theme);
      await open(WITHDRAW);
      expect(await axeViolations(overlay)).toEqual([]);
    });
  });
});
