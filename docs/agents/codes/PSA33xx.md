# Operation errors PSA3301 to PSA3305

What the operations and save options on macros refuse, and what they warn of (spec 33). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSA3301

- Name: `UnknownMacroModule`
- Meaning: The macro module does not exist.
- Raised by: an operation or a save option

Remediation: Take the name from `describeMacros`, or give `kind` to add a module.

## PSA3302

- Name: `InvalidMacroModuleName`
- Meaning: The macro module name is invalid.
- Raised by: an operation or a save option

Remediation: Use 1 to 31 letters, digits and underscores, with a letter first, and no word that VBA reserves.

## PSA3303

- Name: `MacroApprovalRequired`
- Meaning: Changing macro code needs approval, which was not given or was denied.
- Raised by: an operation or a save option

Remediation: Ask the person or the host application to approve the change of the macros, and send the batch again.

## PSA3304

- Name: `DocumentModuleNotRemovable`
- Meaning: A document module cannot be removed.
- Raised by: an operation or a save option

Remediation: Replace its source with `setMacroSource`, or remove all macros with `removeVbaProject`.

## PSA3305

- Name: `MacroSourceNotEncodable`
- Meaning: The macro source cannot be encoded in the code page of the project.
- Raised by: an operation or a save option

Remediation: Write the character that the error names with `ChrW`.
