# Security

Passwords, write protection, digital signatures, sensitivity labels and risky objects (spec 32). `tests/PowerSharp.Tests/Docs/SecurityGuideSnippetTests.cs` compiles and runs the code of this page, and `samples/Security` is a program that does the same with a test certificate. [Scanning decks for risks](../guides/security-scanning.md) and [Inspect and sanitize](../guides/inspect-and-sanitize.md) cover what a deck can carry.

PowerSharp makes no network call, reads no certificate store to find a signer and takes no secret from the environment. Your program passes passwords, certificates and services in. A password is a `SecretValue`, which wipes its characters when you dispose it and never shows them in `ToString`.

## Passwords

`Presentation.Security` has what the next save does. `presentation` and `certificate` are yours.

```csharp
using var password = SecretValue.FromChars(passwordText);
presentation.Security.SetPassword(password);
using var encrypted = new MemoryStream();
presentation.Save(encrypted, DocumentFormat.Pptx);
using var opened = Presentation.Load(encrypted.ToArray(), new LoadOptions { Password = password });
EncryptionInfo? encryption = opened.Security.Encryption;
opened.Security.RemovePassword();
presentation.Security.RemovePassword();
```

`LoadOptions.PasswordProvider` is asked instead when you do not know the password yet, at most `MaxPasswordAttempts` times (3 when not set, 10 at most; `Password` counts as the first). Without a password the load throws `EncryptedDocumentException`, and with a wrong one `InvalidPasswordException`. `Presentation.Inspect` tells whether a file is encrypted and checks a password without loading the deck (`PresentationInfo.IsEncrypted`, `CheckPassword`).

`SetPassword` takes `EncryptionSettings`:

| Setting | Default | Notes |
|---|---|---|
| `Kind` | `Agile` | `Standard` and `Rc4CryptoApi` exist for old programs and are weak |
| `Hash` | SHA-512 | SHA-1, SHA-256, SHA-384 or SHA-512; Agile only |
| `KeyBits` | 256 | 128, 192 or 256; Agile only |
| `SpinCount` | 100,000 | 10,000 to 10,000,000; Agile only |

`SecuritySettings.EncryptDocumentProperties` is about the document properties of a binary file.

**Weak schemes.** A PPT, PPS or POT file with a password is encrypted with RC4 CryptoAPI, whatever `Kind` says: that format has nothing else. Reading or writing weak encryption reports `PS3201`. Set `SaveOptions.Security.RequireStrongEncryption` to refuse such a save before it writes anything. A spin count below 100,000 is reported by lint rule `PSL3201`.

```csharp
var strong = new SaveOptions { Security = new SecuritySaveOptions { RequireStrongEncryption = true } };
```

OpenDocument files have their own encryption, with OpenPGP recipients: `OdfEncryptionOptions.OpenPgpRecipients` to write, `OdpLoadOptions.OpenPgpKeys` to read; see the [ODF guide](../guides/odp.md). Files protected with rights management (IRM) are recognized and refused (`PS3206`).

Other places that take a password are `UpdatePropertiesOptions.Password` and `PasswordProvider` (document properties), `InspectOptions.Password`, `MergeSource.Password`, `PdfImportOptions.Password` and, for the PDF files that you write, `PdfEncryptionOptions.UserPassword` and `OwnerPassword` (see the [PDF guide](../guides/pdf-export.md)). `PresentationInfo` also has `Encryption`, `IsWriteProtected` and `CheckWriteProtection`.

## Write protection

A password to modify is a notice to the programs that open the file. It encrypts nothing, everybody can read the deck, and it never stops PowerSharp from editing.

```csharp
presentation.Security.SetWriteProtection(writePassword, new WriteProtectionSettings { SpinCount = 200_000 });
bool accepted = presentation.Security.VerifyWriteProtectionPassword(writePassword);
WriteProtection? protection = presentation.Security.WriteProtection;
presentation.Security.RemoveWriteProtection();
```

The defaults are SHA-512 and 100,000 iterations. SHA-1 is accepted for programs that need it, and `PSL3206` reports it. A loaded hash algorithm that is not supported is kept and cannot be verified (`PS3211`).

## Signatures

A signature is computed when the deck is saved, so it covers the edits made before the save.

```csharp
presentation.Security.Signatures.Add(new SignatureRequest(certificate) { Comments = "Approved" });
using var signed = new MemoryStream();
presentation.Save(signed, DocumentFormat.Pptx);
using var loaded = Presentation.Load(signed.ToArray());
IReadOnlyList<DigitalSignature> results = loaded.Security.Signatures.Verify();
foreach (DigitalSignature signature in results)
{
    Console.WriteLine($"{signature.Kind} {signature.Validity} {signature.CoversDocument}");
}
```

