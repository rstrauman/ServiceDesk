import axe from 'axe-core';

/**
 * Rules switched off because jsdom has no layout or rendering engine, so the results would be
 * meaningless (not because the UI is exempt):
 * - `color-contrast`, `color-contrast-enhanced`, `link-in-text-block`: need computed, painted
 *   colours. The palette's contrast is verified in DESIGN_SYSTEM §3.2.
 * - `target-size`: needs element boxes; jsdom reports every size as 0. The ≥ 24 px minimum is
 *   enforced by tokens (`--sd-sys-target-min`/`--sd-sys-target-touch`) and checked in review.
 */
export const JSDOM_DISABLED_AXE_RULES = [
  'color-contrast',
  'color-contrast-enhanced',
  'link-in-text-block',
  'target-size',
] as const;

const OPTIONS: axe.RunOptions = {
  runOnly: {
    type: 'tag',
    values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa', 'best-practice'],
  },
  rules: Object.fromEntries(JSDOM_DISABLED_AXE_RULES.map((id) => [id, { enabled: false }])),
};

/**
 * Runs axe-core on the whole document (so page-level rules such as `landmark-one-main`, `bypass`
 * and `page-has-heading-one` apply) and returns a readable list of violations.
 */
export async function axeViolations(
  context: axe.ElementContext = document,
  extraDisabledRules: readonly string[] = [],
): Promise<string[]> {
  if (!document.documentElement.lang) {
    document.documentElement.lang = 'en'; // index.html sets this in the real app
  }
  const options: axe.RunOptions = {
    ...OPTIONS,
    rules: {
      ...OPTIONS.rules,
      ...Object.fromEntries(extraDisabledRules.map((id) => [id, { enabled: false }])),
    },
  };
  const result = await axe.run(context, options);
  return result.violations.map(
    (v) => `${v.id}: ${v.help} -> ${v.nodes.map((n) => n.target.join(' ')).join(', ')}`,
  );
}
