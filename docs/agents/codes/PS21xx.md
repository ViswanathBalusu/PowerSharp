# Diagnostic codes PS2101 to PS2123

What loading and saving says about PPTX files (spec 21). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PS2101

- Name: `ContentTypeMissing`
- Meaning: Part without content type.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly. Correct the program that wrote the file.

## PS2102

- Name: `ContentTypeMismatch`
- Meaning: Content type does not match relationship type.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The relationship was believed. Check the content that the message names.

## PS2103

- Name: `PartUnreadable`
- Meaning: Malformed XML in a non-main part.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The part was not read and is kept as it is. Compare the slides with the source, or save the deck in the program that wrote it.

## PS2104

- Name: `RelationshipTargetMissing`
- Meaning: Internal relationship target missing.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Insert the missing picture, media file or slide again; the message names the place.

## PS2105

- Name: `PartNameConflict`
- Meaning: Part names equal ignoring case.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly. Compare the content of the part that the message names, because only one of the two was used.

## PS2106

- Name: `RelationshipIdDuplicate`
- Meaning: Duplicate relationship ID.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly. Check the pictures and links of the part that the message names.

## PS2107

- Name: `RelationshipTargetInvalid`
- Meaning: Relationship target malformed or outside the package.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The relationship was ignored. Check the link or the picture that the message names; a target outside of the package can be an attack.

## PS2108

- Name: `UnexpectedRootElement`
- Meaning: Unexpected root element.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The part was not read. Compare the slides with the source.

## PS2109

- Name: `IdListDuplicate`
- Meaning: ID list entry repeats a target.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly. The slide or master is there once.

## PS2110

- Name: `NonIgnorableUnknownContent`
- Meaning: Non-ignorable content in a non-understood namespace.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do for the content that the deck shows; the unknown content is kept.

## PS2111

- Name: `AlternateContentUnresolved`
- Meaning: Alternate content without an understood choice or fallback.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing is shown for the element. Open the deck in the program that wrote it and save it with a fallback, or replace the element.

## PS2112

- Name: `AlternateContentFallbackDropped`
- Meaning: Alternate content fallback dropped.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do; the newer choice was read, and older programs that need the fallback do not show the element after a save.

## PS2113

- Name: `UnreachablePartDropped`
- Meaning: Unreachable part.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do; no part of the deck uses it and a save leaves it out.

## PS2114

- Name: `SettingsPartMissing`
- Meaning: Presentation-properties, view-properties or table-styles part missing.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do; the defaults are used.

## PS2115

- Name: `MacroContentDropped`
- Meaning: Macro content dropped.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Save as `pptm`, `ppsm` or `potm` to keep the macros.

## PS2116

- Name: `StrictIncompatibleContent`
- Meaning: Strict incompatible content.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Save with the conformance `transitional` to keep the content.

## PS2117

- Name: `ThumbnailStale`
- Meaning: Thumbnail stale.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do, or save with a renderer so that the thumbnail is made anew.

## PS2118

- Name: `VariantMismatch`
- Meaning: Extension and main content type disagree.
- Severity: info
- Raised by: reading or writing a file

Remediation: Rename the file to the extension of its format.

## PS2119

- Name: `SlideNotListed`
- Meaning: Slide related but not listed in p:sldIdLst.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The slide is not part of the show. Add it again with `importSlides` from the source if it is missing.

## PS2120

- Name: `LayoutNotListed`
- Meaning: Layout related from a slide but not listed by its master.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly. The layout belongs to its master now.

## PS2121

- Name: `MasterWithoutLayouts`
- Meaning: Master without layouts.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Add a layout to the master, or assign its slides to another one.

## PS2122

- Name: `ThumbnailRejected`
- Meaning: Thumbnail rejected.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Give a PNG or JPEG image within the limits of the message.

## PS2123

- Name: `DuplicateElementDropped`
- Meaning: Duplicate element that the schema allows once; only the first is kept.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Remove the repeated element from the part, or save the file again with the program that wrote it.
