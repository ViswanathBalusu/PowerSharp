# Lint rules PSL3301 to PSL3305

The lint rules about macros (spec 33). What the library says about the risk of macros is a heuristic, not a verdict. Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSL3301

- Name: `DeckContainsMacrosWithAutoExecution`
- Meaning: The deck contains macros with auto-execution entry points.
- Severity: warning
- Raised by: lint

Remediation: Read the macros with `getMacroSource` without running them. Apply the suggested `removeVbaProject` if nobody needs them. The finding is a heuristic, not a verdict.

## PSL3302

- Name: `MacroCombinesAutoExecEntryPoint`
- Meaning: A macro combines an auto-exec entry point with a flagged capability (shell, download, dynamic code).
- Severity: warning
- Raised by: lint

Remediation: Review the places that the message names with `getMacroSource`; `analyzeMacros` has the whole report. The finding is a heuristic, not a verdict.

## PSL3303

- Name: `DeckHasMacrosButNoVBA`
- Meaning: The deck has macros but no VBA signature.
- Severity: info
- Raised by: lint

Remediation: Sign the project with PowerPoint, or accept that programs warn of the macros.

## PSL3304

- Name: `MacroHyperlinkTargetsUnknownProcedure`
- Meaning: A macro hyperlink targets an unknown procedure (PS3309).
- Severity: warning
- Raised by: lint

Remediation: Correct the name of the macro in the link, or remove the link.

## PSL3305

- Name: `SavingToCurrentTargetFormatWould`
- Meaning: Saving to the current target format would drop macros.
- Severity: info
- Raised by: lint

Remediation: Save as `pptm`, `ppsm`, `potm` or a binary PowerPoint format to keep the macros.
