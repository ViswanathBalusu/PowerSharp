# Diagnostic codes PS3301 to PS3309

What loading and saving says about macros (spec 33). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PS3301

- Name: `VBACompressionStreamCorrupt`
- Meaning: VBA compression stream corrupt.
- Severity: error
- Raised by: reading or writing a file

Remediation: The macros are damaged. Take them from the source, or remove them with `removeVbaProject`.

## PS3302

- Name: `ProjectCodePageUnavailable`
- Meaning: Project code page unavailable; system ANSI used.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Check texts with accents in the macros, because another code page was used to read them.

## PS3303

- Name: `DirRecordOverrunsStream`
- Meaning: Dir record overruns the stream.
- Severity: error
- Raised by: reading or writing a file

Remediation: The macros are damaged. Take them from the source, or remove them with `removeVbaProject`.

## PS3304

- Name: `ModuleNameAndVBNameDiffer`
- Meaning: Module name and VB_Name differ; repaired.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do; the name of the module was used.

## PS3305

- Name: `SourceContainsCharactersProjectCodePage`
- Meaning: Source contains characters the project code page cannot encode.
- Severity: error
- Raised by: reading or writing a file

Remediation: Replace the characters that the message names, or write them with `ChrW`.

## PS3306

- Name: `VBAProjectAndMacroHyperlinksRemoved`
- Meaning: VBA project and macro hyperlinks removed for a macro-free format.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Save as `pptm`, `ppsm` or `potm` to keep the macros.

## PS3307

- Name: `VBASignatureUsesSHA1`
- Meaning: VBA signature uses SHA-1 or MD5 (weak).
- Severity: info
- Raised by: reading or writing a file

Remediation: Sign the project again with a program that signs with SHA-256.

## PS3308

- Name: `VBASignaturesDroppedBecauseProjectChanged`
- Meaning: VBA signatures dropped because the project changed.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Sign the project again after the last change of the macros.

## PS3309

- Name: `MacroHyperlinkTargetsUnknownProcedure`
- Meaning: Macro hyperlink targets an unknown procedure.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Correct the name of the macro in the link, or remove the link.
