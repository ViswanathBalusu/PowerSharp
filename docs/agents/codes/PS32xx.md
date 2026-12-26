# Diagnostic codes PS3201 to PS3212

What loading and saving says about protection, labels and signatures (spec 32). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PS3201

- Name: `WeakLegacyEncryptionReadOrWritten`
- Meaning: Weak legacy encryption read or written (standard encryption, RC4 CryptoAPI).
- Severity: info
- Raised by: reading or writing a file

Remediation: Save an OOXML format with agile encryption: `setPassword` with `kind` agile. The binary PowerPoint formats have only RC4.

## PS3202

- Name: `EncryptedPackageIntegrityCheckFailed`
- Meaning: Encrypted package integrity check failed.
- Severity: error
- Raised by: reading or writing a file

Remediation: Do not trust the file: it was changed or damaged after it was encrypted. Ask for a new copy.

## PS3203

- Name: `SignaturesRemovedOrKeptInvalidBecause`
- Meaning: Signatures removed or kept invalid because signed content changed or the format changed.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Sign the deck again after the last edit with `signPresentation`, or save an unchanged deck.

## PS3204

- Name: `SignatureUsesUnsupportedAlgorithm`
- Meaning: Signature uses an unsupported algorithm.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Ask the signer for a signature with RSA or ECDSA and SHA-256 or better.

## PS3205

- Name: `SignatureUsesSHA1`
- Meaning: Signature uses SHA-1 (verify-only).
- Severity: info
- Raised by: reading or writing a file

Remediation: Ask the signer for a signature with SHA-256 or better.

## PS3206

- Name: `IRMProtectedDocumentNotSupported`
- Meaning: IRM-protected document not supported.
- Severity: error
- Raised by: reading or writing a file

Remediation: Open the file in a program that has the rights, save it without protection and load that.

## PS3207

- Name: `UnsupportedEncryptionSchemeOrAlgorithm`
- Meaning: Unsupported encryption scheme or algorithm.
- Severity: error
- Raised by: reading or writing a file

Remediation: Open the file in the program that encrypted it and save it with agile encryption.

## PS3208

- Name: `InvalidEncryptionParametersOrStructure`
- Meaning: Invalid encryption parameters or structure.
- Severity: error
- Raised by: reading or writing a file

Remediation: The file is damaged. Copy it again or ask for a new one.

## PS3209

- Name: `EncryptedPackageHasNoIntegrityInformation`
- Meaning: Encrypted package has no integrity information.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do to read it. Set the password again with agile encryption, which finds changes of the file.

## PS3210

- Name: `UnknownKeyEncryptorIgnored`
- Meaning: Unknown key encryptor ignored.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do; the password opened the file.

## PS3211

- Name: `WriteProtectionHashAlgorithmNotSupported`
- Meaning: Write-protection hash algorithm not supported; protection preserved unverified.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Set the protection again with `setWriteProtection` if its password is known.

## PS3212

- Name: `MalformedSensitivityLabelPreservedAndIgnored`
- Meaning: Malformed sensitivity label preserved and ignored.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Set the label again with `setSensitivityLabel` and the GUIDs of the administrator.
