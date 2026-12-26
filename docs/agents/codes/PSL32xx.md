# Lint rules PSL3201 to PSL3206

The lint rules about protection, labels and signatures (spec 32). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSL3201

- Name: `EncryptionIsWeak`
- Meaning: Encryption is weak (RC4 CryptoAPI, standard encryption, SHA-1, or spin count below 100,000).
- Severity: warning
- Raised by: lint

Remediation: Set the password again with `setPassword`, agile encryption and the defaults; the host has to know the secret.

## PSL3202

- Name: `SignatureIsInvalidOrPendingChanges`
- Meaning: A signature is invalid, or pending changes will invalidate it at save.
- Severity: warning
- Raised by: lint

Remediation: Apply the suggested `removeSignatures`, and sign again with `signPresentation` after the last edit.

## PSL3203

- Name: `NoSensitivityLabelAlthoughLintOptionsSecurity`
- Meaning: No sensitivity label although LintOptions.Security.RequiredLabelSiteId is set.
- Severity: error
- Raised by: lint

Remediation: Apply the suggested `setSensitivityLabel`, or set the label that fits the content.

## PSL3204

- Name: `LabelsExistOnlyAsLegacyMSIP`
- Meaning: Labels exist only as legacy MSIP_Label_* properties.
- Severity: info
- Raised by: lint

Remediation: Nothing to do: a save writes the current form.

## PSL3205

- Name: `OLEObjectCarriesExecutableScriptShortcut`
- Meaning: An OLE object carries Executable, Script, Shortcut or MacroEnabledDocument flags.
- Severity: warning
- Raised by: lint

Remediation: Do not open the object. Apply the suggested `deleteElement` unless its sender confirms it.

## PSL3206

- Name: `WriteProtectionUsesSHA1`
- Meaning: Write protection uses SHA-1 or the legacy form.
- Severity: info
- Raised by: lint

Remediation: Set the protection again with `setWriteProtection`; the host has to know the secret.
