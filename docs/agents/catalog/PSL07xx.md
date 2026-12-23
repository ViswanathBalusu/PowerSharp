# Document model lint rules PSL0701 to PSL0712

The document model lint rules of spec 07 section 12, in `src/PowerSharp/Agent/Lint/Rules/`. A finding carries suggested operations where the fix is mechanical. In a meaning, `{name}` stands for a value of the message. The full entries are in [the code reference](../../reference/codes.md).

## PSL0701

- Name: `LayoutsWithNoDependentSlides`
- Meaning: Layouts with no dependent slides and Preserve false.
- Severity: info

Remediation: Apply `removeUnusedLayouts`, or keep a layout that people should be able to pick by setting it to be preserved.

## PSL0702

- Name: `MastersWithNoDependentSlides`
- Meaning: Masters with no dependent slides and Preserve false.
- Severity: info

Remediation: Apply `removeUnusedMasters`; a preserved master is not reported.

## PSL0703

- Name: `EmptySections`
- Meaning: Empty sections.
- Severity: info

Remediation: Apply `deleteSection` to each empty section, or move slides into it.

## PSL0704

- Name: `CoreTitleEmpty`
- Meaning: Core title empty (WCAG 2.4.2; accessible PDF needs it).
- Severity: warning

Remediation: Apply the suggested `setProperties`, which takes the title of the first titled slide, or write a title that describes the deck.

## PSL0705

- Name: `UnresolvedModernCommentsRemain`
- Meaning: Unresolved modern comments remain (count, refs).
- Severity: info

Remediation: Answer and resolve the threads, or delete them. No fix is suggested, because a person decides.

## PSL0706

- Name: `InternalHyperlinkWhoseTargetSlide`
- Meaning: Internal hyperlink whose target slide or custom show is missing.
- Severity: warning

Remediation: Apply the suggested `setHyperlink` with a null link, or point the link to a slide or show that exists.

## PSL0707

- Name: `MoreThan20Slides`
- Meaning: More than 20 slides (configurable) and no sections.
- Severity: info

Remediation: Apply the suggested `addSection` operations, or add sections where the talk changes its subject.

## PSL0708

- Name: `FooterSlideNumberOrDateItems`
- Meaning: Footer, slide-number or date items present on at least half (configurable) but not all slides sharing a layout.
- Severity: info

Remediation: Apply the suggested `setHeaderFooter` to the slides that lack the item, or turn the item off on all of them.

## PSL0709

- Name: `DuplicateLayoutNamesWithinMaster`
- Meaning: Duplicate layout names within a master.
- Severity: info

Remediation: Apply the suggested `renameLayout`, so that a layout name picks one layout.

## PSL0710

- Name: `UnsafeHyperlinks`
- Meaning: Unsafe hyperlinks: javascript, vbscript or data schemes, program and macro actions, links to local files.
- Severity: warning

Remediation: Apply the suggested `setHyperlink` with a null link, or replace the link with an https link.

## PSL0711

- Name: `PersonalDataPresent`
- Meaning: Personal data present (creator, last-modified-by, comment-author user IDs) while removePersonalInfoOnSave is false.
- Severity: info

Remediation: Apply the suggested `setPresentationSettings` with `removePersonalInfoOnSave`; chapter 32 describes full sanitization.

## PSL0712

- Name: `HiddenSlidesPresent`
- Meaning: Hidden slides present (count, refs).
- Severity: info

Remediation: Check that the hidden slides are meant to stay in the file; delete them before sharing if not.
