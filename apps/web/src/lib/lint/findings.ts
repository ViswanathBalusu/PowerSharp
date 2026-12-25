import type { Finding, LintPage, Ref, Severity, SlideSummary } from '../api/types';

export const SEVERITIES: readonly Severity[] = ['error', 'warning', 'info'];

export interface SlideGroup<F = Finding> {
  /** The slide, or null for the deck as a whole and what belongs to no slide. */
  slide: Ref | null;
  findings: F[];
}

export interface SeverityGroup<F = Finding> {
  severity: Severity;
  slides: SlideGroup<F>[];
}

const slideOf = (ref: Ref): Ref | null => /^slide:\d+/.exec(ref)?.[0] ?? null;

/** Findings by severity, the worst first, and by slide in the order of the deck, with those of the whole deck before them. */
export function groupFindings<F extends Pick<Finding, 'severity' | 'ref'>>(findings: readonly F[], slides: readonly Pick<SlideSummary, 'ref'>[]): SeverityGroup<F>[] {
  const order = new Map(slides.map((slide, i): [Ref | null, number] => [slide.ref, i]));
  return SEVERITIES.flatMap((severity): SeverityGroup<F>[] => {
    const groups = new Map<Ref | null, F[]>();
    for (const finding of findings) {
      if (finding.severity !== severity) continue;
      const slide = slideOf(finding.ref);
      const group = groups.get(slide);
      if (group === undefined) groups.set(slide, [finding]);
      else group.push(finding);
    }
    if (groups.size === 0) return [];
    const list = [...groups].map(([slide, items]) => ({ slide, findings: items }));
    return [{ severity, slides: list.sort((a, b) => (order.get(a.slide) ?? -1) - (order.get(b.slide) ?? -1)) }];
  });
}

/** Adds the next part of a list, or null when the deck changed between the two, so that the parts do not belong together. */
export function join(first: LintPage, next: LintPage): LintPage | null {
  return first.deckVersion === next.deckVersion ? { ...next, findings: [...first.findings, ...next.findings] } : null;
}
