# Text diagnostic codes PS1101 to PS1112

The diagnostics of the text model (spec 11 section 8.1). Each is reported through the diagnostics of the load, save or edit that met it. Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PS1101

- Name: `TextBodyWithoutBodyPrOrWithout`
- Meaning: Text body without a:bodyPr or without a:p; repaired.
- Severity: warning
- Raised by: the text readers, writers and editing methods
- Example: `<p:txBody><a:p/></p:txBody>` has no `a:bodyPr`.

Remediation: Nothing to do: the body is repaired when it is read. Have the producer of the file write `a:bodyPr` and at least one `a:p`.

## PS1102

- Name: `ParagraphLevelAbove8`
- Meaning: Paragraph level above 8; clamped to 8.
- Severity: warning
- Raised by: the text readers, writers and editing methods
- Example: `<a:pPr lvl="12"/>` is read as level 8.

Remediation: Use levels 0 to 8; `Paragraph.IncreaseLevel` stays within them.

## PS1103

- Name: `InvalidDuplicateChoiceOrOut`
- Meaning: Invalid, duplicate-choice or out-of-range text value; clamped or ignored, original token kept for round-trip.
- Severity: warning
- Raised by: the text readers, writers and editing methods
- Example: `<a:rPr sz="abc"/>`: the size is ignored and the token is written back.

Remediation: Correct the value in the source file, or set the property through the model, which checks its range.

## PS1104

- Name: `MoreThan32TabStops`
- Meaning: More than 32 tab stops in one a:tabLst.
- Severity: warning
- Raised by: the text readers, writers and editing methods
- Example: An `a:tabLst` with 40 `a:tab` elements.

Remediation: Keep at most 32 tab stops in a paragraph; a table suits text in many columns better.

## PS1105

- Name: `LineBreakCharactersInsideT`
- Meaning: Line-break characters inside a:t; converted to line breaks.
- Severity: warning
- Raised by: the text readers, writers and editing methods
- Example: `<a:t>one&#10;two</a:t>` becomes two pieces with a line break between them.

Remediation: Write `a:br` for a line break; `SetText` does so for `\u000b`.

## PS1106

- Name: `UnknownFieldType`
- Meaning: Unknown field type; cached text used.
- Severity: info
- Raised by: the text readers, writers and editing methods
- Example: `<a:fld type="mytype">` shows the text that the file holds.

Remediation: Use a field type of the model, such as `FieldType.SlideNumber`, when the text has to update.

## PS1107

- Name: `MissingOrMalformedFieldId`
- Meaning: Missing or malformed field id; regenerated.
- Severity: warning
- Raised by: the text readers, writers and editing methods
- Example: `<a:fld id="1" type="slidenum">`: the id is not a GUID.

Remediation: Nothing to do: a new identifier is written at the next save.

## PS1108

- Name: `LanguageTagNotWellFormed`
- Meaning: Language tag not well-formed; preserved.
- Severity: info
- Raised by: the text readers, writers and editing methods
- Example: `lang="english please"` is kept as written.

Remediation: Set a BCP 47 tag such as `en-US` with `setLanguage` or `RunProperties.Language`.

## PS1109

- Name: `UnknownEnumerationTokenKeptAsUnknown`
- Meaning: Unknown enumeration token kept as Unknown (once per token per load).
- Severity: info
- Raised by: the text readers, writers and editing methods
- Example: `<a:rPr u="zigzag"/>` reads as `TextUnderline.Unknown`.

Remediation: Nothing to do: the token is written back. Set the property to a known value to replace it.

## PS1110

- Name: `AutofitValuesLeftStaleAtSave`
- Meaning: Autofit values left stale at save because no text-fit service was available.
- Severity: info
- Raised by: the text readers, writers and editing methods
- Example: A deck with `a:normAutofit` is saved by an application that does not reference `PowerSharp.Rendering`, after its text was changed.

Remediation: Reference `PowerSharp.Rendering` so that the autofit values are computed before saving, or let PowerPoint recompute them.

## PS1111

- Name: `TextLimitExceeded`
- Meaning: Text limit exceeded (limit name and value in the diagnostic).
- Severity: error
- Raised by: the text readers, writers and editing methods
- Example: `SetText` with more paragraphs than `ResourceLimits` allows for one body.

Remediation: Split the text over several bodies or slides, or raise the limit that the diagnostic names in `ResourceLimits`.

## PS1112

- Name: `MarkdownConstructNotSupportedBySetMarkdown`
- Meaning: Markdown construct not supported by SetMarkdown; written as literal text.
- Severity: info
- Raised by: the text readers, writers and editing methods
- Example: `SetMarkdown` of a table: the pipes stay in the text.

Remediation: Build the construct with the model (a table, a picture, a hyperlink) and use Markdown for the rest.
