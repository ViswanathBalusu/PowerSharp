# OpenDocument error codes PSA2301 and PSA2302

The errors of the operations that save or preview an OpenDocument file (spec 23 section 12.2). They reject the operation and write nothing. Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSA2301

- Name: `InvalidOdpSaveOptionsValue`
- Meaning: Invalid odpSaveOptions value (JSON Pointer, expected and found values).
- Severity: error
- Raised by: the operations that save or preview an OpenDocument file
- Example: `"version":"1.5"` in `odpSaveOptions`; `expected` has the versions.

Remediation: Send one of the values that `expected` lists at the place that the JSON Pointer names. The schema `odpSaveOptions` has every member with its values.

## PSA2302

- Name: `LossPolicyFailAndConversionWouldLose`
- Meaning: lossPolicy fail and the conversion would lose content (report attached, nothing written).
- Severity: error
- Raised by: the operations that save or preview an OpenDocument file
- Example: `"lossPolicy":"fail"` for a deck with a waterfall chart.

Remediation: Read the report of the error, change the elements it names, or send the lossPolicy approximateAndReport when the losses are acceptable.
