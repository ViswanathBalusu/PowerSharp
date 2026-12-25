# XPS request error codes PSA2801 to PSA2802

Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below (spec 28 section 12.3).

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PSA2801

- Name: `VariantConflictsWithOutputTargetS`
- Meaning: Variant conflicts with the output target's extension, or a field is not valid for the variant.
- Cause: The extension of the target is that of the other variant, or a member does not belong to the variant.

Remediation: Use .xps with the variant xps and .oxps with the variant oxps, or leave variant out: the extension then decides.

## PSA2802

- Name: `FontCannotBeEmbeddedAndFonts2`
- Meaning: A font cannot be embedded and fonts.restricted is error.
- Cause: The license of a font forbids embedding, and the request makes this an error.

Remediation: Set xps.fonts.restricted to outline, or give the text an embeddable font with formatText.
