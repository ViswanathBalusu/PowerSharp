# 32. Security: encryption, protection, signatures, labels

Status: Draft 0.1 · Area code: SEC · Epic: [E32](../backlog/E32-security.md) · Depends on: [01](01-architecture.md), [05](05-diagnostics-limits-resources.md), [06](06-packaging.md), [07](07-document-model.md), [15](15-media-ole-ink-zoom.md), [21](21-pptx-io.md), [22](22-ppt-binary-io.md), [23](23-odp-io.md), [33](33-vba.md), [38](38-ai-agent-interface.md), [39](39-ai-services-mcp.md)

## 1. Scope

In scope:

- OOXML document encryption per [MS-OFFCRYPTO]: agile encryption (read all hash and AES variants; write SHA-512 with AES-256 and spin count 100,000 by default) with data integrity (HMAC), standard encryption (read; write AES-128 for compatibility), the compound-file container (`EncryptionInfo`, `EncryptedPackage`, `\006DataSpaces`), streaming decryption into the blob store, and rejection of extensible encryption.
- PPT RC4 CryptoAPI encryption ([MS-OFFCRYPTO] binary document encryption): `CryptSession10Container`, per-persist-object block rekeying, the `Pictures` stream, the encrypted summary information stream, reading and writing.
- Encrypted-document detection, password and secret handling, password checks without full load, and properties-only inspection.
- Write protection (`modifyVerifier` hashing and its binary counterpart), "read-only recommended", "mark as final", and the protection operations a protection manager offers.
- Digital signatures for OPC packages: XML-DSig with the Office signature objects, the relationship transform of ECMA-376 Part 2, XAdES signed properties, verification, signing with `X509Certificate2`, RFC 3161 timestamps, removal, and invalidation warnings when a signed deck is modified. Binary-document signatures (P2 verify, P3 sign). VBA signatures are handed to [33](33-vba.md).
- Sensitivity labels: the `LabelInfo` part and stream and the legacy `MSIP_Label_*` custom properties; read, write, remove; no enforcement.
- Detection and rejection of IRM-protected files; OLE package risk flags as data for agents and scanners; security limits; the security agent surface.

Out of scope here, with pointers:

- ODF encryption algorithms and ODF signatures: [23](23-odp-io.md) (this chapter supplies the shared secret handling, random source and XML-DSig verifier).
- PDF encryption, permissions and PAdES signatures: [27](27-pdf-export.md).
- VBA project signatures: [33](33-vba.md).
- Security scanning, document inspection and sanitization: chapter 40, which consumes the risk flags defined here.
- Enforcing label policies (encryption, watermarks, headers) — labels are metadata only. Decrypting IRM content.

## 2. Normative references

The newest published edition or revision is normative (ADR-0008); E00 records them in `docs/standards/README.md`.

