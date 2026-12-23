# Text operation error codes PSA1101 to PSA1113

The error catalog of the text operations (spec 11 section 12.3, FR-TXT-440). Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below; the operation sets `hint` from the facts of the request. PSA1110 and PSA1113 are warnings on the result of an operation that succeeded.

This page is written by hand next to `src/PowerSharp/Agent/Errors/TextOperationErrors.cs`; the test `TextOperationErrorTests` checks it.

## PSA1101

- Name: `TextContainsCharacter`
- Meaning: Text contains a character that is not allowed.
- Severity: error
- Raised by: `setText`, `insertText`, `insertParagraph`, `addShape` and every other operation with text
- Example: `insertText` with a `text` that holds U+0007.

Remediation: Remove the control character that the message names. Use \n for a paragraph and \u000b for a line break; the text of one paragraph or run has no \n.

## PSA1102

- Name: `RangeOrOffsetOutsideTargetS`
- Meaning: Range or offset outside the target's agent text.
- Severity: error
- Raised by: `insertText`, `deleteText`, `insertField`, `splitParagraph`, `setLanguage`
- Example: `deleteText` of `@3..20` in a paragraph of 10 characters.

Remediation: Use offsets from 0 to the length of the text, which expected gives; found holds the current text. An insertion point is an empty range such as @5..5.

## PSA1103

- Name: `RangeSplitsFieldMathItemPreserved`
- Meaning: Range splits a field, math item, preserved item or surrogate pair.
- Severity: error
- Raised by: `insertText`, `deleteText`, `insertField`, `splitParagraph`, `setLanguage`
- Example: `insertText` at an offset inside the cached text of a slide-number field.

Remediation: Move the offset to one of the two boundaries in expected: a field, a formula, a preserved item and a surrogate pair are never split.

## PSA1104

- Name: `InvalidRegularExpression`
- Meaning: Invalid regular expression.
- Severity: error
- Raised by: `replaceText`, `highlightText` (not implemented yet)
- Example: `replaceText` with `regex: true` and `find: "("`.

Remediation: Correct the pattern at the position in the message, or set regex to false to search for the text as it is written.

## PSA1105

- Name: `RegularExpressionTimedOut`
- Meaning: Regular expression timed out.
- Severity: error
- Raised by: `replaceText`, `highlightText` (not implemented yet)
- Example: `replaceText` with a pattern such as `(a+)+$` on a long text.

Remediation: Simplify the pattern, avoid nested repetition, or narrow the scope.

## PSA1106

- Name: `LanguageTagIsNotWellFormed`
- Meaning: Language tag is not well-formed BCP 47.
- Severity: error
- Raised by: `setLanguage`, `insertField`, and every operation with a run format
- Example: `setLanguage` with `english please`.

Remediation: Write a language, then an optional script and region, joined by hyphens, as in en-US, de-DE or zh-Hans-CN.

## PSA1107

- Name: `BulletSpecificationIsInconsistent`
- Meaning: Bullet specification is inconsistent.
- Severity: error
- Raised by: `setBullets`, `setText`, `insertParagraph`, `addShape`
- Example: `setBullets` of type `number` with a bullet character.

Remediation: Give only the members of the kind: char for character, scheme and startAt for number, image for picture; font, color and size for every kind but none.

## PSA1108

- Name: `MoreThan32TabStops`
- Meaning: More than 32 tab stops.
- Severity: error
- Raised by: `setParagraphFormat`, `setTextStyle`
- Example: `setParagraphFormat` with 40 tab stops.

Remediation: Give at most 32 tab stops, or use a table for more columns.

## PSA1109

- Name: `TextStyleTargetAndStyleName`
- Meaning: Text-style target and style name do not match.
- Severity: error
- Raised by: `setTextStyle`
- Example: A text-style operation on the master with a style name that its target does not have.

Remediation: Use title, body or other for a master, notes for notesMaster and default for deck, and leave style out for a shape.

## PSA1110

- Name: `AutofitCannotBeRecomputedWithoutPowerSharp`
- Meaning: Autofit cannot be recomputed without PowerSharp.Rendering (warning).
- Severity: warning
- Raised by: `setAutofit`
- Example: `setText` with autofit on in a program that does not reference `PowerSharp.Rendering`.

Remediation: The values were written as given and PowerPoint recomputes them when the text is edited. Register PowerSharp.Rendering to compute them, or set recompute to false.

## PSA1111

- Name: `ReplacementLimitReached`
- Meaning: Replacement limit reached.
- Severity: error
- Raised by: `replaceText` (not implemented yet)
- Example: `replaceText` with `maxReplacements: 1` on a deck with two matches.

Remediation: Raise maxReplacements to the number of matches in found, or narrow the scope.

## PSA1112

- Name: `FieldTypeCannotBeInserted`
- Meaning: Field type cannot be inserted.
- Severity: error
- Raised by: `insertField`
- Example: `insertField` with a field type that the model cannot write.

Remediation: Use slideNumber, dateTime with format 1 to 13, header or footer; insert any other text with insertText.

## PSA1113

- Name: `LastParagraphWasEmptied`
- Meaning: Every paragraph was deleted, and one empty paragraph is left (warning).
- Severity: warning
- Raised by: `deleteParagraph`
- Example: `deleteParagraph` of every paragraph of a body.

Remediation: A text always has a paragraph. Write new text with setText, or remove the shape with deleteElement.
