# Accessibility report

Version 5 of the presentation: 2 fail, 8 need review, 3 pass, 10 not applicable.

Automatic rules cover a part of each criterion, so a pass is no proof of conformance.

Text layout was not available: contrast and the other rules that need it did not run.

## WCAG 2.2

| Criterion | Name | Level | Status | Findings |
|---|---|---|---|---:|
| 1.1.1 | Non-text Content | A | fail | 1 |
| 1.2.1 | Audio-only and Video-only (Prerecorded) | A | not applicable | 0 |
| 1.2.2 | Captions (Prerecorded) | A | not applicable | 0 |
| 1.2.3 | Audio Description or Media Alternative (Prerecorded) | A | not applicable | 0 |
| 1.2.5 | Audio Description (Prerecorded) | AA | not applicable | 0 |
| 1.3.1 | Info and Relationships | A | pass | 0 |
| 1.3.2 | Meaningful Sequence | A | pass | 0 |
| 1.3.3 | Sensory Characteristics | A | needs review | 0 |
| 1.4.1 | Use of Color | A | needs review | 0 |
| 1.4.2 | Audio Control | A | not applicable | 0 |
| 1.4.3 | Contrast (Minimum) | AA | needs review | 0 |
| 1.4.5 | Images of Text | AA | needs review | 0 |
| 1.4.11 | Non-text Contrast | AA | needs review | 0 |
| 2.1.1 | Keyboard | A | not applicable | 0 |
| 2.2.1 | Timing Adjustable | A | not applicable | 0 |
| 2.2.2 | Pause, Stop, Hide | A | not applicable | 0 |
| 2.3.1 | Three Flashes or Below Threshold | A | not applicable | 0 |
| 2.4.2 | Page Titled | A | fail | 2 |
| 2.4.3 | Focus Order | A | needs review | 0 |
| 2.4.4 | Link Purpose (In Context) | A | not applicable | 0 |
| 2.4.6 | Headings and Labels | AA | needs review | 0 |
| 3.1.1 | Language of Page | A | needs review | 0 |
| 3.1.2 | Language of Parts | AA | pass | 0 |

## EN 301 549 3.2.1

| Clause | Name | Level | Status | Findings |
|---|---|---|---|---:|
| 10.1.1.1 | Non-text Content | A | fail | 1 |
| 10.1.2.1 | Audio-only and Video-only (Prerecorded) | A | not applicable | 0 |
| 10.1.2.2 | Captions (Prerecorded) | A | not applicable | 0 |
| 10.1.2.3 | Audio Description or Media Alternative (Prerecorded) | A | not applicable | 0 |
| 10.1.2.5 | Audio Description (Prerecorded) | AA | not applicable | 0 |
| 10.1.3.1 | Info and Relationships | A | pass | 0 |
| 10.1.3.2 | Meaningful Sequence | A | pass | 0 |
| 10.1.3.3 | Sensory Characteristics | A | needs review | 0 |
| 10.1.4.1 | Use of Color | A | needs review | 0 |
| 10.1.4.2 | Audio Control | A | not applicable | 0 |
| 10.1.4.3 | Contrast (Minimum) | AA | needs review | 0 |
| 10.1.4.5 | Images of Text | AA | needs review | 0 |
| 10.1.4.11 | Non-text Contrast | AA | needs review | 0 |
| 10.2.1.1 | Keyboard | A | not applicable | 0 |
| 10.2.2.1 | Timing Adjustable | A | not applicable | 0 |
| 10.2.2.2 | Pause, Stop, Hide | A | not applicable | 0 |
| 10.2.3.1 | Three Flashes or Below Threshold | A | not applicable | 0 |
| 10.2.4.2 | Page Titled | A | fail | 2 |
| 10.2.4.3 | Focus Order | A | needs review | 0 |
| 10.2.4.4 | Link Purpose (In Context) | A | not applicable | 0 |
| 10.2.4.6 | Headings and Labels | AA | needs review | 0 |
| 10.3.1.1 | Language of Page | A | needs review | 0 |
| 10.3.1.2 | Language of Parts | AA | pass | 0 |

## Findings

### 1.1.1 Non-text Content

- `slide:256/shape:3` PSL3810: Non-decorative picture, chart, SmartArt or graphic without alt text \(WCAG 1.1.1\); for charts the suggested fix is applyChartSummary \(16\). The picture has only a title for it. The suggested fix uses the title; look at the picture \(RenderForVision with Crop\) to write a better text.

### 2.4.2 Page Titled

- `deck` PSL0704: Core title empty \(WCAG 2.4.2; accessible PDF needs it\). The deck has no title, and no slide has one to take it from. Set the title with setProperties.
- `slide:256` PSL3801: Slide has no title \(title placeholder empty or missing\). The slide has no title placeholder. Use a layout that has a title, and fill it with the slide title.

## Needs review

- 1.3.3 Sensory Characteristics: No automatic rule tests this criterion.
- 1.4.1 Use of Color: Rules that did not run\: PSL2405.
- 1.4.3 Contrast (Minimum): Rules that did not run\: PSL1707, PSL3823.
- 1.4.5 Images of Text: No automatic rule tests this criterion.
- 1.4.11 Non-text Contrast: Rules that did not run\: PSL1708.
- 2.4.3 Focus Order: No automatic rule tests this criterion.
- 2.4.6 Headings and Labels: No automatic rule tests this criterion.
- 3.1.1 Language of Page: No automatic rule tests this criterion.