| Reference | Used for |
|---|---|
| [MS-OFFCRYPTO] Office Document Cryptography Structure, latest revision: 2.3.4.1–2.3.4.4 (data spaces), 2.3.4.5–2.3.4.9 (standard encryption: `EncryptionInfo`, key generation, verifier generation and verification), 2.3.4.6 (extensible encryption, rejected), 2.3.4.10–2.3.4.15 (agile encryption: `EncryptionInfo`, key generation, IV generation, `PasswordKeyEncryptor`, `DataIntegrity`, data encryption), 2.3.5 (RC4 CryptoAPI encryption: header, key generation, `EncryptedStreamDescriptor`, encrypted summary stream, verifier), 2.4 (write protection), 2.5 (binary document digital signatures), IRM data spaces, sensitivity label metadata (`LabelInfo`) | Encryption, protection, binary signatures, IRM detection, labels |
| [MS-PPT], latest revision: `CryptSession10Container`, `UserEditAtom.encryptSessionPersistIdRef`, `CurrentUserAtom.headerToken`, encryption of persist objects and the `Pictures` stream | PPT encryption placement |
| [MS-CFB], latest revision | Compound-file containers (through [06](06-packaging.md)) |
| ECMA-376-2:2021 (Open Packaging Conventions), digital signature parts, relationship types and the Relationships Transform | OPC signatures |
| ECMA-376-1:2016, element `p:modifyVerifier`; extended property `DocSecurity` | Write protection, read-only recommended |
| [MS-PPTX], [MS-OI29500], latest revisions | PowerPoint-specific protection and signature behaviour |
| W3C XML Signature Syntax and Processing Version 1.1; Canonical XML 1.0 and 1.1; Exclusive XML Canonicalization 1.0 | Signatures |
| ETSI EN 319 132-1 (XAdES baseline profiles), latest version | Signed and unsigned properties, B-B, B-T, B-LT, B-LTA levels |
| ETSI TS 101 903 V1.4.2 (XAdES), clause 7.2.2 | The `SigningCertificate` property that PowerPoint needs (D-162) |
| RFC 9231 (Additional XML Security URIs) | Algorithm identifiers for SHA-2, RSA-PSS and ECDSA signatures |
| RFC 3161 (Time-Stamp Protocol); RFC 5652 (CMS); RFC 5280 (X.509); RFC 8017 (PKCS #1 v2.2, RSA-PSS); FIPS 186-5 (ECDSA); FIPS 180-4 (SHA-2); FIPS 197 (AES); RFC 2104 (HMAC) | Cryptographic primitives |
| [MS-OLEDS], latest revision | OLE package (`\001Ole10Native`) structure for risk flags |

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Encrypted container | A compound file holding `EncryptionInfo` and `EncryptedPackage` (OOXML) or a PPT whose persist objects are RC4-encrypted |
| Spin count | Number of hash iterations in password key derivation |
| Block key | Fixed byte string appended to the iterated hash to derive distinct keys (agile) or block number (standard, RC4) |
| Secret | A password supplied by the caller or a host secret provider; never stored in the model in readable form |
| Signature origin | The OPC part `/_xmlsignatures/origin.sigs` that signature parts hang off |
| Signed part set | The parts and relationships whose digests a signature covers |
| Label | A Microsoft Purview Information Protection sensitivity label assignment: label ID, tenant (site) ID, method, content markings, enabled and removed flags |

### 3.2 Invariants

- Passwords are held only in `SecretValue` instances (pinned buffers zeroed on dispose); the model keeps the secret only while a password is set and never exposes it.
- Decryption streams into the blob store under the blob-store memory budget; no API returns decrypted package bytes unless asked.
- Saving never re-uses a salt, IV or intermediate key from loading; every encrypted save derives fresh random values (randomness is the documented exception to determinism C8; tests inject a deterministic `IRandomSource`).
- A signature is written back only if every part it covers is written byte-identical; otherwise the save policy applies.
- Labels are data: setting or removing a label changes metadata only and never encrypts, marks or restricts content.

### 3.3 API sketch

```csharp
namespace PowerSharp.Security;

public sealed class SecuritySettings                   // Presentation.Security
{
    public EncryptionInfo? Encryption { get; }         // null when not encrypted
    public bool HasPassword { get; }
    public void SetPassword(SecretValue password, EncryptionSettings? settings = null);
    public void RemovePassword();
    public bool EncryptDocumentProperties { get; set; } // PPT RC4 only; OOXML always encrypts everything
    public WriteProtection? WriteProtection { get; }
    public void SetWriteProtection(SecretValue password, WriteProtectionSettings? settings = null);
    public void RemoveWriteProtection();
    public bool VerifyWriteProtectionPassword(SecretValue password);
    public bool ReadOnlyRecommended { get; set; }
    public bool MarkedAsFinal { get; set; }
    public SignatureCollection Signatures { get; }
    public SensitivityLabelCollection SensitivityLabels { get; }
    public bool IsIrmProtected { get; }                // only reachable through Inspect; IRM files do not load
}

public sealed record EncryptionSettings
{
    public EncryptionKind Kind { get; init; } = EncryptionKind.Agile;
    public HashAlgorithmName Hash { get; init; } = HashAlgorithmName.SHA512;   // agile
    public int KeyBits { get; init; } = 256;                                     // 128, 192, 256 (agile); 128 (standard)
    public int SpinCount { get; init; } = 100_000;                               // 10_000..10_000_000
    public int Rc4KeyBits { get; init; } = 128;                                  // PPT: 40..128, multiple of 8
}
public enum EncryptionKind { Agile, Standard, Rc4CryptoApi }

public sealed record EncryptionInfo(EncryptionKind Kind, string Cipher, int KeyBits, string Hash, int? SpinCount, bool HasIntegrity);

public sealed class SecretValue : IDisposable
{
    public static SecretValue FromChars(ReadOnlySpan<char> value);
    public void Dispose();                               // zeroes the buffer
}
public interface ISecretProvider { SecretValue? GetSecret(string reference); } // host-supplied, used by operations

public sealed record WriteProtectionSettings
{
    public HashAlgorithmName Hash { get; init; } = HashAlgorithmName.SHA512;
    public int SpinCount { get; init; } = 100_000;
}
public sealed record WriteProtection(string AlgorithmName, int SpinCount, bool IsLegacyForm);

public sealed class DigitalSignature
{
    public SignatureKind Kind { get; }                   // OpcXmlDsig, BinaryXmlDsig, BinaryCryptoApi, OdfXmlDsig, VbaProject
    public X509Certificate2 Certificate { get; }
    public DateTimeOffset? SigningTime { get; }
    public string? Comments { get; }
    public SignatureValidity Validity { get; }           // Valid, Invalid, Unverified, Unsupported
    public IReadOnlyList<SignatureProblem> Problems { get; }
    public string SignatureAlgorithm { get; }
    public string DigestAlgorithm { get; }
    public IReadOnlyList<string> CoveredParts { get; }
    public IReadOnlyList<string> UncoveredParts { get; }
    public TimestampInfo? Timestamp { get; }
    public XadesLevel? XadesLevel { get; }
}

public sealed class SignatureCollection : IReadOnlyList<DigitalSignature>
{
    public void Add(SignatureRequest request);           // applied at save, over final part bytes
    public void Remove(DigitalSignature signature);
    public void Clear();
    public IReadOnlyList<DigitalSignature> Verify(VerificationOptions? options = null);
}

public sealed record SignatureRequest(X509Certificate2 Certificate)
{
    public string? Comments { get; init; }
    public SignatureAlgorithmChoice Algorithm { get; init; } = SignatureAlgorithmChoice.Auto; // Auto: RSA PKCS#1 v1.5 or ECDSA by key; RSA-PSS only on request
    public HashAlgorithmName Hash { get; init; } = HashAlgorithmName.SHA256;               // SHA-256 or stronger only
    public XadesLevel Level { get; init; } = XadesLevel.BaselineB;
    public ITimestampClient? TimestampClient { get; init; }                                  // required for BaselineT and above
    public string? SignerRole { get; init; }
    public string? CommitmentType { get; init; }
}
public enum XadesLevel { BaselineB, BaselineT, BaselineLT, BaselineLTA }
public interface ITimestampClient { ValueTask<ReadOnlyMemory<byte>> GetTimestampTokenAsync(ReadOnlyMemory<byte> digest, HashAlgorithmName hash, CancellationToken ct); }

public sealed record VerificationOptions
{
    public X509ChainPolicy? ChainPolicy { get; init; }   // caller trust; revocation offline by default
    public DateTimeOffset? VerificationTime { get; init; }
    public bool AllowSha1 { get; init; } = true;         // verify-only; reported as weak
}

public enum SignatureSavePolicy { RemoveInvalidated, KeepInvalid, Fail }  // SaveOptions.Security.Signatures
public sealed record SecuritySaveOptions { public SignatureSavePolicy Signatures { get; init; } }  // SaveOptions.Security

public sealed class SensitivityLabel
{
    public Guid Id { get; }
    public Guid SiteId { get; }
    public bool Enabled { get; set; }
    public bool Removed { get; set; }
    public LabelAssignmentMethod Method { get; set; }
    public ContentMarkings ContentMarkings { get; set; }
    public string? Name { get; set; }                    // legacy MSIP data only
    public DateTimeOffset? SetDate { get; set; }         // legacy MSIP data only
    public Guid? ActionId { get; set; }                  // legacy MSIP data only
}
public enum LabelAssignmentMethod { Standard, Privileged }
[Flags] public enum ContentMarkings { None = 0, Header = 1, Footer = 2, Watermark = 4, Encryption = 8 }

public sealed class SensitivityLabelCollection : IReadOnlyList<SensitivityLabel>
{
    public SensitivityLabel Set(Guid id, Guid siteId, LabelAssignmentMethod method, ContentMarkings markings = ContentMarkings.None);
    public bool Remove(Guid id, LabelRemoval mode = LabelRemoval.MarkRemoved);
    public void Clear();
}
public enum LabelRemoval { MarkRemoved, Delete }

// Loading: LoadOptions.Password (SecretValue?) or LoadOptions.PasswordProvider; Presentation.Inspect reports
// encryption, IRM, signatures and labels without a password where the format allows, and CheckPassword(secret).
```

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-SEC-001 | `SecuritySettings`, `SignatureCollection` and `SensitivityLabelCollection` MUST be sealed classes reached through `Presentation.Security`, and the options records MUST validate on construction (spin count 10,000–10,000,000, key sizes, hash at least SHA-256 for new signatures). | P0 | M5 | U, A |
| IR-SEC-002 | `SecretValue` MUST hold secrets in a pinned buffer zeroed on dispose and MUST NOT override `ToString` to reveal content; no public API MUST return a stored password. | P0 | M5 | U, A |
| IR-SEC-003 | `LoadOptions` MUST accept a password or a password provider callback, and `Presentation.Inspect` MUST report encryption, IRM protection, write protection, signatures and labels without a password wherever the format stores them unencrypted. | P0 | M5 | U |
| IR-SEC-004 | Cryptographic randomness MUST come from `RandomNumberGenerator` through an internal `IRandomSource` that tests can replace with a deterministic source; the deterministic source MUST be unreachable from public API except through a test-only options member marked `[EditorBrowsable(Never)]`. | P0 | M5 | U, A |

## 4. Functional requirements

### 4.1 Detection, passwords and inspection

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-001 | Format detection MUST recognize a compound file with `EncryptionInfo` and `EncryptedPackage` streams as an encrypted OOXML package and report the inner format after decryption (or `Pptx` family when inspected without a password). | P0 | M5 | U |
| FR-SEC-002 | `EncryptionInfo` version (4, 4) with reserved value 0x40 MUST select agile encryption, versions (2, 2), (3, 2) and (4, 2) with `fCryptoAPI` and `fAES` standard encryption, and versions (3, 3) or (4, 3) extensible encryption, which MUST raise `UnsupportedFormatException` with `PS3207`. | P0 | M5 | U |
| FR-SEC-003 | The password MUST come from `LoadOptions.Password` or from `LoadOptions.PasswordProvider`, called at most `MaxPasswordAttempts` times (default 3) with the format and attempt number; no password MUST raise `EncryptedDocumentException`. | P0 | M5 | U |
| FR-SEC-004 | A wrong password MUST be detected through the verifier before any package bytes are decrypted and MUST raise `InvalidPasswordException` once attempts are exhausted. | P0 | M5 | U |
| FR-SEC-005 | Passwords MUST be used as UTF-16LE code units without normalization; `SetPassword` MUST reject passwords that are empty or longer than 255 code units with `ArgumentException`. | P0 | M5 | U |
| FR-SEC-006 | `Inspect` MUST report encryption kind, cipher, key size, hash, spin count and integrity presence without a password, and `PresentationInfo.CheckPassword` MUST verify a password through the verifier only. | P0 | M5 | U |
| FR-SEC-007 | `Inspect` MUST read document properties of PPT files whose property sets are not encrypted, and MUST report that properties are unavailable for encrypted OOXML packages. | P1 | M5 | U |
| FR-SEC-008 | A decrypted presentation MUST record its source encryption settings in `Security.Encryption`, and saving MUST re-encrypt with the same kind and parameters (fresh salts and keys) unless the caller changes them. Settings that the target format cannot hold are replaced by its defaults: a deck loaded from an RC4 CryptoAPI PPT is saved as OOXML with agile encryption, AES-256, SHA-512 and 100,000 iterations, and never without encryption. | P0 | M5 | U |
| FR-SEC-009 | Decrypted content MUST be written to temporary files only when the blob-store policy allows spilling; such files MUST be created with owner-only permissions where the platform supports them and deleted on dispose. | P0 | M5 | U |
| FR-SEC-010 | Decryption MUST report progress and honour cancellation at least once per 64 KiB segment group. | P1 | M5 | U |
| FR-SEC-011 | Encryption schemes PowerPoint does not use for presentations (binary RC4 without CryptoAPI, XOR obfuscation) MUST raise `UnsupportedFormatException` with `PS3207`. | P1 | M5 | U |

### 4.2 Agile decryption

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-020 | The agile `EncryptionInfo` XML MUST be read with hardened XML settings, mapping `keyData` (`saltSize`, `blockSize`, `keyBits`, `hashSize`, `cipherAlgorithm`, `cipherChaining`, `hashAlgorithm`, `saltValue`), `dataIntegrity` (`encryptedHmacKey`, `encryptedHmacValue`) and the password `p:encryptedKey` (`spinCount`, salt and cipher attributes, `encryptedVerifierHashInput`, `encryptedVerifierHashValue`, `encryptedKeyValue`). | P0 | M5 | U |
| FR-SEC-021 | Agile decryption MUST support `cipherAlgorithm` AES with 128-, 192- and 256-bit keys and `cipherChaining` `ChainingModeCBC` and `ChainingModeCFB`, and `hashAlgorithm` SHA1, SHA256, SHA384 and SHA512; 3DES SHOULD be supported (P2); other algorithms MUST raise `UnsupportedFormatException` with `PS3207`. | P0 | M5 | U |
| FR-SEC-022 | Inconsistent parameters (hash size not equal to the algorithm's output, salt length different from `saltSize` or outside 1–65,536 bytes, block size not matching the cipher, key bits beyond the cipher) MUST raise `CorruptDocumentException` with `PS3208`. | P0 | M5 | U, F |
| FR-SEC-023 | Keys MUST be derived as [MS-OFFCRYPTO] 2.3.4.11 specifies: H0 = H(salt ‖ password), Hn = H(iterator ‖ Hn−1) for `spinCount` iterations with a 32-bit little-endian iterator, then H(Hn ‖ blockKey), truncated to `keyBits` / 8 bytes or padded with 0x36 bytes. | P0 | M5 | U |
| FR-SEC-024 | The password MUST be verified by decrypting `encryptedVerifierHashInput` (block key 0xFEA7D2763B4B9E79) and `encryptedVerifierHashValue` (block key 0xD7AA0F6D3061344E) with the encryptor salt as IV, and comparing H(input) with the decrypted value truncated to `hashSize` in constant time. | P0 | M5 | U |
| FR-SEC-025 | The package key MUST be obtained by decrypting `encryptedKeyValue` with the key derived for block key 0x146E0BE7ABACD0D6. | P0 | M5 | U |
| FR-SEC-026 | `EncryptedPackage` MUST be decrypted as an 8-byte little-endian `StreamSize` followed by 4096-byte segments, segment i using IV = H(`keyData.saltValue` ‖ i as 32-bit little-endian) truncated to the block size, with the output truncated to `StreamSize`. | P0 | M5 | U |
| FR-SEC-027 | Data integrity MUST be verified as [MS-OFFCRYPTO] 2.3.4.14 specifies: the HMAC key and value decrypted with IVs derived from block keys 0x5FB2AD010CB9E1F6 and 0xA0677F02B22C8433, and the HMAC computed over the whole `EncryptedPackage` stream; a mismatch MUST raise `CorruptDocumentException` with `PS3202` unless `AllowIntegrityFailure` is set, which downgrades it to a warning. | P0 | M5 | U |
| FR-SEC-028 | A package without `dataIntegrity` MUST load with `PS3209` (warning). | P1 | M5 | U |
| FR-SEC-029 | Decryption MUST stream segment by segment into a blob while computing the HMAC over the whole `EncryptedPackage` stream (the 8-byte `StreamSize` header and the ciphertext, as [MS-OFFCRYPTO] 2.3.4.14 specifies and FR-SEC-027 states), and the format reader MUST NOT see any plaintext before integrity verification completes. | P0 | M5 | U, B |
| FR-SEC-030 | Certificate key encryptors (`http://schemas.microsoft.com/office/2006/keyEncryptor/certificate`) SHOULD decrypt with a caller-supplied private key; until supported, a package with only certificate encryptors MUST raise `UnsupportedFormatException` with `PS3207`. | P3 | M7 | U |
| FR-SEC-031 | Unknown key encryptors next to a password encryptor MUST be ignored on load and not re-written, reported as `PS3210` (info). | P1 | M5 | U |

### 4.3 Standard decryption

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-040 | `EncryptionHeader` (`Flags`, `SizeExtra` 0, `AlgID` AES-128, AES-192 or AES-256 or 0 meaning AES-128 with `fAES`, `AlgIDHash` SHA-1 or 0, `KeySize`, `ProviderType`, `CSPName`) and `EncryptionVerifier` (`SaltSize` 16, salt, encrypted verifier, `VerifierHashSize` 20, encrypted verifier hash of 32 bytes) MUST be parsed and validated (`PS3208`). | P0 | M5 | U |
| FR-SEC-041 | Keys MUST be derived as [MS-OFFCRYPTO] 2.3.4.7 specifies: SHA-1 iteration with 50,000 rounds, block number 0, and the X1/X2 derivation with 0x36 and 0x5C buffers, taking `KeySize` / 8 bytes. | P0 | M5 | U |
| FR-SEC-042 | The verifier MUST be checked as 2.3.4.9 specifies with AES-ECB and a constant-time comparison of SHA-1(verifier) with the first 20 bytes of the decrypted hash. | P0 | M5 | U |
| FR-SEC-043 | The package MUST be decrypted with AES-ECB over the data after the 8-byte size and truncated to `StreamSize`. | P0 | M5 | U |
| FR-SEC-044 | Loading a standard-encrypted package MUST report `PS3201` (info: legacy encryption without integrity). | P1 | M5 | U |

### 4.4 OOXML encryption on save

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-050 | Saving an OOXML presentation that has a password MUST write a compound file with the `\006DataSpaces` storage (`Version`, `DataSpaceMap`, `DataSpaceInfo/StrongEncryptionDataSpace`, `TransformInfo/StrongEncryptionTransform/\006Primary` with the strong-encryption transform identifier `{FF9A3F03-56EF-4613-BDD5-5A41C1D07246}`), `EncryptionInfo` and `EncryptedPackage`, as [MS-OFFCRYPTO] 2.3.4.1–2.3.4.4 define. | P0 | M5 | U, C |
| FR-SEC-051 | Agile encryption MUST be written with the `EncryptionSettings` values (default SHA-512, AES-256-CBC, spin count 100,000), 16-byte random salts for the key data and the password encryptor, a random package key, a random verifier input and a random HMAC key, with the XML namespaces, prefixes and attribute order Office writes. | P0 | M5 | U, C |
| FR-SEC-052 | The package MUST be encrypted in 4096-byte segments with per-segment IVs, the last segment padded to the block size, and `StreamSize` set to the plaintext length. | P0 | M5 | U |
| FR-SEC-053 | The HMAC over the written `EncryptedPackage` stream MUST be computed and stored encrypted as FR-SEC-027 describes. | P0 | M5 | U |
| FR-SEC-054 | `EncryptionKind.Standard` MUST write AES-128-ECB with SHA-1, flags `fCryptoAPI` and `fAES`, version (4, 2), the AES provider name and type, and MUST report `PS3201` (weak) at save. | P2 | M5 | U, C |
| FR-SEC-055 | Encryption MUST stream from the plaintext package blob into the compound file within the blob-store memory budget. Agile encryption MAY work on groups of up to 64 segments on up to four threads under the parallelism policy; the bytes MUST NOT depend on it. | P0 | M5 | B |
| FR-SEC-056 | All OOXML presentation formats (PPTX, PPTM, PPSX, PPSM, POTX, POTM) MUST encrypt the same way. | P0 | M5 | U |
| FR-SEC-057 | With the deterministic test random source, encrypted output MUST be byte-identical across runs. | P0 | M5 | R |
| FR-SEC-058 | After `RemovePassword`, saving MUST write a plain package. | P0 | M5 | U |
| FR-SEC-059 | Digital signatures of an encrypted presentation MUST be created and verified on the inner package, before encryption and after decryption. | P1 | M5 | U |
| FR-SEC-060 | A copy that the library writes only to read it again in the same process (merge, templates of the deck builder, deck-as-code, checks of a redaction) MUST be written without encryption and MUST NOT leave the process; such a copy of a protected presentation MUST NOT be written to a disk. The result of a merge MUST take the protection of "ours", and a deck built from a protected template that of the template. | P0 | M5 | U |

### 4.5 PPT RC4 CryptoAPI encryption

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-070 | The `CryptSession10Container` MUST be parsed as `EncryptionVersionInfo` (major 2, 3 or 4; minor 2), header flags (`fCryptoAPI` set, `fAES` clear), `EncryptionHeader` (`AlgID` RC4 or 0, `AlgIDHash` SHA-1 or 0, `KeySize` 40–128 in multiples of 8 with 0 meaning 40, `ProviderType`, `CSPName`) and `EncryptionVerifier` (16-byte salt, 16-byte encrypted verifier, 20-byte encrypted verifier hash). | P0 | M5 | U |
| FR-SEC-071 | RC4 keys MUST be derived as [MS-OFFCRYPTO] 2.3.5.2 specifies: H0 = SHA-1(salt ‖ password), not iterated, Hfinal = SHA-1(H0 ‖ block number as 32-bit little-endian), key = first `KeySize` / 8 bytes; a 40-bit key MUST be extended with zero bytes to 128 bits as the specification requires. | P0 | M5 | U |
| FR-SEC-072 | The password MUST be verified as 2.3.5.6 specifies: one RC4 stream with the block 0 key decrypting the verifier and then the verifier hash, and a constant-time comparison with SHA-1 of the verifier. | P0 | M5 | U |
| FR-SEC-073 | RC4 MUST be implemented in managed code and used only for this legacy format. | P0 | M5 | U, A |
| FR-SEC-074 | Each persist object other than the `CryptSession10Container` MUST be decrypted with a fresh RC4 key whose block number is its persist identifier, starting at its first byte, before its records are parsed; the `UserEditAtom` and `PersistDirectoryAtom` MUST be read as plaintext. | P0 | M5 | U |
| FR-SEC-075 | `Pictures` stream records MUST be decrypted with the block numbering [MS-PPT] specifies for encrypted documents, verified on PowerPoint-produced fixtures. | P0 | M5 | U |
| FR-SEC-076 | The `EncryptedSummary` stream MUST be parsed as an `EncryptedStreamDescriptor` array (offset, size, block number, name size, stream flag, name) followed by the encrypted streams, and each property-set stream MUST be decrypted with its block number and used instead of the placeholder property-set streams. | P0 | M5 | U |
| FR-SEC-077 | Saving a PPT with a password MUST encrypt every persist object except the encryption session with block number = persist identifier, write the `CryptSession10Container` as a persist object referenced by `encryptSessionPersistIdRef`, set `headerToken` 0xF3D1C4DF, encrypt the `Pictures` stream records, and use `Rc4KeyBits` (default 128) with a fresh random salt. | P0 | M5 | U, C |
| FR-SEC-078 | With `EncryptDocumentProperties` true (the default for PPT), the property sets MUST be written into `EncryptedSummary` with minimal placeholder property-set streams; with false, they MUST stay plaintext. | P1 | M5 | U |
| FR-SEC-079 | Saving a password-protected PPT MUST report `PS3201` (weak legacy encryption); Enhancement: `SaveOptions.Security.RequireStrongEncryption` MUST refuse such saves with `FeatureNotSupportedException`, and also the Standard encryption of OOXML (AES-ECB, SHA-1). | P1 | M5 | U |

### 4.6 Write protection, read-only recommended and mark as final

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-090 | The PPTX reader MUST map `p:modifyVerifier` in both forms: the ISO form (`algorithmName`, `hashValue`, `saltValue`, `spinValue`) and the legacy form (`cryptProviderType`, `cryptAlgorithmClass`, `cryptAlgorithmType`, `cryptAlgorithmSid`, `spinCount`, `saltData`, `hashData` and the `algIdExt` and provider extension attributes), keeping the original attributes for round-trip. | P0 | M5 | U, R |
| FR-SEC-091 | `VerifyWriteProtectionPassword` MUST verify the ISO form as H0 = H(salt ‖ password as UTF-16LE), Hn = H(Hn−1 ‖ iterator as 32-bit little-endian) for the spin count, comparing with `hashValue` in constant time; hash names `SHA-1`, `SHA-256`, `SHA-384` and `SHA-512` MUST be supported and others reported as `PS3211`. | P0 | M5 | U |
| FR-SEC-092 | The legacy form MUST be verified by the algorithm ECMA-376 1st edition and [MS-OFFCRYPTO] 2.4 define for it, confirmed on PowerPoint 2007 fixtures. | P1 | M5 | U |
| FR-SEC-093 | `SetWriteProtection` MUST write the ISO form with `WriteProtectionSettings` (default SHA-512, 16-byte random salt, spin count 100,000); `RemoveWriteProtection` MUST remove the element. | P0 | M5 | U, C |
| FR-SEC-094 | Write protection MUST NOT restrict PowerSharp's own editing; it is information for consumers, reported in `Security.WriteProtection` and `Inspect`. | P0 | M5 | A |
| FR-SEC-095 | PPT write-protection data MUST be read and preserved as [MS-OFFCRYPTO] binary document write protection defines it for PowerPoint, verified when the algorithm is confirmed (P1), and set when requested (P2); until confirmed it MUST be preserved only (open question 2). | P2 | M5 | U |
| FR-SEC-096 | `ReadOnlyRecommended` MUST map to bit 2 of the extended property `DocSecurity` (PPTX `docProps/app.xml`) and of `PIDSI_DOC_SECURITY` (PPT), and to `LoadReadonly` for ODF ([23](23-odp-io.md)), preserving the other bits. | P1 | M5 | U, R |
| FR-SEC-097 | `MarkedAsFinal` MUST map to the custom property `_MarkAsFinal` (boolean true) together with content status "Final"; clearing it MUST remove the property and restore the previous content status when known. | P2 | M5 | U, R |
| FR-SEC-098 | `DocSecurity` bit 1 (password protected) MUST be written when the saved package is encrypted and cleared otherwise; bits 4 and 8 MUST be preserved. | P1 | M5 | U |

### 4.7 OPC signature verification

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-110 | The reader MUST find signatures through the package relationship of type `http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin` to `/_xmlsignatures/origin.sigs` and its `.../digital-signature/signature` relationships, with content types `application/vnd.openxmlformats-package.digital-signature-origin` and `application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml`. | P0 | M5 | U |
| FR-SEC-111 | Signature parts MUST be parsed with hardened XML through `System.Security.Cryptography.Xml`, with references resolved by a custom resolver that reads package parts only (no external URIs). | P0 | M5 | U |
| FR-SEC-112 | The `idPackageObject` manifest references MUST be resolved to package parts (`?ContentType=` query honoured) and relationship parts, applying the Relationships Transform (`http://schemas.openxmlformats.org/package/2006/RelationshipTransform` with `RelationshipReference` and `RelationshipsGroupReference` selectors) followed by C14N as ECMA-376 Part 2 specifies. | P0 | M5 | U |
| FR-SEC-113 | Digest algorithms SHA-256, SHA-384 and SHA-512 MUST be supported, and SHA-1 MUST be accepted for verification only, reported as `PS3205` (weak) and failing when `AllowSha1` is false. | P0 | M5 | U |
| FR-SEC-114 | Signature algorithms RSA PKCS #1 v1.5 (SHA-1 verify-only, SHA-256, SHA-384, SHA-512), RSA-PSS and ECDSA on P-256, P-384 and P-521 MUST be verified; others MUST yield validity `Unsupported` with `PS3204`. | P0 | M5 | U |
| FR-SEC-115 | The signing certificate MUST come from `KeyInfo/X509Data`; chain building MUST use the caller's `X509ChainPolicy` (default: system trust, revocation offline) at the signing time when trusted time is available and otherwise at the verification time. | P0 | M5 | U |
| FR-SEC-116 | The Office object (`idOfficeObject`, `SignatureInfoV1`: `SetupID`, `SignatureText`, `SignatureImage`, `SignatureComments`, `WindowsVersion`, `OfficeVersion`, `ApplicationVersion`, `Monitors`, `HorizontalResolution`, `VerticalResolution`, `ColorDepth`, `SignatureProviderId`, `SignatureProviderUrl`, `SignatureProviderDetails`, `SignatureType`, `ManifestHashAlgorithm`) MUST be parsed, with `SignatureComments` exposed as `Comments`. | P0 | M5 | U |
| FR-SEC-117 | The signing time MUST come from the XAdES `SigningTime` and otherwise from the package `SignatureTime` signature property (`Format` and `Value`). | P0 | M5 | U |
| FR-SEC-118 | XAdES `QualifyingProperties` MUST be verified: `SignedProperties` referenced from `SignedInfo`, `SigningCertificate` or `SigningCertificateV2` digests matching the signing certificate (where both are present, each MUST match), and present `SignatureTimeStamp` tokens validated as RFC 3161 tokens over the signature value; the detected level (B-B, B-T, B-LT, B-LTA) MUST be reported. | P1 | M5 | U |
| FR-SEC-119 | Verification MUST report per signature: validity, problems (content changed, signature value invalid, certificate untrusted, expired or revoked when checked, weak algorithm, incomplete coverage, unsupported algorithm), algorithms, covered parts and uncovered parts. | P0 | M5 | U |
| FR-SEC-120 | Parts not covered by a signature MUST be listed, and a signature MUST be reported as covering the document only when every part except the signature parts themselves and the parts the Office signing profile excludes is covered (profile recorded in the code and verified on PowerPoint-signed fixtures). | P1 | M5 | U |
| FR-SEC-121 | Verification MUST never fetch certificates, revocation data or timestamps over the network; callers supply them through `X509ChainPolicy` (`ExtraStore`, custom trust) or embedded XAdES values. | P0 | M5 | A |

### 4.8 Signing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-140 | `Signatures.Add(SignatureRequest)` MUST queue a signature that the PPTX writer computes at save time over the final part bytes; the certificate MUST have an accessible private key, or the save MUST fail with `ArgumentException` naming the certificate. | P0 | M5 | U |
| FR-SEC-141 | New signatures MUST use SHA-256 or stronger digests; `SignatureAlgorithmChoice.Auto` MUST pick RSA PKCS #1 v1.5 with the requested hash for RSA keys (broadest compatibility), and ECDSA for P-256, P-384 and P-521 keys. RSA-PSS MUST be used only on request, also for a key restricted to it, because PowerPoint does not accept it; the API documentation MUST say so. | P0 | M5 | U |
| FR-SEC-142 | The package object MUST reference every part and relationship part the Office signing profile covers, with relationship parts signed through the Relationships Transform listing each relationship by `SourceId`, and digests of the final bytes. | P0 | M5 | U, C |
| FR-SEC-143 | The Office object MUST contain `SignatureInfoV1` with `SignatureComments`, `SignatureType` 1, `ManifestHashAlgorithm`, `ApplicationVersion` "PowerSharp <version>" and empty or omitted machine-specific fields (no operating-system or display information). | P0 | M5 | U |
| FR-SEC-144 | XAdES signed properties MUST be written: `SigningTime` from the options' `TimeProvider`, the property `SigningCertificate` with the SHA-256 certificate digest and `IssuerSerial`, and optional `SignerRoleV2` and `CommitmentTypeIndication` (with a `Description`, the identifier itself) from the request. The ETSI EN 319 132-1 baseline form (`SigningCertificateV2` instead) MUST remain a one-place switch in the code (D-162). | P0 | M5 | U |
| FR-SEC-145 | `XadesLevel.BaselineT` and above MUST obtain an RFC 3161 timestamp over the signature value through the caller's `ITimestampClient` (the library performs no network I/O), validate the token, and store it as `SignatureTimeStamp`. | P1 | M5 | U |
| FR-SEC-146 | `BaselineLT` and `BaselineLTA` MUST embed certificate and revocation values supplied by the caller and an archive timestamp. | P2 | M6 | U |
| FR-SEC-147 | Signature parts MUST be written as `/_xmlsignatures/origin.sigs` and `/_xmlsignatures/sig<n>.xml` with their relationships and content types; several signatures (co-signing) MUST be supported. | P0 | M5 | U, C |
| FR-SEC-148 | PowerPoint MUST report the content of an intact PowerSharp-signed presentation as unmodified, and of a changed one as modified, for RSA PKCS #1 v1.5 and ECDSA (TR-SEC-004). | P0 | M5 | M, C |

### 4.9 Signature lifecycle on save

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-160 | A loaded signature MUST be written back only if every part and relationship it covers is written byte-identical (verbatim copy, [21](21-pptx-io.md)); otherwise `SignatureSavePolicy` MUST apply: `RemoveInvalidated` (default) removes it and reports `PS3203`, `KeepInvalid` keeps it and reports `PS3203`, `Fail` raises `InvalidOperationException` before any output. | P0 | M5 | U |
| FR-SEC-161 | The writer MUST track which parts changed since load so the decision of FR-SEC-160 is exact and cheap (no re-serialization to compare). | P0 | M5 | U |
| FR-SEC-162 | `Signatures.Remove` and `Clear` MUST remove the signature parts, their relationships and an empty origin part on save. | P0 | M5 | U |
| FR-SEC-163 | Saving to another format MUST drop OPC signatures and report `PS3203`. | P0 | M5 | U |
| FR-SEC-164 | Queued signatures MUST be computed after all other save-time changes, and a presentation that has both a queued signature and `KeepInvalid` signatures MUST still produce valid new signatures. | P1 | M5 | U |

### 4.10 Binary-document and VBA signatures

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-170 | PPT `_xmlsignatures` storages MUST be read and verified as [MS-OFFCRYPTO] 2.5 defines for XML-DSig signatures of binary documents (streams as references). | P2 | M5 | U |
| FR-SEC-171 | PPT `_signatures` storages (CryptoAPI signatures) MUST be read and verified as [MS-OFFCRYPTO] 2.5 defines. | P2 | M5 | U |
| FR-SEC-172 | Binary signatures MUST be preserved when the PPT is saved unchanged and removed with `PS3203` otherwise. A save is unchanged when the presentation has the version that it had after the load, the format is a binary one and no option asks for other content; it writes the loaded file again byte for byte. `SignatureSavePolicy.Fail` ends every other save of a signed file before a byte is written; `KeepInvalid` has no form in a binary file and removes the signatures. | P1 | M5 | U |
| FR-SEC-173 | Signing PPT files MAY be supported. It MUST then add one XML signature for each request to `_xmlsignatures` over the streams of [MS-OFFCRYPTO] 2.5.2.4, as they are stored. XML signatures of an unchanged file stay; a CryptoAPI signature, which covers the storage of the others, is removed with `PS3203`, or the save fails under `SignatureSavePolicy.Fail`. | P3 | M7 | U |
| FR-SEC-174 | VBA project signatures MUST appear in `Signatures` with kind `VbaProject` and the validity reported by [33](33-vba.md); their preservation and removal follow that chapter. | P1 | M5 | U |

### 4.11 Sensitivity labels

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-180 | The PPTX reader MUST read the label metadata part (`/docMetadata/LabelInfo.xml`, content type `application/vnd.ms-office.classificationlabels+xml`, package relationship `http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels`) as the current Microsoft specification defines it. | P0 | M5 | U |
| FR-SEC-181 | Each `clbl:label` (namespace `http://schemas.microsoft.com/office/2020/mipLabelMetadata`) MUST map `id`, `enabled`, `method` (`Standard`, `Privileged`), `siteId`, `contentBits` and `removed` to a label; `clbl:ext` extension elements MUST be preserved. | P0 | M5 | U, R |
| FR-SEC-182 | Legacy custom properties `MSIP_Label_<id>_Enabled`, `_SetDate`, `_Method`, `_Name`, `_SiteId`, `_ActionId` and `_ContentBits` MUST be read into labels when no `LabelInfo` part exists, and merged into existing labels (name, set date, action ID) when it does; on conflict `LabelInfo` wins. | P1 | M5 | U |
| FR-SEC-183 | The writer MUST write the `LabelInfo` part whenever labels exist and remove it when none remain; legacy custom properties MUST be written only when `LabelOptions.WriteLegacyCustomProperties` is set and otherwise left as loaded. | P0 | M5 | U, C |
| FR-SEC-184 | `SensitivityLabels.Set` MUST add or update a label for (id, site) with method and content markings; `Remove` MUST either mark the label removed (`removed` = 1, the default, keeping the audit trail Office expects) or delete it; `Clear` MUST delete all. | P0 | M5 | U |
| FR-SEC-185 | Labels MUST be metadata only: setting a label with `Encryption`, `Header`, `Footer` or `Watermark` markings MUST NOT encrypt or alter slide content. | P0 | M5 | A |
| FR-SEC-186 | PPT labels MUST be read from and written to the `MSIP_Label_*` properties of the user-defined property set, and from the binary-document label stream where [MS-OFFCRYPTO] defines one (open question 4). | P1 | M5 | U |
| FR-SEC-187 | ODF labels MUST be carried as `MSIP_Label_*` user-defined metadata ([23](23-odp-io.md)). | P2 | M5 | U |
| FR-SEC-188 | Labels MUST be visible through `Inspect` without loading the presentation and without a password where the format stores them unencrypted. | P1 | M5 | U |
| FR-SEC-189 | Label identifiers MUST be validated as GUIDs; malformed values on load MUST be preserved verbatim with `PS3212` and excluded from the label list. | P1 | M5 | U |

### 4.12 IRM and unsupported protection

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-200 | A compound file whose data-space map routes content through an IRM data space (the `DRMEncryptedTransform` of [MS-OFFCRYPTO], or a `\011DRMContent` stream) MUST be detected as IRM-protected. | P0 | M5 | U |
| FR-SEC-201 | Loading an IRM-protected file MUST raise `UnsupportedFormatException` with `PS3206` and a message that the file needs a rights-management client; `Inspect` MUST report `IsIrmProtected` without throwing. | P0 | M5 | U |
| FR-SEC-202 | IRM detection MUST NOT parse or contact anything referenced by the publishing license. | P0 | M5 | A |

### 4.13 OLE package risk flags

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-210 | Every embedded OLE object MUST get `OleRiskFlags` computed statically from its storage ([15](15-media-ole-ink-zoom.md)): `Executable` (data starting with PE `MZ`, ELF, Mach-O or Java class signatures), `Script` (package file names ending in .js, .jse, .vbs, .vbe, .wsf, .wsh, .ps1, .psm1, .bat, .cmd, .hta, .scr, .com, .cpl, .msi, .msp, .jar, .reg), `Shortcut` (.lnk, .url, .scf), `Archive` (ZIP, RAR, 7z, CAB signatures), `MacroEnabledDocument` (embedded OOXML with a VBA part or a compound file with a VBA storage) and `LinkedToExternalPath` (linked objects with UNC, file or URL targets). `NotFullyChecked` MUST be set when a part of the object could not be examined (the read limit, a damaged or encrypted container, a binary PPT file, missing data), so that no flag at all never stands for an object that was not looked at. A file name ending in `.exe` is `Executable`. An embedded OOXML document is not an `Archive`. An embedded ODF document with files below `Basic/` or `Scripts/` is a `MacroEnabledDocument`. | P1 | M5 | U |
| FR-SEC-211 | For `\001Ole10Native` packages the flags MUST use the stored file name, the temporary path and the data, and MUST expose those names as untrusted data. | P1 | M5 | U |
| FR-SEC-212 | Risk flags MUST be computed lazily, read at most 64 KiB of each payload, and never execute, activate or extract objects to disk. When these bytes do not settle what the object holds, the scan reports a gap; the sanitizer reads the object as a whole. | P0 | M5 | B, A |
| FR-SEC-213 | Risk flags MUST be exposed on OLE frames, in `Security` as a summary, in `DeckView` (section 12) and to the security scanner of chapter 40. | P1 | M5 | U |

## 5. Serialization mapping

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SEC-001 | Agile `EncryptionInfo` MUST be written as `uint16` major 4, `uint16` minor 4, `uint32` reserved 0x40, then UTF-8 XML with the declaration `<?xml version="1.0" encoding="UTF-8" standalone="yes"?>` followed by CRLF, as Office writes it. | P0 | M5 | U, C |
| SR-SEC-002 | Agile XML MUST use the default namespace `http://schemas.microsoft.com/office/2006/encryption` and prefix `p` for `http://schemas.microsoft.com/office/2006/keyEncryptor/password`, with `keyData` and `p:encryptedKey` attributes in the order `spinCount` (encrypted key only), `saltSize`, `blockSize`, `keyBits`, `hashSize`, `cipherAlgorithm`, `cipherChaining`, `hashAlgorithm`, `saltValue`, then the encrypted values, all binary values base64 without line breaks. | P0 | M5 | U |
| SR-SEC-003 | Algorithm attribute values MUST be written as `AES`, `ChainingModeCBC` and `SHA1`, `SHA256`, `SHA384` or `SHA512`, and read case-sensitively with these spellings (other values: `PS3207`). | P0 | M5 | U |
| SR-SEC-004 | Standard `EncryptionInfo` MUST be laid out as version, flags, `uint32` header size, `EncryptionHeader` with a null-terminated UTF-16LE `CSPName`, then `EncryptionVerifier`. | P0 | M5 | U |
| SR-SEC-005 | Data-space streams MUST use length-prefixed UTF-16 strings padded to 4 bytes (`UNICODE-LP-P4`) with: `Version` feature `Microsoft.Container.DataSpaces` 1.0; `DataSpaceMap` with one entry mapping stream `EncryptedPackage` to `StrongEncryptionDataSpace`; `DataSpaceInfo/StrongEncryptionDataSpace` listing `StrongEncryptionTransform`; `TransformInfo/StrongEncryptionTransform/\006Primary` with transform type 1, the strong-encryption transform ID, name `Microsoft.Container.EncryptionTransform`, versions 1.0, and an empty encryption-transform information block. | P0 | M5 | U, C |
| SR-SEC-006 | The `CryptSession10Container` record (`recType` 0x2F14) MUST carry the RC4 CryptoAPI encryption header structure (version, flags, header size, header, verifier) as its body. | P0 | M5 | U |
| SR-SEC-007 | `p:modifyVerifier` MUST be written in the ISO form with `algorithmName` (`SHA-512` by default), `hashValue` and `saltValue` (base64) and `spinValue`; loaded legacy-form attributes MUST be re-emitted unchanged while the protection is unchanged. | P0 | M5 | U, R |
| SR-SEC-008 | `DocSecurity` MUST be written as an integer bit field in `docProps/app.xml` and as `VT_I4` `PIDSI_DOC_SECURITY` in PPT; `_MarkAsFinal` MUST be written as a boolean custom property. | P1 | M5 | U |
| SR-SEC-009 | Signature parts MUST be registered with a `Default` content type for the `sigs` extension (origin) and `Override` entries for signature parts, and with the origin, signature and (when written) certificate relationship types of ECMA-376 Part 2. | P0 | M5 | U, C |
| SR-SEC-010 | Written signatures MUST have the structure: `Signature` (`Id` `idPackageSignature`) with `SignedInfo` (C14N 1.0 canonicalization, signature method, references to `#idPackageObject`, `#idOfficeObject` and `#idSignedProperties`), `SignatureValue`, `KeyInfo/X509Data/X509Certificate`, `Object` `idPackageObject` (`Manifest` of part references and `SignatureProperties` with `mdssi:SignatureTime`), `Object` `idOfficeObject` (`SignatureInfoV1` in namespace `http://schemas.microsoft.com/office/2006/digsig`), and `Object` with `xd:QualifyingProperties` (namespace `http://uri.etsi.org/01903/v1.3.2#`). | P0 | M5 | U, C |
| SR-SEC-011 | Algorithm URIs MUST be the XML-DSig 1.1 and RFC 9231 identifiers for RSA PKCS #1 v1.5, RSA-PSS (MGF1) and ECDSA with SHA-256, SHA-384 and SHA-512, and the XML Encryption digest identifiers; SHA-1 identifiers MUST be accepted on read only. | P0 | M5 | U |
| SR-SEC-012 | `LabelInfo.xml` MUST be written with root `clbl:labelList` and one `clbl:label` per label with attributes `id`, `enabled`, `method`, `siteId`, `contentBits`, `removed` in that order, braced GUIDs in the letter case of the loaded file (lowercase for new labels), and preserved `clbl:ext` children. | P0 | M5 | U, C |
| SR-SEC-013 | Legacy label properties MUST be written as strings: `Enabled` `true` or `false`, `SetDate` ISO 8601 UTC, `Method` `Standard` or `Privileged`, `SiteId` and `ActionId` GUIDs without braces, `ContentBits` decimal, `Name` as given. | P1 | M5 | U |
| SR-SEC-014 | `\001Ole10Native` streams MUST be parsed (total size, label, file name, flags, temporary path, data size, data, and the optional Unicode trailer) as [MS-OLEDS] defines the OLE 1.0 native package, with bounds checks on every length. | P1 | M5 | U, F |

## 6. Behaviour and algorithms

### 6.1 Agile key derivation and package decryption

```
H(x) = hashAlgorithm(x)
h = H(encryptor.salt ‖ UTF16LE(password))
for i in 0 .. spinCount-1: h = H(LE32(i) ‖ h)
deriveKey(blockKey) = fit(H(h ‖ blockKey), encryptor.keyBits / 8, pad = 0x36)
iv0 = fit(encryptor.salt, blockSize, pad = 0x36)
verifierInput = Decrypt(deriveKey(FEA7D2763B4B9E79), iv0, encryptedVerifierHashInput)
verifierHash  = Decrypt(deriveKey(D7AA0F6D3061344E), iv0, encryptedVerifierHashValue)
require FixedTimeEquals(H(verifierInput), verifierHash[0 .. hashSize])
secretKey = Decrypt(deriveKey(146E0BE7ABACD0D6), iv0, encryptedKeyValue)[0 .. keyData.keyBits / 8]
for each 4096-byte segment i: plain_i = Decrypt(secretKey, fit(H(keyData.salt ‖ LE32(i)), blockSize), cipher_i)
hmacKey   = Decrypt(secretKey, fit(H(keyData.salt ‖ 5FB2AD010CB9E1F6), blockSize), encryptedHmacKey)[0 .. hashSize]
hmacValue = Decrypt(secretKey, fit(H(keyData.salt ‖ A0677F02B22C8433), blockSize), encryptedHmacValue)[0 .. hashSize]
require FixedTimeEquals(HMAC(hmacKey, EncryptedPackage stream), hmacValue)
```

Encryption writes the same structure with random salts, secret key, verifier input and HMAC key, encrypting the verifier hash padded to the block size.

### 6.2 RC4 CryptoAPI for PPT

```
h = SHA1(salt ‖ UTF16LE(password))   (not iterated: [MS-OFFCRYPTO] 2.3.5.2; the 50,000 rounds belong to standard encryption, FR-SEC-041)
key(block) = SHA1(h ‖ LE32(block))[0 .. keySize/8], zero-extended to 16 bytes when keySize = 40
verify: rc4 = RC4(key(0)); v = rc4(encryptedVerifier); vh = rc4(encryptedVerifierHash); require SHA1(v) = vh
persist object p at offset o: bytes = RC4(key(p.persistId)) applied from o for the object's length
```

### 6.3 Signature verification order

1. Resolve the signature part and parse it; reject duplicate `Id` values and references that do not resolve inside the same signature or the package (signature-wrapping defence).
2. Verify each `idPackageObject` manifest reference: resolve the part, apply only allowed transforms (Relationships Transform, C14N 1.0 or 1.1, exclusive C14N), compute and compare the digest. The selectors of the Relationships Transform match `Id` and `Type` without regard to ASCII case (ECMA-376 Part 2 clause 10.6).
3. Verify `SignedInfo` references to the package, Office and signed-properties objects.
4. Verify the signature value with the certificate's public key and the declared algorithm.
5. Check XAdES certificate digests and timestamps; evaluate the chain with the caller's policy.
6. Compute coverage against the package's current part list.

### 6.4 Change tracking for signatures

The writer keeps, per loaded part, a flag "unchanged since load" maintained by model change notifications ([01](01-architecture.md) section 6). A signature survives when all its covered parts are unchanged and copied verbatim; the relationship parts it covers must also be unchanged, so adding a part to a signed slide invalidates the signature.

### 6.5 Label merge

1. Read `LabelInfo` labels keyed by (id, site).
2. Read legacy `MSIP_Label_<id>_*` groups keyed by id; attach name, set date and action ID to the matching label; create labels for groups without a `LabelInfo` entry only when no `LabelInfo` part exists.
3. On save, write `LabelInfo` from the label list; update legacy groups only when enabled by `LabelOptions`.

## 7. Rendering rules

Not applicable: security features do not affect rendering. Content markings of labels are metadata and are never drawn (FR-SEC-185).

## 8. Errors, limits and security

### 8.1 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-230 | `SecurityLimits` MUST bound: spin count read 10,000,000 (above it `ResourceLimitExceededException`, protecting against key-derivation denial of service), `EncryptionInfo` size 1 MiB, salt size 65,536 bytes, signatures per package 64, references per signature 100,000, signature part size 16 MiB, certificate chain length 16, timestamp token size 64 KiB, labels per document 256. The limit of the spin count holds for the key derivation of ODF too. | P0 | M5 | U |
| FR-SEC-231 | `StreamSize` larger than the encrypted data, or encrypted data not a multiple of the block size, MUST raise `CorruptDocumentException` with `PS3208`. | P0 | M5 | U, F |
| FR-SEC-232 | All comparisons of verifiers, hashes and MACs MUST use `CryptographicOperations.FixedTimeEquals`; keys, intermediate hashes and password buffers MUST be cleared with `CryptographicOperations.ZeroMemory` after use. | P0 | M5 | U, A |
| FR-SEC-233 | Passwords, keys and decrypted bytes MUST NOT appear in exceptions, diagnostics, telemetry or `ToString` output. | P0 | M5 | U, A |
| FR-SEC-234 | Signature verification MUST reject XSLT, XPath and enveloped-signature transforms, external references, and DTDs, and MUST resolve each reference exactly once. | P0 | M5 | U, F |
| FR-SEC-235 | Under fuzzing of `EncryptionInfo`, `CryptSession10Container`, data spaces, signature XML, `LabelInfo` and OLE packages, only documented exceptions MUST occur. | P0 | M5 | F |
| FR-SEC-236 | Security operations MUST NOT perform network I/O; timestamps and revocation data come only from caller-supplied clients and stores. | P0 | M5 | A |

### 8.2 Diagnostic codes

| Code | Severity | Meaning |
|---|---|---|
| PS3201 | info | Weak legacy encryption read or written (standard encryption, RC4 CryptoAPI) |
| PS3202 | error | Encrypted package integrity check failed |
| PS3203 | warning | Signatures removed or kept invalid because signed content changed or the format changed |
| PS3204 | warning | Signature uses an unsupported algorithm |
| PS3205 | info | Signature uses SHA-1 (verify-only) |
| PS3206 | error | IRM-protected document not supported |
| PS3207 | error | Unsupported encryption scheme or algorithm |
| PS3208 | error | Invalid encryption parameters or structure |
| PS3209 | warning | Encrypted package has no integrity information |
| PS3210 | info | Unknown key encryptor ignored |
| PS3211 | warning | Write-protection hash algorithm not supported; protection preserved unverified |
| PS3212 | warning | Malformed sensitivity label preserved and ignored |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-SEC-001 | Agile key derivation with SHA-512 and 100,000 iterations MUST take under 80 ms on the reference CI machine. | P1 | M5 | B |
| NFR-SEC-002 | AES-256-CBC package decryption and encryption MUST sustain at least 300 MB/s on x64 and arm64 machines with AES instructions. | P1 | M5 | B |
| NFR-SEC-003 | Decryption MUST hold at most 2 × 4096 bytes of plaintext outside the blob store at any time. | P0 | M5 | B |
| NFR-SEC-004 | Verifying one signature over a 100-part package MUST take under 50 ms excluding chain building. | P1 | M5 | B |
| NFR-SEC-005 | All security code MUST be NativeAOT and trimming compatible, including `System.Security.Cryptography.Xml` usage (no XSLT or reflection-based transforms). | P0 | M5 | C |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-SEC-001 | Known-answer fixtures produced by PowerPoint MUST cover agile SHA-1/AES-128, SHA-256/AES-256 and SHA-512/AES-256, standard AES-128, RC4 CryptoAPI 40- and 128-bit with and without encrypted properties, write protection in both forms, and labels from Microsoft 365. | P0 | M5 | U |
| TR-SEC-002 | Interoperability MUST be checked both ways: PowerSharp decrypts PowerPoint and LibreOffice output; PowerPoint and LibreOffice open PowerSharp-encrypted output with the password. | P0 | M5 | C |
| TR-SEC-003 | Negative tests MUST cover wrong passwords, tampered ciphertext (integrity failure), truncated streams, spin-count bombs and inconsistent parameters. | P0 | M5 | U |
| TR-SEC-004 | PowerPoint MUST show PowerSharp-made signatures as valid for every algorithm except RSA-PSS, at every XAdES level that is written, and PowerSharp MUST verify PowerPoint-made signatures. | P0 | M5 | C |
| TR-SEC-005 | Signature attack tests MUST cover wrapping (moved and duplicated `Id` values), forbidden transforms, external references and modified relationship parts. | P0 | M5 | U |
| TR-SEC-006 | A secret-leak test MUST run the security suites with a recording diagnostics sink, telemetry listener and exception capture and assert that no password or key bytes appear. | P0 | M5 | U |
| TR-SEC-007 | Fuzzing MUST run nightly over the structures of FR-SEC-235 with saved regression seeds. | P0 | M5 | F |
| TR-SEC-008 | The epic MUST NOT close until all P0 and P1 rows pass, TR-SEC-001 to TR-SEC-006 are green and NFR-SEC-001 to NFR-SEC-004 hold. | P0 | M5 | M |

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `DigitalSignature`, `IDigitalSignature` | `DigitalSignature` (read-only result of loading or verification) and `SignatureRequest` (new signatures) | FR-SEC-110..121, FR-SEC-140..148 | P0 | Certificate, signing time and comments as in the inventory, plus validity problems, algorithms, coverage, timestamps and XAdES level; a certificate file and password are loaded by the caller into `X509Certificate2` |
| `DigitalSignatureCollection`, `IDigitalSignatureCollection` | `SignatureCollection` on `Presentation.Security` (`IReadOnlyList<DigitalSignature>`, `Add`, `Remove`, `Clear`, `Verify`) | FR-SEC-140, FR-SEC-160..164 | P0 | Signing is applied at save over final bytes |
| `IProtectionManager`, `ProtectionManager` | `SecuritySettings` on `Presentation.Security`: `SetPassword`/`RemovePassword` (encrypt, remove encryption), `EncryptDocumentProperties`, `Encryption` (is encrypted), `SetWriteProtection`/`RemoveWriteProtection`/`VerifyWriteProtectionPassword`, `WriteProtection` (is write protected), `ReadOnlyRecommended`; properties-only loading through `Presentation.Inspect` | FR-SEC-001..011, FR-SEC-050..059, FR-SEC-070..079, FR-SEC-090..098 | P0 | The stored encryption password is never readable (IR-SEC-002), by design |
| `InvalidPasswordException` | `InvalidPasswordException` (01 §10) | FR-SEC-004, FR-SEC-072 | P0 | Raised after password attempts are exhausted |
| `ISensitivityLabel`, `SensitivityLabel` | `SensitivityLabel` (ID, site ID, enabled, removed, method, content markings, legacy name, set date, action ID) | FR-SEC-180..189 | P0 | Metadata only; no enforcement |
| `ISensitivityLabelCollection`, `SensitivityLabelCollection` | `SensitivityLabelCollection` (`Set`, `Remove` with mark-removed or delete, `Clear`) | FR-SEC-183, FR-SEC-184 | P0 | Index-based add and remove become ID-based operations |
| `SensitivityLabelAssignmentType` | `LabelAssignmentMethod` (`Standard`, `Privileged`) | FR-SEC-181 | P0 | |
| `SensitivityLabelContentType` | `ContentMarkings` flags (`None`, `Header`, `Footer`, `Watermark`, `Encryption`) | FR-SEC-181, FR-SEC-185 | P0 | Same bit values as `contentBits` |

## 12. AI surface

Security operations handle secrets and trust, so they follow three rules: secrets are never operation parameters (operations take `secretRef` names that the host's `ISecretProvider` resolves); certificates are referenced by host-registered names (`certificateRef`); and operations that weaken protection or change trust (`removePassword`, `removeWriteProtection`, `removeSensitivityLabel`, `signPresentation`, `removeSignatures`) are marked destructive and require approval through the `IApprovalHandler` of [39](39-ai-services-mcp.md).

### 12.1 DeckView fields

| Detail level | Field | Content |
|---|---|---|
| `Outline` | `deck.security.encrypted`, `deck.security.signed`, `deck.security.labels` | booleans and label count |
| `Full` | `deck.security.encryption` | kind, cipher, key bits, hash, spin count, integrity, weak flag |
| `Full` | `deck.security.writeProtection` | present, algorithm, legacy form; `readOnlyRecommended`; `markedAsFinal` |
| `Full` | `deck.security.signatures[]` | signer subject, issuer, thumbprint, signing time, validity, problems, algorithms, XAdES level, uncovered part count, "invalidated by pending changes" flag |
| `Full` | `deck.security.labels[]` | id, siteId, method, contentMarkings, enabled, removed, name |
| `Full` | element `oleRisk` | `OleRiskFlags` of OLE frames; package file names as untrusted `name` data |

### 12.2 Operations

| Operation | Parameters | Validation and errors |
|---|---|---|
| `setPassword` | `secretRef` (string), `kind` (`agile` \| `standard` \| `rc4CryptoApi`), `hash` (`sha256` \| `sha384` \| `sha512`), `keyBits` (128 \| 192 \| 256), `spinCount` (10,000–10,000,000), `encryptDocumentProperties` (PPT only) | `PSA3201` unknown secret; `PSA3205` option not valid for the current format; `PSA3206` weak settings (standard or RC4 kinds, spin count below 100,000) unless `allowWeak` is true. The kind is `agile` when absent, and `rc4CryptoApi` for a deck from a binary PowerPoint file, which is weak and needs `allowWeak`. A deck from an OpenDocument file takes only `secretRef`; the cipher is in `odpSaveOptions` |
| `removePassword` | none | destructive; `PSA3203` approval required or denied |
| `setWriteProtection` | `secretRef`, `hash`, `spinCount`, `allowWeak` (boolean) | `PSA3201`; `PSA3206` |
| `removeWriteProtection` | none | destructive; `PSA3203` |
| `setReadOnlyRecommended`, `setMarkedAsFinal` | `value` (boolean) | none |
| `setSensitivityLabel` | `labelId` (GUID; `id` is the correlation ID of every operation), `siteId` (GUID), `method` (`standard` \| `privileged`), `contentMarkings` (array of `header`, `footer`, `watermark`, `encryption`), `enabled` (boolean, default true) | `PSA3204` malformed GUID; destructive: it always needs an approval (`PSA3203`), because whether it replaces a label of the same site is only known when it runs |
| `removeSensitivityLabel` | `labelId`, `mode` (`markRemoved` \| `delete`) | destructive; `PSA3203`; `PSA3803` when the label does not exist |
| `signPresentation` | `certificateRef`, `comments` (string, at most 1,024 characters), `xadesLevel` (`baselineB` \| `baselineT`), `algorithm` (`auto` \| `rsaPss` \| `ecdsa`) | `PSA3202` unknown certificate, no private key, or a key that does not fit `algorithm`; `PSA3207` `baselineT` without a host timestamp client; `PSA3203` |
| `removeSignatures` | `signatureIds` (array) or `all` (boolean) | destructive; `PSA3203` |
| `verifySignatures` | none | read-only; returns the `DigitalSignature` results |

### 12.3 Lint rules

| Rule | Severity | Checks | Fix |
|---|---|---|---|
| PSL3201 | warning | Encryption is weak (RC4 CryptoAPI, standard encryption, SHA-1, or spin count below 100,000) | None; the message names the settings. The host knows the name of the secret, so no operation is suggested |
| PSL3202 | warning | A signature is broken (content changed, wrong value, malformed, revoked), or pending changes will invalidate it at save. A certificate that this computer does not trust, or an expired one, is no finding: it depends on the computer, and `security.signatures[].problems` of the view has it | Re-sign with `signPresentation` after edits, or `removeSignatures` |
| PSL3203 | error | No sensitivity label although `LintOptions.Security.RequiredLabelSiteId` is set | `setSensitivityLabel` with the configured default label |
| PSL3204 | info | Labels exist only as legacy `MSIP_Label_*` properties | Saving writes `LabelInfo` automatically; no operation needed |
| PSL3205 | warning | An OLE object carries `Executable`, `Script`, `Shortcut` or `MacroEnabledDocument` flags | `deleteElement` on the object (suggested, destructive) |
| PSL3206 | info | Write protection uses SHA-1 or the legacy form | `setWriteProtection` with SHA-512 |

### 12.4 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SEC-300 | `DeckView` MUST include the security fields of section 12.1 at the stated levels; signature and label data MUST be computed without network access. | P1 | M5 | U |
| FR-SEC-301 | Every operation in section 12.2 MUST have a JSON schema, a validator and an applier, and MUST call the same code as the typed API. | P1 | M5 | U |
| FR-SEC-302 | Operations MUST accept secrets only as `secretRef` names resolved by the host's `ISecretProvider`, and certificates only as `certificateRef` names resolved by the host's certificate provider; a literal password field MUST be rejected by the schema. | P0 | M5 | U |
| FR-SEC-303 | Destructive security operations MUST be annotated destructive and MUST require approval when an `IApprovalHandler` is configured, returning `PSA3203` when approval is missing or denied. | P0 | M5 | U |
| FR-SEC-304 | Operation errors `PSA3201`–`PSA3207` MUST carry the JSON Pointer, expected and found values and a hint, without echoing secrets. | P1 | M5 | U |
| FR-SEC-305 | Lint rules PSL3201–PSL3206 MUST run in the core package with thresholds in `LintOptions.Security`, positive and negative fixtures, and the suggested operations listed. | P1 | M5 | U |
| FR-SEC-306 | Every `PS32xx`, `PSA32xx` and `PSL32xx` code MUST have a catalog entry with remediation text. | P1 | M5 | C |

## 13. Open questions

1. Which parts the Office signing profile covers for presentations (FR-SEC-120, FR-SEC-142). Proposed default: all parts except signature parts and core properties, refined from PowerPoint-signed fixtures. E32 decides. T32.05.06 records this default (the excluded parts are still listed as uncovered); it is unverified, since signing with PowerPoint needs a certificate in the certificate store of the machine.
2. The exact PowerPoint binary write-protection structure and algorithm (FR-SEC-095). Proposed default: preserve only until confirmed from [MS-OFFCRYPTO] and fixtures. E32 decides.
3. Whether PowerPoint honours `DocSecurity` bit 2 for "read-only recommended" or uses another marker (FR-SEC-096). E32 verifies with PowerPoint; API review keeps the model flag either way.
4. Whether binary PPT files carry a label stream in addition to `MSIP_Label_*` properties in the current [MS-OFFCRYPTO] revision (FR-SEC-186). E32 decides from the specification and fixtures.
5. Default `EncryptDocumentProperties` for PPT. Proposed default: true (matches PowerPoint). Owner confirms. Tracked as D-124.
6. Deterministic ECDSA (RFC 6979) for reproducible signatures, if the platform offers it. Proposed default: not required; tests verify instead of comparing bytes. API review decides.
7. Certificate-based agile encryption and PPT signing (P3). Owner decides whether they enter 1.0. Tracked as D-083.
8. Approval default for destructive security operations (threat model gap G-05). FR-SEC-303 requires approval only "when an `IApprovalHandler` is configured", so a host without a handler removes passwords, labels and signatures unapproved. Proposed: the same rule as the MCP server ([39](39-ai-services-mcp.md) §10 question 7): on network-facing hosts, deny destructive operations unless the deployer configures an approver. Owner decides. Tracked as D-140.
9. Package signature references to relationships parts (FR-SEC-234): the package layer serves relationships parts rebuilt from its model, not their original bytes, so a reference to a relationships part without the Relationships Transform can never verify, and a part the reader repaired (type case fixed under PS0634, invalid `TargetMode`, dropped relationships with bad or duplicate ids) fails its digest even under the transform. Default (T32.05.02): fail closed with `RelationshipsTransformRequired` or `DigestMismatch`. Proposed: keep the original bytes of relationships parts (or at least the original type text) available to the verifier. E06 and E32 decide.
10. Signature chain evaluation, found by T32.05.05. FR-SEC-121 says callers supply revocation data through `X509ChainPolicy`, but that class cannot accept CRLs or OCSP responses, so for a signature that carries no values of its own offline revocation uses only the operating system's cache, and most such signatures verify as Unverified under the default policy unless the caller turns revocation off (since T32.08.01 the values that a signature carries are used); a caller's online revocation is downgraded to offline without a diagnostic, and Windows may still refresh its root store from the network under system trust. FR-SEC-115 is read as evaluating at the earliest trusted time-stamp (the authority's own chain at verification time) and reads the certificate from KeyInfo only, so a certificate in a separate ECMA-376 certificate part is reported missing. Relationships parts never appear among uncovered parts (FR-SEC-120).
11. Sensitivity labels, found by T32.10.01. Validated as GUIDs is read as also refusing the nil GUID for id and site, so the reader of T32.10.02 should treat one as malformed (PS3212). The spec does not say what Set does to Enabled and Removed on an existing label; it leaves the label enabled and not removed. Remove takes no site and so affects every label with the id. The model refuses contentBits above 8, so T32.10.02 must decide how other bits round-trip. LabelOptions.WriteLegacyCustomProperties (FR-SEC-183) is not in the API sketch. The 256-label limit is an internal constant until SecurityLimits exists.
12. Write protection, found by T32.04.01, T32.04.04 and T32.04.05. No PowerPoint 365 fixture exists, so SHA-512 verification rests on vectors computed independently. The backlog says spinCount for the ISO form where FR-SEC-090 says spinValue; the spec is followed, and an absent spinValue counts as zero iterations. Legacy algorithm names come from the CryptoAPI ids, which the spec does not list. Nothing is wired yet: the presentation part still keeps p:modifyVerifier as XML, SecuritySettings lacks WriteProtection, ReadOnlyRecommended and MarkedAsFinal, and the property writers do not call ForSave. Spec 21 lists a read-only-recommended p:presentationPr extension that FR-SEC-096 does not map. The PPT record has no RecordType entry, and with no document-container writer its preservation is tested on the container bytes only.
13. LabelInfo part, found by T32.10.02. No Microsoft 365 fixture exists, so byte-identical round trip of real files is unshown. The spec does not say which label attributes are required; id, siteId, enabled and method are, contentBits and removed default to 0 and false. A part holding only malformed or unknown content is kept to honour preservation, although FR-SEC-183 removes the part when no labels remain. A clbl:ext with foreign content raises PS2110 unless its namespace is ignorable. No loader or package writer calls the wiring yet, and SecurityInspector still reports labels from the relationship type alone.
14. Legacy label properties, found by T32.10.03. LabelOptions has no entry point, since SaveOptions has no security member, and is missing from the API sketch. Section 6.5 leaves open what missing _Enabled, _Method and _ContentBits mean (not enabled, Standard and none are used), what a group with a malformed value or an unmatched site does (it stays unmapped with PS3212 or attaches to nothing), and whether writing removes the properties of removed labels (it does). The load must run the mapper before the source tracker registers labels.
15. Legacy write protection, found by T32.04.02. MS-OI29500 writes H(password, salt), which is ambiguous; the salt is put first, as it says Word does, but no PowerPoint 2007 file confirms it, and the ECMA-376 first edition text was not available.
16. Setting write protection, found by T32.04.03. The spec gives no spin-count range, so WriteProtectionSettings accepts 1 to 10,000,000. SecuritySettings has no scope, so setting and verifying use server limits and no diagnostics sink. No test shows PowerPoint accepting the password, PPT presentations neither refuse nor write protection (T32.04.05), and the setWriteProtection operations, the deck.security.writeProtection field and PSL3206 do not exist yet.
17. PPT and ODF labels, found by T32.10.04. For question 4, the known [MS-OFFCRYPTO] text defines no label stream for binary documents, so only the user-defined properties are used; the current revision is unchecked. FR-SEC-183 writes legacy properties only on request, but PPT and ODF have no other carrier, so saving there ignores LabelOptions, and a removed label leaves no trace. PS3212 names the OOXML part for PPT and ODF input too. Flat ODP files are not inspected, and no PPT or ODF load or save path calls the mapper yet.
18. Encryption fixtures, found by T32.01.09 and T32.02.06. PowerPoint 16.0 build 20625 writes agile SHA-512/AES-256 whatever options are set and refuses the AES providers of SetPasswordEncryptionOptions; for PPT it always writes 128-bit RC4 with plain properties. Files of older versions are asked for in S32.18. The chapter does not say which compound-file version holds an encrypted package (PowerPoint writes 4, PowerSharp 3, and PowerPoint opens both) or that PowerPoint writes session version 4.2, where PowerSharp writes 3.2. The interop tests run only with the category ReferenceRunner and the variable POWERSHARP_POWERPOINT_WRAPPER.
19. Binary signatures, found by T32.09.01 and T32.09.02. No signed PPT fixture exists. [MS-OFFCRYPTO] 2.5 does not give the form of a manifest reference URI for a stream: it is read as the slash-separated storage and stream names, percent-decoded, and a reference with a transform is unsupported. In 2.5.1.5 the string order that skips nonprintable characters is taken as ordinal order of the names without control characters, and the time stamp is hashed as a FILETIME (low half first). MD5 is mandatory for CryptoAPI signatures: they report the problem WeakAlgorithm and fail when AllowSha1 is false. The intermediate certificate store of the structure ([MS-OSHARED] 2.3.9.1) is not read. No loader passes a PPT file to these readers yet.
20. Signature requests, found by T32.06.01. The requests are checked and staged at save, and T32.06.02 to T32.06.05 compute them for the ZIP formats of the PPTX family; flat OPC and every writer that does not declare that it signs (PPT, ODP) refuse a queued request before any output.
21. VBA signatures, found by T32.09.04. The signature list takes results of the VBA half, but T33.07.02 does not verify signatures yet, so no VBA signature appears.
22. New signatures, found by T32.06.02 to T32.06.05. What PowerPoint reports for them is in question 23; no PowerPoint-signed package exists to compare the references with. FR-SEC-143 conflicts with [MS-OFFCRYPTO] 2.5.2.5, whose schema requires positive Monitors, HorizontalResolution, VerticalResolution and ColorDepth: they are omitted as FR-SEC-143 allows, so SignatureInfoV1 is not schema-valid. [MS-OFFCRYPTO] 2.5.2.6 asks for SigningCertificate and SignaturePolicyIdentifier: the first is written although ETSI EN 319 132-1 does not allow it in a baseline signature (question 23), and no policy is claimed. EN 319 132-1 clause 6.3 requires a DataObjectFormat for each signed object, which FR-SEC-144 and SR-SEC-010 do not mention; it is written with the MIME type text/xml, and the two references have an Id for it. P-521 keys sign as well, since the verifier accepts them. Line ends in comments and roles are written as LF, because System.Security.Cryptography.Xml rejects a correct signature over a CR. All four levels are written for OOXML packages (FR-SEC-146); see question 24 for the two highest. The schema test needs the ETSI and W3C schemas (D-087) in the folder that POWERSHARP_XADES_SCHEMAS names.
23. Signature interoperability and save, found by T32.06.06, T32.06.07 and T32.07. Measured in PowerPoint 16.0 build 20625 (Office Home & Business 2019) through its object model, with certificates made in memory and not trusted (certificate result 7, untrusted): with SigningCertificateV2 alone PowerPoint reports an intact deck as modified (FR-SEC-148). With the XAdES SigningCertificate element, beside it or instead of it, intact decks are reported as unmodified and tampered decks as modified. With SigningCertificate alone, as written now, this holds for RSA PKCS #1 with SHA-256, SHA-384 and SHA-512 and ECDSA on P-256, P-384 and P-521 at B-B and B-T (P-521 at B-B only), two signers added in one save or in two, and a deck signed, edited, saved and signed again. A CommitmentTypeIndication whose CommitmentTypeId has no Description is reported as modified, with or without DataObjectFormat and CommitmentTypeQualifiers; with a Description of any text tried it is accepted. SignatureInfoV1 display elements and SignaturePolicyIdentifier make no difference. RSA-PSS signatures show an unknown signer and modified content. The XAdES schema of EN 319 132-1 allows both certificate properties, but its baseline signatures forbid SigningCertificate (clause 6.3), so PowerSharp-made signatures are not baseline signatures, although they are reported as level B-B or B-T. PowerSharp accepts both properties when both name the signing certificate. Tracked as D-162. Signing in PowerPoint, and so verification of PowerPoint-made signatures (TR-SEC-004), needs a certificate in the user's store and was not done. No diagnostic of this chapter fits an explicit RSA-PSS request (PS3204 is for algorithms PowerSharp cannot verify), so it is documented on the API only; the agent operation signPresentation still offers rsaPss. Time-stamps: the token must be a DER token whose imprint and hash are those requested, carry its certificate, verify, and have a time inside the validity of the signing certificate; the chain of the authority is not evaluated at signing. Save: flat XML counts as another format; a signature that names no part counts as invalidated; Fail does not apply to a format change.
19. [MS-OFFCRYPTO] 2.3.4.10 does not say which RSA padding certificate key encryptors use; PKCS#1 v1.5 is provisional. In the OLE 1.0 `Package` stream the marker `02 00` and the bytes `00 00 03 00` have no known meaning. Windows ends certificate chains at 13, below the limit of 16. The permissive preset allows a spin count above the maximum for writing.
24. Long-term validation, found by T32.08.01 and T32.08.02. `SignatureRequest.ValidationData` supplies certificates, CRLs and OCSP responses; a save at B-LT fails unless they show that the signing certificate and the time-stamping authority were not revoked. Values in a signature are unsigned, so each counts only when the issuer of the certificate, or a responder that this issuer certified, signed it. CRLs with an issuing distribution point, delta CRLs, critical extensions, and values signed with SHA-1 or RSA-PSS leave the status unknown, never good. ODF signatures stop at B-T: an archive time-stamp of a signature over external files (ETSI EN 319 132-1 clause 5.5.2.3) reads as not supported.
25. `EncryptionKind` has no member for ODF, and an encrypted ODP is reported as `Agile`. Proposed default: add `Odf`, which can be chosen for ODF only. Tracked as D-175.
