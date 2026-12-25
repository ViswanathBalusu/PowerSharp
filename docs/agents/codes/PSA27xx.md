# Export request error codes PSA2701 to PSA2710

Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below (spec 27 sections 10, 12.4 and 12.5).

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PSA2701

- Name: `UnknownFormatOrItsPackage`
- Meaning: Unknown format, or its package is not referenced.
- Cause: The member format has a name that no exporter of the host has.

Remediation: Use one of the names in expected; describeExportFormats lists every format with its options.

## PSA2702

- Name: `SelectionInvalidOrEmpty`
- Meaning: Selection invalid or empty (bad range, non-slide ref, only hidden slides).
- Cause: The slides are refs that do not exist, a range that cannot be read, or only hidden slides.

Remediation: Read the deck again for the refs of its slides, or use positions such as 1-3,5. Set includeHidden to true when every selected slide is hidden.

## PSA2703

- Name: `OptionCombinationConflictsWithComplianceProfile`
- Meaning: Option combination conflicts with the compliance profile.
- Cause: Two members of the request exclude each other under the compliance.

Remediation: Leave out the member that jsonPointer names, for example encryption, or use the compliance pdf-1.7.

## PSA2704

- Name: `OutputTargetMissingOrRefused`
- Meaning: Output target missing or refused by the host.
- Cause: The request has no output, or the host does not write to its target.

Remediation: Use a target inside the places that the host allows, as expected or the message says. Set overwrite only when the user wants the file replaced.

## PSA2705

- Name: `InlineSecretRefusedOrSecretReference`
- Meaning: Inline secret refused, or a secret reference cannot be resolved.
- Cause: The request has a password in it, or the host has no secret of the name.

Remediation: Never write a password in a request: ask the user for the name of a secret of the host, and give it in userPasswordRef or ownerPasswordRef.

## PSA2706

- Name: `AccessibilityPrerequisiteMissing`
- Meaning: Accessibility prerequisite missing (language, alternate text, document title).
- Cause: An accessible file needs a language, a title and descriptions that the deck does not have.

Remediation: Apply the suggestedOps: setProperties for the language or the title, and setAltText for every element that is listed.

## PSA2707

- Name: `FontCannotBeEmbeddedAndFonts`
- Meaning: A font cannot be embedded and fonts.restricted is error.
- Cause: The license of a font forbids embedding, and the request makes this an error.

Remediation: Set pdf.fonts.restricted to outline, or give the text an embeddable font with formatText.

## PSA2708

- Name: `ExportFailedWhileWriting`
- Meaning: Export failed while writing.
- Cause: The exporter stopped while it wrote the file; the message starts with its own code.

Remediation: Look up the code at the start of the message, correct what it names and send the request again. No file was kept.

## PSA2709

- Name: `ExportCancelledOrHostTime`
- Meaning: Export cancelled, or a host time or size budget exceeded.
- Cause: The host limits the time or the size of an export.

Remediation: Export fewer slides at once, or use a lower picture resolution; the message has the limit.

## PSA2710

- Name: `SignatureRequestedButHostHas`
- Meaning: Signature requested but the host has no signing service for certificateRef.
- Cause: The request wants a signed file, and the host cannot sign.

Remediation: Leave signature out, or ask the user to set up a signing service in the host.
