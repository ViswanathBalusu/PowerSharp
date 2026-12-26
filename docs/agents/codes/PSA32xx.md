# Operation errors PSA3201 to PSA3207

What the operations and save options on protection, labels and signatures refuse, and what they warn of (spec 32). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSA3201

- Name: `UnknownSecret`
- Meaning: The secret reference is unknown to the host.
- Raised by: an operation or a save option

Remediation: Use the name of a secret that the host registered. Never put the secret itself in an operation.

## PSA3202

- Name: `UnknownCertificate`
- Meaning: The certificate reference is unknown or has no private key.
- Raised by: an operation or a save option

Remediation: Use the name of a certificate whose private key the host holds.

## PSA3203

- Name: `ApprovalRequired`
- Meaning: The destructive operation needs approval, which was not given or was denied.
- Raised by: an operation or a save option

Remediation: Ask the person or the host application to approve the operation, and send the batch again.

## PSA3204

- Name: `MalformedGuid`
- Meaning: A label or site identifier is not a GUID.
- Raised by: an operation or a save option

Remediation: Use the GUIDs that the administrator of the labels gives.

## PSA3205

- Name: `OptionNotValidForCurrentFormat`
- Meaning: The option is not valid for the current format.
- Raised by: an operation or a save option

Remediation: Leave the option out, or save the deck in a format that has it.

## PSA3206

- Name: `WeakSettingsRejected`
- Meaning: The settings are weak (standard or RC4 kinds, or a spin count below 100,000) and allowWeak is not true.
- Raised by: an operation or a save option

Remediation: Choose agile encryption or set `allowWeak`.

## PSA3207

- Name: `TimestampClientMissing`
- Meaning: The baselineT signature level needs a host timestamp client.
- Raised by: an operation or a save option

Remediation: Use `baselineB`, or let the host configure a time stamp service.
