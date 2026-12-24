# Enhancement error codes PSA4001 to PSA4013

The errors of the operations and tools of the enhancements (spec 40 section 12). They reject the operation and change nothing, unless the severity is a warning. Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)).

## PSA4001

- Name: `LogVersionMismatch`
- Meaning: The operation log version does not match the deck version and AllowRebase is not set.
- Severity: error
- Raised by: replayOperationLog
- Cause: The log was recorded on another version of the deck, or the deck was changed after it.
- Example: A log whose first entry expects version 12 is replayed on a deck of version 15.

Remediation: The error states the version that the next entry of the log expects and the version of the deck. Replay the log on the deck state it was recorded on, or export the log again from that version. With allowRebase the entries apply to another version, guarded only by their expectText and expectValue; read the conflicts in the result.

## PSA4002

- Name: `GenerationBoundExceeded`
- Meaning: Repetition or nesting exceeds the generation bounds.
- Severity: error
- Raised by: bindTemplate
- Cause: A repetition over a long list or blocks inside blocks would make more paragraphs or slides than the options allow.
- Example: `{{#each rows}}` over 200,000 rows in one text box.

Remediation: The error names the limit (generated paragraphs, generated slides or nesting of blocks) and the ref where it was exceeded; the deck is unchanged. Bind less data at a time, for example by splitting a long list over several calls, or nest fewer blocks. The host can raise the limit.

## PSA4003

- Name: `UnresolvedBindingPath`
- Meaning: A binding path cannot be resolved and Unresolved is Error.
- Severity: error
- Raised by: bindTemplate
- Cause: The data has no member with the name in the template, or the name is spelled in another way.
- Example: `{{customer.name}}` with the data `{ "client": { "name": "Contoso" } }`.

Remediation: The data has no value for a path of the template, or the expression cannot be used. Add the value to the data, spelled as in the template (extractBindingSchema lists what a template expects), or correct the expression. To accept missing data, bind with unresolved keep or blank instead of error.

## PSA4004

- Name: `MarkdownParseFailure`
- Meaning: The Markdown cannot be parsed.
- Severity: error
- Raised by: importMarkdown
- Cause: The text cannot be read as Markdown with the front matter that the import knows.
- Example: A front matter block that opens with `---` and never closes; the error has its line and column.

Remediation: The error carries line and column.

## PSA4005

- Name: `UnknownSanitizeCategory`
- Meaning: The sanitize category is unknown.
- Severity: error
- Raised by: sanitizeDocument
- Cause: A name in `categories` is not one of the sanitize categories, or it is written with other capitals.
- Example: `{ "op": "sanitizeDocument", "categories": [ "Comments" ] }`; the name is `comments`.

Remediation: The error names the category that sanitizeDocument does not know. Use the names that the operation's schema lists, written exactly as there; inspectDocument gives with each finding the category that removes it.

## PSA4006

- Name: `InvalidBrandKit`
- Meaning: The brand kit is invalid.
- Severity: error
- Raised by: applyBrandKit, checkBrandKit
- Cause: A member of the kit has a value of the wrong form or outside its range.
- Example: `"allowedColors": [ "blue-ish" ]`.

Remediation: The JSON pointer names the member of the kit that is wrong and the message says why. Correct it: colors are #RRGGBB or theme color names, sizes and distances are points, and colorTolerance is a CIEDE2000 distance.

## PSA4007

- Name: `ReflowLeftShapesUnplaced`
- Meaning: The reflow left shapes unplaced (a warning).
- Severity: warning
- Raised by: resizeSlides, previewReflow
- Cause: The new size leaves no room for a shape at its place, so it is outside the slide or on a placeholder.
- Example: A 16:9 slide full of pictures is resized to 4:3 with the mode `reflow`.

Remediation: The resize was applied, and the warning names each shape that lies outside the slide or covers a placeholder by more than a tenth of its area. Move or resize these shapes with setBounds, or resize the original deck with the mode fit or scale, which keep the shapes in their arrangement.

## PSA4008

- Name: `MalformedXliff`
- Meaning: The XLIFF document is malformed.
- Severity: error
- Raised by: importXliff
- Cause: The file is not well-formed XLIFF 2, or a translation tool changed the IDs or the inline codes.
- Example: A `<target>` in which the code `<pc id="1">` of the source is missing.

Remediation: The message says what is wrong and where. Correct the file, or export the deck to XLIFF again and translate that file: it must be well-formed XLIFF 2 without a document type declaration, with trgLang set when it has targets, and with the unit IDs and inline codes of the export. The deck is unchanged.

## PSA4009

- Name: `NoCredentialConfigured`
- Meaning: No credential is configured for provenance.
- Severity: error
- Raised by: addProvenance
- Cause: The operation names a credential that the host did not register.
- Example: `{ "op": "addProvenance", "credential": "press-office" }` on a host without credentials.

Remediation: Signing needs a credential that the host registered, and there is none under the handle. Ask the user or the host to configure one, then call the operation again with its handle. Never put a certificate or a private key into the operation.

## PSA4010

- Name: `DeckNotOpen`
- Meaning: The deck handle is not open.
- Severity: error
- Raised by: diffDecks, deriveBrandKit
- Cause: The deck was closed, or the handle was never given out.
- Example: `diffDecks` with the handle of a deck that was closed before.

Remediation: No deck is open under this handle: it was closed, or the handle is misspelled. Use the handle that the tool that opened, created or built the deck returned, or open the deck again.

## PSA4011

- Name: `UnresolvedMergeConflicts`
- Meaning: The merge has unresolved conflicts and the policy is Fail.
- Severity: error
- Raised by: mergeDecks
- Cause: Both sides changed the same property of the same element to different values.
- Example: One side renames a slide title to "Plan" and the other side to "Strategy".

Remediation: Both sides changed the same elements, and the policy fail returns no merged deck. The error lists each conflict with its ref and both values. Make the two sides agree on them, or merge again with the policy preferOurs, preferTheirs or keepBoth, which keeps a copy of the shape or slide of theirs beside ours.

## PSA4012

- Name: `InvalidDeckAsCodeDocument`
- Meaning: The deck-as-code document fails schema validation.
- Severity: error
- Raised by: importDeckAsCode
- Cause: A member is missing, unknown or of the wrong type.
- Example: A document without `schemaVersion`.

Remediation: A JSON Pointer names the offending location.

## PSA4013

- Name: `BrandViolationNotFixed`
- Meaning: A brand violation was not fixed.
- Severity: warning
- Raised by: applyBrandKit
- Cause: The kit has no color or font that is near enough, or the element cannot be changed by the operation.
- Example: A text color that is further from every color of the kit than `colorTolerance`.

Remediation: The warning names the rule and the element. Change it with other operations, or raise the tolerance of the kit and apply it again.