| `SignatureRequest` | Default | Notes |
|---|---|---|
| `Algorithm` | `Auto` | by the key: RSA with PKCS #1 v1.5, or ECDSA. PowerPoint does not accept `RsaPss` signatures |
| `Level` | `BaselineB` | `BaselineT` needs a `TimestampClient`; `BaselineLT` and above need `ValidationData` too |
| `Hash` | see the XML documentation | |
| `Comments`, `SignerRole`, `CommitmentType` | none | |

`Verify` takes `VerificationOptions`. Without a `ChainPolicy` the system trust store is used with revocation checked offline, and nothing is fetched. `AllowSha1` is on by default, and such a signature is reported as weak (`PS3205`); turn it off to make it invalid. `DigitalSignature.Problems` says why a signature is not `Valid`; an unsupported algorithm is `PS3204`. A certificate that your computer does not trust is a problem of the result, not a fault of the file.

**Signature policy of a save.** A save that changes signed content invalidates the signature. `SaveOptions.Security.Signatures` says what happens:

| `SignatureSavePolicy` | What the save does |
|---|---|
| `RemoveInvalidated` (default) | removes the signature and reports `PS3203` |
| `KeepInvalid` | writes it back as it is and reports `PS3203` |
| `Fail` | throws before anything is written |

```csharp
var keepSignatures = new SaveOptions { Security = new SecuritySaveOptions { Signatures = SignatureSavePolicy.Fail } };
```

`DigitalSignature` also has the certificate, `SigningTime`, `Timestamp` (`TimestampInfo`, with `IsTrusted`), `XadesLevel`, `DigestAlgorithm`, `SignatureAlgorithm`, `CoveredParts` and `UncoveredParts`. `Signatures.Remove` and `Clear` take signatures away at the next save.

## Sensitivity labels

A label says how a deck is classified. It is metadata: it encrypts nothing, and its content markings are never drawn.

```csharp
SensitivityLabel label = presentation.Security.SensitivityLabels.Set(labelId, siteId, LabelAssignmentMethod.Privileged, ContentMarkings.Footer);
bool present = presentation.Security.SensitivityLabels.Contains(labelId);
bool removed = presentation.Security.SensitivityLabels.Remove(labelId);
```

The identifiers are GUIDs of your organization. `Remove` marks the label as removed and keeps it as an audit trail; pass `LabelRemoval.Delete` to take it out. A malformed label in a file is kept and ignored (`PS3212`). Older programs read `MSIP_Label_*` custom properties; a save leaves them as they were loaded.

## Embedded objects

`presentation.Security.GetRiskSummary()` lists the embedded objects that are executables, scripts, shortcuts, macro-enabled documents, archives or links to a path outside the deck (`OleRiskFlags`). Nothing is opened or run. `NotFullyChecked` means that a limit ended the check. `PSL3205` reports the risky ones.

```csharp
SecurityRiskSummary risks = presentation.Security.GetRiskSummary();
Console.WriteLine($"{risks.Flags}, {risks.Objects.Count} objects");
```

## For agents

The operations are `setPassword`, `removePassword`, `setWriteProtection`, `removeWriteProtection`, `setReadOnlyRecommended`, `setMarkedAsFinal`, `setSensitivityLabel`, `removeSensitivityLabel`, `signPresentation`, `removeSignatures` and `verifySignatures`. They name secrets and certificates and never carry them: give an `ISecretProvider` and an `ICertificateProvider` in `ApplyOptions`. The destructive ones need approval when a host has an approver. [Security operations for agents](../ai/security-operations.md) has each with an example.

## Codes

| Code | Meaning |
|---|---|
| `PS3201` | Weak legacy encryption read or written |
| `PS3202` | Encrypted package integrity check failed |
| `PS3203` | Signatures removed or kept invalid |
| `PS3204` | Unsupported signature algorithm |
| `PS3205` | SHA-1 signature, verified only |
| `PS3206` | IRM-protected document not supported |
| `PS3207` | Unsupported encryption scheme or algorithm |
| `PS3208` | Invalid encryption parameters or structure |
| `PS3209` | Encrypted package has no integrity information |
| `PS3210` | Unknown key encryptor ignored |
| `PS3211` | Write-protection hash algorithm not supported |
| `PS3212` | Malformed sensitivity label preserved and ignored |
| `PSA3201`, `PSA3202`, `PSA3203`, `PSA3204`, `PSA3205`, `PSA3206`, `PSA3207` | Errors of the security operations: unknown secret or certificate, missing approval, bad GUID, option of another format, weak settings, no time stamp service |
| `PSL3201` | Weak encryption |
| `PSL3202` | Broken or soon invalid signature |
| `PSL3203` | Required sensitivity label missing |
| `PSL3204` | Labels only in the legacy properties |
| `PSL3205` | Risky embedded object |
| `PSL3206` | Weak write protection |

The full texts are in [the code reference](../reference/codes.md).
