import {
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
  numberAttribute,
} from '@angular/core';

export type SkeletonShape = 'row' | 'card' | 'timeline' | 'panel';

/**
 * Loading skeleton shaped like the content (DESIGN_SYSTEM §5.2, SCREENS §5).
 *
 * Assistive technology gets one busy region with a visually hidden "Loading…"; the shapes are
 * `aria-hidden`. The shimmer is off under `prefers-reduced-motion`.
 *
 * The skeleton is itself `aria-busy` so it works anywhere. When a screen has a persistent
 * container that the skeleton is swapped out of (a list, a panel), also put
 * `[attr.aria-busy]="loading()"` on that container: it stays in the DOM, so AT sees the busy
 * state end when the content arrives.
 */
@Component({
  selector: 'sd-skeleton',
  template: `
    <span class="sd-visually-hidden">{{ label() }}</span>
    <div class="items" aria-hidden="true">
      @for (i of items(); track i) {
        <div class="item {{ shape() }}">
          @switch (shape()) {
            @case ('row') {
              <span class="bone dot"></span>
              <span class="lines"
                ><span class="bone w-60"></span><span class="bone w-40"></span
              ></span>
              <span class="bone pill"></span>
            }
            @case ('card') {
              <span class="bone w-40"></span>
              <span class="bone w-90"></span>
              <span class="bone w-60"></span>
            }
            @case ('timeline') {
              <span class="bone avatar"></span>
              <span class="lines">
                <span class="bone w-40"></span>
                <span class="bone block"></span>
              </span>
            }
            @case ('panel') {
              <span class="bone w-40"></span>
              <span class="bone w-60"></span>
            }
          }
        </div>
      }
    </div>
  `,
  styleUrl: './skeleton.scss',
  host: {
    'aria-busy': 'true',
  },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Skeleton {
  readonly shape = input<SkeletonShape>('row');
  readonly count = input(3, { transform: numberAttribute });
  /** Read by screen readers instead of the shapes. */
  readonly label = input('Loading…');

  protected readonly items = computed(() =>
    Array.from({ length: Math.max(1, Math.floor(this.count() || 1)) }, (_, i) => i),
  );
}
