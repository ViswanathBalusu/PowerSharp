# Rendering lint rules PSL2401 to PSL2407

The lint rules about what is drawn (spec 24 section 12.3). All but PSL2403 read the scenes that rendering uses, so they need a layout measurement service; without one they are skipped with a note. A finding has the ref of the element or slide and, where one helps, operations to apply. Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSL2401

- Name: `ElementAtLeast90Covered`
- Meaning: Element at least 90% covered by opaque elements above it.
- Severity: warning
- Raised by: lint
- Example: A caption that a picture lies on.

Thresholds: `minCoveredPercent` (90). The elements above count together. Animated shapes are left out, because pictures that replace each other in a show lie on one place.

Remediation: Apply the suggested setZOrder, which brings the element to the front. Without a suggestion something else would be hidden instead: move one of the two with setBounds, or remove the hidden one with deleteShape.

## PSL2402

- Name: `VisibleSlideThatDrawsNothing`
- Meaning: Visible slide that draws nothing but its background and master graphics.
- Severity: info
- Raised by: lint
- Example: A slide that has only empty placeholders.

Remediation: Give the slide content, for example with setText on its placeholders, or remove it with deleteSlide. A slide that is meant to be empty, such as a pause, can stay as it is.

## PSL2403

- Name: `HyperlinkToMissingOrHiddenSlide`
- Meaning: Hyperlink to a missing or hidden slide.
- Severity: warning
- Raised by: lint
- Example: A button that jumps to a slide of a hidden appendix.

Remediation: Apply the suggested operation: setSlideHidden with hidden false shows the target again, and setHyperlink with link null removes a link whose slide is gone. When the target is meant to stay hidden, remove the link.

## PSL2404

- Name: `NotesTextOverflowsNotesPageBody`
- Meaning: Notes text overflows the notes page body placeholder.
- Severity: info
- Raised by: lint
- Example: Three pages of speaker notes in the placeholder of the notes page.

Thresholds: `tolerance` (1 point).

Remediation: Apply the suggested setAutofit with mode normal, which shrinks the notes until they fit. When they are too long for that, shorten them or let the export continue them on further pages.

## PSL2405

- Name: `ShapesThatDifferOnlyInHue`
- Meaning: Shapes that differ only in hue: overlapping or adjacent fills with grayscale difference below 3% and hue difference above 30° (meaning lost in grayscale print, WCAG 1.4.1).
- Severity: info
- Raised by: lint
- Example: A red and a green box side by side whose grays are the same.

Thresholds: `maxGrayDifferencePercent` (3), `minHueDifference` (30 degrees) and `maxGap` (10 points between shapes that count as adjacent). Only opaque solid fills with a hue are compared; grays have none.

Remediation: Make one of the two fills lighter or darker with setFill, or tell the shapes apart with a pattern, an outline or a label, so that the difference does not depend on the hue.

## PSL2406

- Name: `ElementInvisibleInBlackAndWhite`
- Meaning: Element invisible in black-and-white output (bwMode hidden or white on white) while visible in colour.
- Severity: info
- Raised by: lint
- Example: A shape with the mode `hidden`, which a black-and-white print leaves out.

Remediation: Apply the suggested setBlackWhiteMode: automatic draws the element with black lines and text, and gray keeps the gray of its fill where automatic would leave it white.

## PSL2407

- Name: `SlideWithMoreThan50000`
- Meaning: Slide with more than 50,000 display-list commands or raster islands over 25% of its area (slow fixed-layout export).
- Severity: info
- Raised by: lint
- Example: A drawing of 60,000 lines, or a picture with soft edges over half of the slide.

Thresholds: `maxCommands` (50,000) and `maxPicturePercent` (25). Each of the two has a finding of its own.

Remediation: Split the content over several slides, replace very detailed drawings by a picture, and remove soft edges, blurs and 3D effects of large shapes. The slide can also stay as it is; its export takes longer.
