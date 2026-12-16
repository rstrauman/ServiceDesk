import { TestBed } from '@angular/core/testing';
import { axeViolations } from '../../../../testing/axe';
import { setTheme } from '../../../../testing/shell';
import { Skeleton, SkeletonShape } from './skeleton';

async function render(shape?: SkeletonShape, count?: number): Promise<HTMLElement> {
  const fixture = TestBed.createComponent(Skeleton);
  if (shape) fixture.componentRef.setInput('shape', shape);
  if (count !== undefined) fixture.componentRef.setInput('count', count);
  await fixture.whenStable();
  return fixture.nativeElement as HTMLElement;
}

/** Text a screen reader would get: everything not inside an aria-hidden subtree. */
function accessibleText(root: Element): string {
  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  const parts: string[] = [];
  for (let node = walker.nextNode(); node; node = walker.nextNode()) {
    if (!node.parentElement?.closest('[aria-hidden="true"]')) parts.push(node.textContent ?? '');
  }
  return parts.join('').trim();
}

describe('Skeleton', () => {
  afterEach(() => setTheme(null));

  it('is one busy region that says "Loading…", with the shapes hidden from AT', async () => {
    const root = await render();
    expect(root.getAttribute('aria-busy')).toBe('true');
    const label = root.querySelector('.sd-visually-hidden');
    expect(label?.textContent).toBe('Loading…');
    expect(root.querySelector('.items')?.getAttribute('aria-hidden')).toBe('true');
    expect(accessibleText(root)).toBe('Loading…');
  });

  it.each<SkeletonShape>(['row', 'card', 'timeline', 'panel'])(
    'renders %s shapes, `count` times',
    async (shape) => {
      const root = await render(shape, 4);
      const items = root.querySelectorAll(`.items > .item.${shape}`);
      expect(items.length).toBe(4);
      expect(items[0].querySelectorAll('.bone').length).toBeGreaterThan(0);
    },
  );

  it('defaults to 3 rows and renders at least one item', async () => {
    expect((await render()).querySelectorAll('.item.row').length).toBe(3);
    expect((await render('card', 0)).querySelectorAll('.item').length).toBe(1);
  });

  it('turns the shimmer off under prefers-reduced-motion', () => {
    // jsdom can't evaluate media queries; assert the compiled component styles carry the rule.
    const styles = (Skeleton as unknown as { ɵcmp: { styles: string[] } }).ɵcmp.styles.join('');
    expect(styles).toMatch(
      /@media\s*\(prefers-reduced-motion:\s*reduce\)\s*\{\s*\.bone\[[^\]]+\]\s*\{\s*animation:\s*none/,
    );
    // The shimmer speed is derived from the motion tokens, which are 0 ms under reduced motion.
    // (The compiler may insert a `%NS%` namespace placeholder into custom property names.)
    expect(styles).toMatch(/var\(--(%NS%)?sd-sys-motion-duration-long\)/);
  });

  describe.each(['light', 'dark'] as const)('axe (%s theme)', (theme) => {
    it('has no violations', async () => {
      setTheme(theme);
      for (const shape of ['row', 'card', 'timeline', 'panel'] as const) {
        expect(await axeViolations(await render(shape))).toEqual([]);
      }
    });
  });
});
