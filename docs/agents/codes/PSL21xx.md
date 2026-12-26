# Lint rules PSL2101 to PSL2105

The lint rules about PPTX files (spec 21). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSL2101

- Name: `DeckHasVBAProject`
- Meaning: The deck has a VBA project and its target format is not macro-enabled.
- Severity: warning
- Raised by: lint

Remediation: Save with the save request of the message, which has the format with macros.

## PSL2102

- Name: `PreservedContentThatNonPPTXExport`
- Meaning: Preserved content that a non-PPTX export will drop (counts by kind).
- Severity: info
- Raised by: lint

Remediation: Keep a PPTX beside the export, or accept that the content is not in it.

## PSL2103

- Name: `RepairsWereAppliedOnLoad`
- Meaning: Repairs were applied on load (codes and parts).
- Severity: warning
- Raised by: lint

Remediation: Compare the parts that the message names with the source, and save the deck, which writes them correctly.

## PSL2104

- Name: `StrictTargetWithContentStrictCannot`
- Meaning: Strict target with content Strict cannot express.
- Severity: warning
- Raised by: lint

Remediation: Save with the save request of the message, which has the conformance `transitional`.

## PSL2105

- Name: `ExternalRelationships`
- Meaning: External relationships (linked files, web targets) listed with their targets.
- Severity: info
- Raised by: lint

Remediation: Check that the targets may be seen by those who get the deck. `sanitizeDocument` with `externalLinks` removes them.
