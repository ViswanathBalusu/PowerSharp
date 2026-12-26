# Lint rules PSL0601 to PSL0603

The lint rules about the file as a package (spec 06). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSL0601

- Name: `OrphanedParts`
- Meaning: Parts not reachable from the package relationships (orphans).
- Severity: info
- Raised by: lint

Remediation: Nothing to do: a save leaves the parts out. `sanitizeDocument` lists and removes what else is hidden.

## PSL0602

- Name: `PackageRepairedAtLoad`
- Meaning: The package needed structural repairs at load (PS06xx warnings); saving will normalize it.
- Severity: info
- Raised by: lint

Remediation: Check the deck and save it; the saved file is in order.

## PSL0603

- Name: `SignatureInvalidatedBySave`
- Meaning: The deck is digitally signed and has unsaved changes, so saving invalidates the signature.
- Severity: info
- Raised by: lint

Remediation: Sign again with `signPresentation` after the last edit, or remove the signatures with `removeSignatures`.
