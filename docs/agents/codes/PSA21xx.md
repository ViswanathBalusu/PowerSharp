# Operation errors PSA2101 to PSA2104

What the operations and save options on PPTX files refuse, and what they warn of (spec 21). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSA2101

- Name: `MacroContentRejected`
- Meaning: The deck has macro content, macros is set to fail and the target format has no macros.
- Raised by: an operation or a save option

Remediation: Save as `pptm`, `ppsm` or `potm`, or let the save drop the macros.

## PSA2102

- Name: `OptionNotValidForFormat`
- Meaning: The option is not valid for the target format.
- Raised by: an operation or a save option

Remediation: Leave the option out, or save in a format that has it.

## PSA2103

- Name: `UnknownPreservedContentKind`
- Meaning: The preserved content kind is unknown.
- Raised by: an operation or a save option

Remediation: Use extension, element, attribute, alternateContent or part.

## PSA2104

- Name: `PreservedContentRemoved`
- Meaning: Preserved content was removed.
- Raised by: an operation or a save option

Remediation: Nothing to do; the warning lists what removePreservedContent removed. Run the request as a dry run to see it first.
