# Operation errors PSA2201 to PSA2203

What the operations and save options on binary PowerPoint files refuse, and what they warn of (spec 22). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSA2201

- Name: `UnknownConversionFormat`
- Meaning: The conversion preview format is unknown.
- Raised by: an operation or a save option

Remediation: Use one of the formats that the operation previews: ppt, pps, pot, odp, otp or fodp.

## PSA2202

- Name: `InvalidPptSaveOption`
- Meaning: A PPT save option is invalid.
- Raised by: an operation or a save option

Remediation: Use one of the names or values that the error lists.

## PSA2203

- Name: `ConversionLossRejected`
- Meaning: The save would lose content and the loss policy is fail; nothing was written.
- Raised by: an operation or a save option

Remediation: Read the conversion report of the result, remove what it lists, or choose `approximateAndReport`.
