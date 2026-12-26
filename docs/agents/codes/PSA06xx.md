# Operation errors PSA0601 to PSA0604

What the operations and save options on the file as a package refuse, and what they warn of (spec 06). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSA0601

- Name: `CompressionLevelOutOfRange`
- Meaning: Compression level outside 0 to 9.
- Raised by: an operation or a save option

Remediation: Give a level from 0 to 9: 6 is the default and 0 stores without compression.

## PSA0602

- Name: `Zip64Required`
- Meaning: zip64: never but the deck needs Zip64.
- Raised by: an operation or a save option

Remediation: Set `zip64` to `ifNecessary`, which uses Zip64 only when the deck needs it.

## PSA0603

- Name: `StrictWouldDropContent`
- Meaning: Strict requested but the deck has Transitional-only content that would be dropped.
- Raised by: an operation or a save option

Remediation: Save with the conformance `transitional`, or remove the content that the error lists.

## PSA0604

- Name: `UnknownPackageOption`
- Meaning: Unknown package option or value.
- Raised by: an operation or a save option

Remediation: Use one of the names or values that the error lists.
