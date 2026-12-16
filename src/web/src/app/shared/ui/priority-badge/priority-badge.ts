import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { MatIcon } from '@angular/material/icon';
import keyboardDoubleArrowDown from '@material-symbols/svg-400/rounded/keyboard_double_arrow_down.svg';
import keyboardDoubleArrowUp from '@material-symbols/svg-400/rounded/keyboard_double_arrow_up.svg';
import priorityHigh from '@material-symbols/svg-400/rounded/priority_high.svg';
import { IconSet, registerIcons } from '../../../core/icons/icons';
import { PriorityRef } from '../ticket-types';

const ICONS: IconSet = {
  keyboard_double_arrow_down: keyboardDoubleArrowDown,
  keyboard_double_arrow_up: keyboardDoubleArrowUp,
  priority_high: priorityHigh,
};

export type PriorityStyle = 'urgent' | 'high' | 'normal' | 'low';

const STYLE_ICONS: Record<PriorityStyle, string | null> = {
  urgent: 'priority_high',
  high: 'keyboard_double_arrow_up',
  normal: null,
  low: 'keyboard_double_arrow_down',
};

/**
 * DS §4: the seeded High and Low get their own styles; any other priority (Normal and anything an
 * admin creates) is Normal, unless it is flagged urgent. The urgent flag always wins.
 */
export function priorityStyle(priority: PriorityRef): PriorityStyle {
  if (priority.isUrgent) return 'urgent';
  switch (priority.name.trim().toLowerCase()) {
    case 'high':
      return 'high';
    case 'low':
      return 'low';
    default:
      return 'normal';
  }
}

/**
 * Priority badge (DESIGN_SYSTEM §4, §5.2). The priority name is always visible text; the icon is
 * decorative. Urgent is solid, High tinted, Normal an outline, Low muted.
 */
@Component({
  selector: 'sd-priority-badge',
  imports: [MatIcon],
  template: `
    @if (icon(); as icon) {
      <mat-icon class="icon" [svgIcon]="icon" aria-hidden="true" />
    }
    <span class="label">{{ priority().name }}</span>
  `,
  styleUrl: './priority-badge.scss',
  host: {
    '[class]': "'style-' + style()",
  },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PriorityBadge {
  readonly priority = input.required<PriorityRef>();

  protected readonly style = computed(() => priorityStyle(this.priority()));
  protected readonly icon = computed(() => STYLE_ICONS[this.style()]);

  constructor() {
    registerIcons(ICONS);
  }
}
