# E32 — Security: encryption, protection, signatures, labels

- Status: todo
- Milestones: M5, M6, M7
- Priority: P0
- Spec: [32-security.md](../spec/32-security.md)
- Depends on: E06, E07, E15, E21, E33, E38, E39
- Goal: Encrypted, write-protected, signed and labelled presentations load, verify and save with current cryptography (agile SHA-512/AES-256, SHA-256+ signatures, XAdES), legacy schemes are read safely, secrets never leak, and agents can manage protection only through approved, secret-free operations.

## Scope

OOXML agile and standard encryption, PPT RC4 CryptoAPI encryption, encrypted-document detection, secrets and inspection, write protection, read-only recommended and mark as final, OPC signature verification and signing with XAdES and timestamps, signature lifecycle on save, binary and VBA signature surfacing, sensitivity labels, IRM detection, OLE package risk flags, limits and hardening, the security agent surface, interop and performance tests, documentation. ODF encryption is E23 (using the secret handling of S32.03); VBA signature internals are E33; PDF security is E27; scanning and sanitization are E40.

## Exit criteria

1. Every P0 and P1 requirement of chapter 32 is implemented and tested (TR-SEC-008).
2. PowerPoint and LibreOffice open PowerSharp-encrypted files; PowerSharp opens their encrypted files; PowerPoint shows PowerSharp signatures as valid.
3. Signature attack, negative, secret-leak and fuzz suites are green.
4. Security operations, `DeckView` fields and PSL3201–PSL3206 ship with schemas and catalog entries.

## Stories

### S32.01 — OOXML encryption (agile, standard)

- Status: todo
- Milestone: M5
- Priority: P0
- Depends on: S32.03, S06.04, S01.07
- Spec: FR-SEC-002, FR-SEC-010, FR-SEC-020..031, FR-SEC-040..044, FR-SEC-050..058, FR-SEC-060, SR-SEC-001..005, NFR-SEC-001..003
- Story: As a compliance engineer, I want password-protected PPTX files decrypted and produced with agile SHA-512/AES-256 encryption and integrity checks, so that protected decks can be processed and created without Office.
- Acceptance criteria:
  1. PowerPoint-encrypted fixtures of the variant that current PowerPoint writes open with the right password and fail with `InvalidPasswordException` otherwise; the older variants follow in S32.18.
  2. Tampered ciphertext fails the integrity check.
  3. PowerSharp-encrypted output opens in PowerPoint and LibreOffice; decryption streams within the memory bound.

#### T32.01.01 — EncryptionInfo parsing

- Status: done
- Estimate: M
- Depends on: T32.03.02
- Spec: FR-SEC-002, FR-SEC-020, FR-SEC-022, FR-SEC-040, SR-SEC-003, SR-SEC-004
- Files: src/PowerSharp/Security/Encryption/EncryptionInfoReader.cs, src/PowerSharp/Security/Encryption/AgileEncryptionInfo.cs, src/PowerSharp/Security/Encryption/StandardEncryptionInfo.cs
- Done when: Version and flags select agile, standard or extensible (rejected with `PS3207`); agile XML parses with hardened settings into typed descriptors; standard headers and verifiers parse; inconsistent parameters raise `CorruptDocumentException` with `PS3208`.
- Tests: tests/PowerSharp.Tests/Security/Encryption/EncryptionInfoReaderTests.cs covers each version, every attribute, a DTD-bearing XML (rejected) and six inconsistent-parameter cases.

#### T32.01.02 — Agile key derivation and verifier

- Status: done
- Estimate: M
- Depends on: T32.01.01
- Spec: FR-SEC-023, FR-SEC-024, FR-SEC-025
- Files: src/PowerSharp/Security/Encryption/AgileKeyDerivation.cs
- Done when: Keys derive as spec §6.1 with the iterator prepended, truncation and 0x36 padding; the verifier compares in constant time; the package key decrypts from `encryptedKeyValue`; intermediate buffers are zeroed.
- Tests: tests/PowerSharp.Tests/Security/Encryption/AgileKeyDerivationTests.cs checks derived keys against values computed from PowerPoint fixtures for SHA-1, SHA-256 and SHA-512 and a wrong-password case.

#### T32.01.03 — Standard key derivation and verifier

- Status: done
- Estimate: S
- Depends on: T32.01.01
- Spec: FR-SEC-041, FR-SEC-042, FR-SEC-044
- Files: src/PowerSharp/Security/Encryption/StandardKeyDerivation.cs
- Done when: SHA-1 50,000-round derivation with the X1/X2 construction and AES-ECB verification work, reporting `PS3201` on load.
- Tests: tests/PowerSharp.Tests/Security/Encryption/StandardKeyDerivationTests.cs uses a PowerPoint 2007 fixture.

#### T32.01.04 — Streaming package decryption

- Status: done
- Estimate: M
- Depends on: T32.01.02, T32.01.03
- Spec: FR-SEC-026, FR-SEC-029, FR-SEC-043, FR-SEC-010, NFR-SEC-003
- Files: src/PowerSharp/Security/Encryption/EncryptedPackageReader.cs
- Done when: `EncryptedPackage` decrypts segment by segment (agile per-segment IVs, standard ECB) into a blob within the plaintext buffer bound, truncated to `StreamSize`, with progress and cancellation; the reader sees plaintext only after integrity verification.
- Tests: tests/PowerSharp.Tests/Security/Encryption/EncryptedPackageReaderTests.cs decrypts a 200 MB fixture with peak managed memory under 16 MB and cancels mid-stream.

#### T32.01.05 — Data integrity

- Status: done
- Estimate: S
- Depends on: T32.01.04
- Spec: FR-SEC-027, FR-SEC-028
- Files: src/PowerSharp/Security/Encryption/DataIntegrityVerifier.cs
- Done when: The HMAC key and value decrypt with their block-key IVs, the HMAC over the stream is computed incrementally and compared in constant time; mismatch raises `PS3202` unless `AllowIntegrityFailure`; absent integrity loads with `PS3209`.
- Tests: tests/PowerSharp.Tests/Security/Encryption/DataIntegrityVerifierTests.cs flips one ciphertext bit and one HMAC bit and removes `dataIntegrity`.

#### T32.01.06 — Algorithm support matrix

- Status: done
- Estimate: S
- Depends on: T32.01.04
- Spec: FR-SEC-021, FR-SEC-031
- Files: src/PowerSharp/Security/Encryption/AgileCipherFactory.cs
- Done when: AES 128/192/256 with CBC and CFB chaining and SHA-1/256/384/512 work; 3DES CBC is supported; other algorithms raise `PS3207`; unknown key encryptors are ignored with `PS3210`.
- Tests: tests/PowerSharp.Tests/Security/Encryption/AgileCipherFactoryTests.cs round-trips every supported combination and rejects RC2 and DES.

#### T32.01.07 — Agile encryption writer

- Status: done
- Estimate: L
- Depends on: T32.01.05, T32.03.06
- Spec: FR-SEC-050, FR-SEC-051, FR-SEC-052, FR-SEC-053, FR-SEC-055, FR-SEC-056, FR-SEC-057, FR-SEC-058, FR-SEC-060, SR-SEC-001, SR-SEC-002, SR-SEC-005
- Files: src/PowerSharp/Security/Encryption/AgileEncryptor.cs, src/PowerSharp/Security/Encryption/DataSpacesWriter.cs, src/PowerSharp/Security/Encryption/EncryptedContainerWriter.cs
- Done when: Saving with a password writes the data spaces, agile `EncryptionInfo` (Office's XML layout) and `EncryptedPackage` with HMAC, streaming from the plaintext blob, for every OOXML presentation format; removing the password writes a plain package; the test random source gives byte-identical output.
- Tests: tests/PowerSharp.Tests/Security/Encryption/AgileEncryptorTests.cs round-trips through the reader, asserts determinism with the test source, and compares the data-space streams byte for byte with streams built from the [MS-OFFCRYPTO] structures; the comparison with a PowerPoint-written file is T32.01.09.

#### T32.01.08 — Standard encryption writer

- Status: done
- Estimate: S
- Depends on: T32.01.07
- Spec: FR-SEC-054
- Files: src/PowerSharp/Security/Encryption/StandardEncryptor.cs
- Done when: `EncryptionKind.Standard` writes AES-128-ECB with SHA-1 and the AES provider header, reporting `PS3201`.
- Tests: tests/PowerSharp.Tests/Security/Encryption/StandardEncryptorTests.cs round-trips through the reader; the interop job opens the output in PowerPoint.

#### T32.01.09 — PowerPoint fixtures for OOXML encryption

- Status: done
- Estimate: S
- Depends on: T32.01.07
- Spec: FR-SEC-050, FR-SEC-055, SR-SEC-002
- Files: corpus/security/ooxml-agile/manifest.json, tests/PowerSharp.Tests/Security/Encryption/AgileFixtureTests.cs, tests/PowerSharp.Tests/Security/Interop/AgileEncryptionInteropTests.cs
- Done when: Encrypted PPTX files saved by current PowerPoint (agile SHA-512/AES-256; a file with SHA-1/AES-128 needs an older PowerPoint, T32.18.01) are in the corpus with their passwords; the data-space streams PowerSharp writes match theirs byte for byte, and PowerSharp-encrypted output opens in PowerPoint in the interop job.
- Tests: AgileFixtureTests.cs and the interop job.


### S32.02 — PPT RC4 CryptoAPI encryption

- Status: todo
- Milestone: M5
- Priority: P0
- Depends on: S32.03, T22.02.05
- Spec: FR-SEC-007, FR-SEC-070..079, SR-SEC-006
- Story: As a server developer, I want password-protected PPT files opened and written, so that legacy protected decks convert like any other file.
- Acceptance criteria:
  1. PowerPoint-encrypted fixtures (128-bit) open with the password; PowerPoint 2003 files with other key sizes and encrypted properties follow in S32.18.
  2. PowerSharp-encrypted PPT opens in PowerPoint with the password.

#### T32.02.01 — CryptSession10Container parsing

- Status: done
- Estimate: S
- Depends on: T22.02.05
- Spec: FR-SEC-070, SR-SEC-006
- Files: src/PowerSharp/Security/Rc4/CryptSessionReader.cs
- Done when: The container body parses into version, flags, header and verifier with validation (`PS3208`) and key-size defaults.
- Tests: tests/PowerSharp.Tests/Security/Rc4/CryptSessionReaderTests.cs covers 40-bit (`KeySize` 0) and 128-bit sessions and a malformed header.

#### T32.02.02 — RC4, key derivation and verifier

- Status: done
- Estimate: S
- Depends on: T32.02.01
- Spec: FR-SEC-071, FR-SEC-072, FR-SEC-073
- Files: src/PowerSharp/Security/Ciphers/Rc4.cs, src/PowerSharp/Security/Rc4/Rc4CryptoApiKeys.cs
- Done when: A managed RC4 passes the RFC 6229 test vectors; keys derive per block with 40-bit zero extension; the verifier checks in constant time.
- Tests: tests/PowerSharp.Tests/Security/Ciphers/Rc4Tests.cs runs RFC 6229 vectors; Rc4CryptoApiKeysTests.cs uses PowerPoint fixtures.

#### T32.02.03 — Persist-object and picture decryption

- Status: done
- Estimate: M
- Depends on: T32.02.02
- Spec: FR-SEC-074, FR-SEC-075
- Files: src/PowerSharp/Security/Rc4/PptPersistDecryptor.cs
- Done when: `IPptPersistDecryptor` decrypts each persist object with block number = persist ID from its first byte, keeps the user edit and directory plaintext, and decrypts `Pictures` records with the [MS-PPT] block numbering.
- Tests: tests/PowerSharp.Tests/Security/Rc4/PptPersistDecryptorTests.cs loads encrypted fixtures to models equal to their unencrypted twins.

#### T32.02.04 — PPT encryption on save

- Status: done
- Estimate: M
- Depends on: T32.02.03, T22.18.02
- Spec: FR-SEC-077, FR-SEC-079
- Files: src/PowerSharp/Security/Rc4/PptPersistEncryptor.cs
- Done when: Saving with a password encrypts persist objects and pictures, adds the session persist object and `encryptSessionPersistIdRef`, sets the encrypted header token, uses `Rc4KeyBits` with a fresh salt, reports `PS3201`, and honours `RequireStrongEncryption`.
- Tests: tests/PowerSharp.Tests/Security/Rc4/PptPersistEncryptorTests.cs round-trips through the decryptor and checks `RequireStrongEncryption` refusal.

#### T32.02.05 — Encrypted summary information

- Status: done
- Estimate: S
- Depends on: T32.02.03, T22.03.05
- Spec: FR-SEC-076, FR-SEC-078, FR-SEC-007
- Files: src/PowerSharp/Security/Rc4/EncryptedSummaryStream.cs
- Done when: `EncryptedSummary` descriptors and streams decrypt into the property-set reader; writing follows `EncryptDocumentProperties` with placeholder property-set streams; `Inspect` reads plaintext properties when not encrypted.
- Tests: tests/PowerSharp.Tests/Security/Rc4/EncryptedSummaryStreamTests.cs covers both settings and `Inspect` without a password.

#### T32.02.06 — PowerPoint fixtures and interop

- Status: done
- Estimate: S
- Depends on: T32.02.04, T32.02.05
- Spec: FR-SEC-077, FR-SEC-078
- Files: corpus/security/ppt-rc4/manifest.json, tests/PowerSharp.Tests/Security/Rc4/PptRc4FixtureTests.cs, tests/PowerSharp.Tests/Security/Interop/PptEncryptionInteropTests.cs
- Done when: Fixtures from current PowerPoint cover what it writes (128-bit keys, plain properties; the other key sizes and encrypted properties need PowerPoint 2003, T32.18.02), and PowerSharp-encrypted PPT of every key size opens in PowerPoint in the interop job.
- Tests: The interop job and fixture tests.

#### T32.02.07 — RequireStrongEncryption as a save option

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T32.02.04
- Spec: FR-SEC-079
- Files: src/PowerSharp/SaveOptions.cs, src/PowerSharp/Formats/Ppt/Writer/PptEncryptionStage.cs
- Done when: `SaveOptions.Security.RequireStrongEncryption` exists and refuses to save a PPT with a password with `FeatureNotSupportedException`; today only the encryptor has the parameter and nothing sets it.
- Tests: tests/PowerSharp.Tests/Formats/Ppt/Writer/PptEncryptionStageTests.cs saves with the option on and off.

### S32.03 — Encrypted-document detection, secrets and inspection

- Status: todo
- Milestone: M5
- Priority: P0
- Depends on: S06.04, S06.06, S01.08
- Spec: IR-SEC-001..004, FR-SEC-001, FR-SEC-003..009, FR-SEC-011, FR-SEC-057
- Story: As an API consumer, I want one safe way to supply passwords, inspect protection and set encryption, so that secrets never leak and every format behaves the same.
- Acceptance criteria:
  1. `Inspect` reports encryption details for OOXML, PPT and ODF without a password.
  2. No password text survives in memory dumps of `SecretValue` after dispose (test with a pinned buffer probe).

#### T32.03.01 — SecretValue and secret providers

- Status: done
- Estimate: S
- Depends on: none
- Spec: IR-SEC-002, FR-SEC-005
- Files: src/PowerSharp/Security/SecretValue.cs, src/PowerSharp/Security/ISecretProvider.cs
- Done when: `SecretValue` stores characters in a pinned array zeroed on dispose, exposes them only internally as spans, rejects empty and over-long passwords for `SetPassword`, and never prints content.
- Tests: tests/PowerSharp.Tests/Security/SecretValueTests.cs asserts zeroing after dispose, `ToString` redaction and length validation.

#### T32.03.02 — Encrypted-container detection

- Status: done
- Estimate: S
- Depends on: T32.03.01
- Spec: FR-SEC-001, FR-SEC-011
- Files: src/PowerSharp/Security/EncryptedContainerDetector.cs
- Done when: Detection recognizes encrypted OOXML containers, encrypted PPT (via E22) and encrypted ODF (via E23) and routes them; unsupported schemes raise `PS3207`.
- Tests: tests/PowerSharp.Tests/Security/EncryptedContainerDetectorTests.cs uses one fixture per scheme.

#### T32.03.03 — Password sources and attempts

- Status: done
- Estimate: S
- Depends on: T32.03.02
- Spec: FR-SEC-003, FR-SEC-004, IR-SEC-003
- Files: src/PowerSharp/Security/PasswordResolution.cs, src/PowerSharp/LoadOptions.cs
- Done when: `LoadOptions.Password` and `PasswordProvider` work with the attempt limit; missing passwords raise `EncryptedDocumentException`; wrong ones `InvalidPasswordException` after attempts.
- Tests: tests/PowerSharp.Tests/Security/PasswordResolutionTests.cs covers provider retries, cancellation by returning null, and exhaustion.

#### T32.03.04 — Inspect and password checks

- Status: done
- Estimate: S
- Depends on: T32.03.03
- Spec: FR-SEC-006, FR-SEC-007
- Files: src/PowerSharp/Security/SecurityInspector.cs, src/PowerSharp/PresentationInfo.cs
- Done when: `Inspect` reports encryption details, write protection, signatures, labels and IRM where readable; `CheckPassword` verifies through the verifier only.
- Tests: tests/PowerSharp.Tests/Security/SecurityInspectorTests.cs asserts no package decryption occurs during `CheckPassword` (blob counters).

#### T32.03.05 — SecuritySettings and encryption settings

- Status: done
- Estimate: M
- Depends on: T32.03.01
- Spec: IR-SEC-001, FR-SEC-008
- Files: src/PowerSharp/Security/SecuritySettings.cs, src/PowerSharp/Security/EncryptionSettings.cs
- Done when: `Presentation.Security` exposes the API of spec §3.3 with validated settings; loaded encryption settings are recorded and reused on save with fresh randomness.
- Tests: tests/PowerSharp.Tests/Security/SecuritySettingsTests.cs covers validation ranges and setting reuse.

#### T32.03.06 — Random source and temporary-file hygiene

- Status: done
- Estimate: S
- Depends on: T32.03.05, T01.07.02
- Spec: IR-SEC-004, FR-SEC-009, FR-SEC-057
- Files: src/PowerSharp/Security/RandomSource.cs, src/PowerSharp.Primitives/Blobs/SecureTempFile.cs
- Done when: All security randomness goes through `IRandomSource` (system by default, deterministic test source hidden from normal API); decrypted spill files are owner-only and deleted on dispose.
- Tests: tests/PowerSharp.Tests/Security/RandomSourceTests.cs asserts determinism with the test source; SecureTempFileTests.cs checks Unix permissions and deletion.

### S32.04 — Write protection, read-only recommended and mark as final

- Status: todo
- Milestone: M5
- Priority: P0
- Depends on: S32.03, S21.04, S07.05
- Spec: FR-SEC-090..098, SR-SEC-007, SR-SEC-008
- Story: As a document-generation developer, I want to set and check "password to modify", read-only recommendations and final marks, so that generated decks carry the protections PowerPoint users expect.
- Acceptance criteria:
  1. PowerPoint accepts PowerSharp write-protection passwords and PowerSharp verifies PowerPoint's.
  2. Read-only recommended and mark-as-final round-trip and show in PowerPoint.

#### T32.04.01 — modifyVerifier reading and ISO verification

- Status: done
- Estimate: S
- Depends on: T32.03.05
- Spec: FR-SEC-090, FR-SEC-091, SR-SEC-007
- Files: src/PowerSharp/Security/Protection/ModifyVerifier.cs
- Done when: Both attribute forms are read and preserved; the ISO form verifies with the appended iterator and constant-time comparison; unsupported hash names report `PS3211`.
- Tests: tests/PowerSharp.Tests/Security/Protection/ModifyVerifierTests.cs uses PowerPoint 365 fixtures with SHA-512.

#### T32.04.02 — Legacy modifyVerifier verification

- Status: todo
- Estimate: S
- Depends on: T32.04.01
- Spec: FR-SEC-092
- Files: src/PowerSharp/Security/Protection/LegacyModifyVerifier.cs
- Done when: The legacy form verifies with the algorithm from ECMA-376 1st edition and [MS-OFFCRYPTO], confirmed on PowerPoint 2007 fixtures.
- Tests: tests/PowerSharp.Tests/Security/Protection/LegacyModifyVerifierTests.cs on three PowerPoint 2007 files.

#### T32.04.03 — Setting and removing write protection

- Status: done
- Estimate: S
- Depends on: T32.04.01, T32.03.06
- Spec: FR-SEC-093, FR-SEC-094
- Files: src/PowerSharp/Security/Protection/WriteProtectionWriter.cs
- Done when: `SetWriteProtection` writes the ISO form with SHA-512, a random salt and spin count 100,000; removal deletes the element; PowerSharp's own editing is never restricted.
- Tests: tests/PowerSharp.Tests/Security/Protection/WriteProtectionWriterTests.cs round-trips set, verify and remove; the interop job opens output in PowerPoint and accepts the password.

#### T32.04.04 — DocSecurity, read-only recommended and mark as final

- Status: done
- Estimate: S
- Depends on: T32.03.05
- Spec: FR-SEC-096, FR-SEC-097, FR-SEC-098, SR-SEC-008
- Files: src/PowerSharp/Security/Protection/DocSecurityMapper.cs
- Done when: `ReadOnlyRecommended`, the password-protected bit and preserved bits map through `DocSecurity` for PPTX and PPT; mark as final maps to `_MarkAsFinal` and content status.
- Tests: tests/PowerSharp.Tests/Security/Protection/DocSecurityMapperTests.cs covers each bit and the final-mark round-trip.

#### T32.04.05 — PPT write-protection preservation

- Status: done
- Estimate: S
- Depends on: T22.03.05
- Spec: FR-SEC-095
- Files: src/PowerSharp/Security/Protection/PptWriteProtection.cs
- Done when: PPT write-protection data is read and preserved; verification and setting are enabled once the structure is confirmed (open question 2), with fixtures recorded.
- Tests: tests/PowerSharp.Tests/Security/Protection/PptWriteProtectionTests.cs asserts preservation on PPT → PPT.

### S32.05 — OPC signature verification

- Status: todo
- Milestone: M5
- Priority: P0
- Depends on: S06.02, S21.01
- Spec: FR-SEC-110..121, FR-SEC-234, SR-SEC-011, TR-SEC-005
- Story: As a compliance engineer, I want signatures in PPTX files verified with clear reasons, so that I can trust or reject signed decks automatically.
- Acceptance criteria:
  1. PowerPoint-signed fixtures verify as valid; tampered copies report the changed parts.
  2. Signature-wrapping and transform attacks are rejected.

#### T32.05.01 — Signature discovery and parsing

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-SEC-110, FR-SEC-111
- Files: src/PowerSharp/Security/Signatures/OpcSignatureLocator.cs, src/PowerSharp/Security/Signatures/PackagePartResolver.cs
- Done when: Origin and signature parts are found through relationships and content types, signature XML parses with hardened settings, and a package-only resolver serves references.
- Tests: tests/PowerSharp.Tests/Security/Signatures/OpcSignatureLocatorTests.cs covers zero, one and two signatures and a missing origin.

#### T32.05.02 — Relationships Transform and manifest references

- Status: done
- Estimate: M
- Depends on: T32.05.01
- Spec: FR-SEC-112
- Files: src/PowerSharp/Security/Signatures/RelationshipTransform.cs, src/PowerSharp/Security/Signatures/ManifestReferenceVerifier.cs
- Done when: Manifest references resolve to parts (with content-type queries) and relationship parts; the Relationships Transform selects by `SourceId` and `SourceType`, sorts and normalizes as ECMA-376 Part 2 specifies before C14N; digests compare. `SignedXml` does not call its `XmlResolver` for these references (probed against System.Security.Cryptography.Xml 11.0.1 in T32.05.01), so the verifier opens each part through `PackagePartResolver`, applies the transforms and hashes the result itself, resolving each reference exactly once.
- Tests: tests/PowerSharp.Tests/Security/Signatures/RelationshipTransformTests.cs compares transformed output with expected canonical bytes from PowerPoint-signed fixtures.

#### T32.05.03 — Algorithms and SHA-1 policy

- Status: done
- Estimate: S
- Depends on: T32.05.02
- Spec: FR-SEC-113, FR-SEC-114, SR-SEC-011
- Files: src/PowerSharp/Security/Signatures/SignatureAlgorithms.cs
- Done when: Digest and signature URIs map to SHA-2, RSA PKCS #1 v1.5, RSA-PSS and ECDSA verifiers; SHA-1 verifies with `PS3205` and fails when disallowed; unknown algorithms yield `Unsupported` with `PS3204`.
- Tests: tests/PowerSharp.Tests/Security/Signatures/SignatureAlgorithmsTests.cs verifies signatures made with each algorithm by the test signer.

#### T32.05.04 — Office object, signing time and XAdES

- Status: done
- Estimate: M
- Depends on: T32.05.02
- Spec: FR-SEC-116, FR-SEC-117, FR-SEC-118
- Files: src/PowerSharp/Security/Signatures/OfficeSignatureObject.cs, src/PowerSharp/Security/Signatures/XadesVerifier.cs
- Done when: `SignatureInfoV1` fields parse, comments and signing time are exposed, XAdES signed properties and certificate digests verify, timestamps validate as RFC 3161 tokens, and the level is reported.
- Tests: tests/PowerSharp.Tests/Security/Signatures/XadesVerifierTests.cs covers B-B and B-T fixtures and a wrong certificate digest.

#### T32.05.05 — Chain evaluation and results

- Status: done
- Estimate: S
- Depends on: T32.05.03
- Spec: FR-SEC-115, FR-SEC-119, FR-SEC-121
- Files: src/PowerSharp/Security/Signatures/SignatureVerifier.cs, src/PowerSharp/Security/Signatures/DigitalSignature.cs
- Done when: Chains build with the caller policy at the right time without network access, and each signature reports validity, problems, algorithms and coverage.
- Tests: tests/PowerSharp.Tests/Security/Signatures/SignatureVerifierTests.cs uses a test CA with expired, untrusted and valid leaf certificates.

#### T32.05.06 — Coverage and the Office profile

- Status: done
- Estimate: S
- Depends on: T32.05.05
- Spec: FR-SEC-120
- Files: src/PowerSharp/Security/Signatures/OfficeSigningProfile.cs
- Done when: Covered and uncovered parts are listed and whole-document coverage is decided against the recorded Office profile, derived from PowerPoint-signed fixtures.
- Tests: tests/PowerSharp.Tests/Security/Signatures/OfficeSigningProfileTests.cs adds an unsigned part to a signed fixture and asserts it is listed.

#### T32.05.07 — Signature-wrapping defences

- Status: done
- Estimate: S
- Depends on: T32.05.02
- Spec: FR-SEC-234, TR-SEC-005
- Files: src/PowerSharp/Security/Signatures/ReferenceGuard.cs
- Done when: Duplicate IDs, references outside the signature or package, XSLT, XPath and enveloped transforms, DTDs and repeated resolution are rejected.
- Tests: tests/PowerSharp.Tests/Security/Signatures/ReferenceGuardTests.cs with one attack fixture per rule.

#### T32.05.08 — Invalid and unverifiable signatures are never reported as trusted

- Status: done
- Estimate: S
- Depends on: T32.05.05, T32.05.07
- Spec: NFR-NFR-181, FR-SEC-119
- Files: tests/PowerSharp.Tests/Security/Signatures/SignatureTrustTests.cs, src/PowerSharp/Security/Signatures/SignatureVerifier.cs
- Done when: A signature whose problems include content changed, signature value invalid, certificate untrusted, unsupported algorithm or incomplete coverage is never reported as valid, a signature that cannot be checked (missing certificate or revocation data supplied offline) is reported as unverifiable instead of valid, and `DeckView` fields, reports and agent-facing results use the verifier's status for these cases without any wording that implies trust.
- Tests: tests/PowerSharp.Tests/Security/Signatures/SignatureTrustTests.cs over a fixture set (tampered part, altered signature value, self-signed certificate without a caller trust list, expired certificate, SHA-1-only digest, missing certificate) asserting status, problems and the `DeckView` text for each.

### S32.06 — OPC signing

- Status: todo
- Milestone: M5
- Priority: P0
- Depends on: S32.05, S21.02
- Spec: FR-SEC-140..145, FR-SEC-147, FR-SEC-148, FR-SEC-164, SR-SEC-009, SR-SEC-010, TR-SEC-004
- Story: As a compliance engineer, I want to sign generated decks with modern algorithms and timestamps, so that recipients can verify origin and integrity in PowerPoint.
- Acceptance criteria:
  1. PowerPoint shows PowerSharp signatures as valid for RSA and ECDSA certificates.
  2. B-T signatures carry a validated timestamp from the caller's client.

#### T32.06.01 — Signature requests and the save-time hook

- Status: done
- Estimate: S
- Depends on: T32.05.05
- Spec: FR-SEC-140, FR-SEC-164
- Files: src/PowerSharp/Security/Signatures/SignatureRequest.cs, src/PowerSharp/Security/Signatures/SignatureCollection.cs, src/PowerSharp/Formats/Pptx/Writer/SignatureStage.cs
- Done when: Requests queue on the collection, are validated for a usable private key, and are applied after all other save-time changes over final part bytes.
- Tests: tests/PowerSharp.Tests/Security/Signatures/SignatureStageTests.cs asserts ordering with another save-time stage and the private-key error.

#### T32.06.02 — Signing algorithms

- Status: done
- Estimate: S
- Depends on: T32.06.01
- Spec: FR-SEC-141
- Files: src/PowerSharp/Security/Signatures/SignatureAlgorithmSelector.cs
- Done when: `Auto` picks RSA PKCS #1 v1.5 or ECDSA by key type with SHA-256 or stronger; RSA-PSS works on request; SHA-1 is refused for new signatures.
- Tests: tests/PowerSharp.Tests/Security/Signatures/SignatureAlgorithmSelectorTests.cs covers RSA 2048/3072, P-256, P-384 and the SHA-1 refusal.

#### T32.06.03 — Package object manifest

- Status: done
- Estimate: M
- Depends on: T32.06.01, T32.05.06
- Spec: FR-SEC-142
- Files: src/PowerSharp/Security/Signatures/PackageObjectBuilder.cs
- Done when: The manifest references every part and relationship part of the Office profile with content-type queries and Relationships Transforms listing each relationship by `SourceId`.
- Tests: tests/PowerSharp.Tests/Security/Signatures/PackageObjectBuilderTests.cs verifies built signatures with S32.05; the comparison of reference sets with a PowerPoint-signed equivalent is part of T32.06.07.

#### T32.06.04 — Office object and XAdES B-B

- Status: done
- Estimate: M
- Depends on: T32.06.03
- Spec: FR-SEC-143, FR-SEC-144, SR-SEC-010
- Files: src/PowerSharp/Security/Signatures/OfficeObjectBuilder.cs, src/PowerSharp/Security/Signatures/XadesBuilder.cs
- Done when: `SignatureInfoV1` (comments, type, manifest hash algorithm, application version, no machine data) and XAdES signed properties (signing time from `TimeProvider`, certificate digest, optional role and commitment) are written in the structure of SR-SEC-010.
- Tests: tests/PowerSharp.Tests/Security/Signatures/XadesBuilderTests.cs validates output against the XAdES 1.3.2 schema and verifies it.

#### T32.06.05 — Signature parts, relationships and co-signing

- Status: done
- Estimate: S
- Depends on: T32.06.04
- Spec: FR-SEC-147, SR-SEC-009
- Files: src/PowerSharp/Security/Signatures/SignaturePartWriter.cs
- Done when: Origin and numbered signature parts with relationships and content types are written; adding a second signature keeps the first valid.
- Tests: tests/PowerSharp.Tests/Security/Signatures/SignaturePartWriterTests.cs signs twice and verifies both.

#### T32.06.06 — RFC 3161 timestamps

- Status: done
- Estimate: M
- Depends on: T32.06.04
- Spec: FR-SEC-145
- Files: src/PowerSharp/Security/Signatures/TimestampStage.cs, src/PowerSharp/Security/Signatures/ITimestampClient.cs
- Done when: B-T signatures obtain a token over the signature value through the caller's client, validate it (message imprint, signer, time) with `System.Security.Cryptography.Pkcs`, and store it as `SignatureTimeStamp`.
- Tests: tests/PowerSharp.Tests/Security/Signatures/TimestampStageTests.cs uses an in-process test TSA client and a token with a wrong imprint.

#### T32.06.07 — PowerPoint interoperability

- Status: todo
- Estimate: S
- Depends on: T32.06.05
- Spec: FR-SEC-148, TR-SEC-004
- Files: tests/PowerSharp.Interop/SignatureInteropTests.cs, eng/interop/verify-signature-in-powerpoint.ps1
- Done when: The interop job opens PowerSharp-signed files in PowerPoint and records the signature status for each algorithm and level. The reference sets of a PowerPoint-signed deck equal those `PackageObjectBuilder` makes for it.
- Tests: The interop job.

### S32.07 — Signature lifecycle on save

- Status: todo
- Milestone: M5
- Priority: P0
- Depends on: S32.05, S21.03
- Spec: FR-SEC-059, FR-SEC-160..163
- Story: As a migrating user, I want to be warned whenever saving breaks a signature, so that I never ship a deck that looks signed but is not.
- Acceptance criteria:
  1. Editing a signed deck and saving removes its signatures with `PS3203` by default.
  2. An unchanged save keeps signatures valid.

#### T32.07.01 — Change tracking for signed parts

- Status: done
- Estimate: M
- Depends on: T32.05.06
- Spec: FR-SEC-161
- Files: src/PowerSharp/Formats/Pptx/Writer/PartChangeTracker.cs
- Done when: Per-part "unchanged since load" flags are maintained from model change notifications, including relationship parts.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Writer/PartChangeTrackerTests.cs edits text on one slide and asserts exactly that slide part and its relationships change.

#### T32.07.02 — Save policy and warnings

- Status: done
- Estimate: S
- Depends on: T32.07.01
- Spec: FR-SEC-160, FR-SEC-163
- Files: src/PowerSharp/Security/Signatures/SignatureSaveStage.cs
- Done when: `RemoveInvalidated`, `KeepInvalid` and `Fail` behave as specified, and format changes drop signatures with `PS3203`.
- Tests: tests/PowerSharp.Tests/Security/Signatures/SignatureSaveStageTests.cs covers each policy and a PPTX → ODP save.

#### T32.07.03 — Removing signatures

- Status: done
- Estimate: XS
- Depends on: T32.07.02
- Spec: FR-SEC-162
- Files: src/PowerSharp/Security/Signatures/SignatureCollection.cs
- Done when: `Remove` and `Clear` delete signature parts, relationships and an empty origin on save.
- Tests: tests/PowerSharp.Tests/Security/Signatures/SignatureRemovalTests.cs asserts no signature parts remain.

#### T32.07.04 — Signed and encrypted packages

- Status: done
- Estimate: S
- Depends on: T32.07.02, T32.01.07
- Spec: FR-SEC-059
- Files: tests/PowerSharp.Tests/Security/SignedEncryptedTests.cs
- Done when: Signatures are computed on the inner package before encryption and verified after decryption.
- Tests: tests/PowerSharp.Tests/Security/SignedEncryptedTests.cs signs and encrypts, reloads with the password and verifies.

### S32.08 — XAdES long-term levels

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: T32.06.02, T32.06.05, T32.06.06
- Spec: FR-SEC-146
- Story: As an archivist, I want long-term signature levels, so that signatures stay verifiable after certificates expire.
- Acceptance criteria:
  1. B-LT signatures embed certificate and revocation values supplied by the caller.
  2. B-LTA signatures carry an archive timestamp that validates.

#### T32.08.01 — Certificate and revocation values

- Status: done
- Estimate: M
- Depends on: T32.06.06
- Spec: FR-SEC-146
- Files: src/PowerSharp/Security/Signatures/XadesLongTerm.cs
- Done when: Caller-supplied certificates, CRLs and OCSP responses are embedded as `CertificateValues` and `RevocationValues`, and verification uses them offline.
- Tests: tests/PowerSharp.Tests/Security/Signatures/XadesLongTermTests.cs verifies after the test CA certificate expires.

#### T32.08.02 — Archive timestamps

- Status: done
- Estimate: S
- Depends on: T32.08.01
- Spec: FR-SEC-146
- Files: src/PowerSharp/Security/Signatures/ArchiveTimestamp.cs
- Done when: An archive timestamp over the signature and its values is requested through the caller's client, stored and validated.
- Tests: tests/PowerSharp.Tests/Security/Signatures/ArchiveTimestampTests.cs with the test TSA.

### S32.09 — Binary-document and VBA signatures

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S32.05, S33.07
- Spec: FR-SEC-170..172, FR-SEC-174
- Story: As a compliance engineer, I want signatures on PPT files and VBA projects reported with the rest, so that one API answers "is this deck signed and valid?".
- Acceptance criteria:
  1. Signed PPT fixtures list their signatures with validity.
  2. VBA project signatures appear with kind `VbaProject`.

#### T32.09.01 — Binary XML-DSig signatures

- Status: done
- Estimate: M
- Depends on: T32.05.05
- Spec: FR-SEC-170
- Files: src/PowerSharp/Security/Signatures/BinaryXmlSignatureReader.cs
- Done when: `_xmlsignatures` storages verify with streams as references as [MS-OFFCRYPTO] 2.5 defines.
- Tests: tests/PowerSharp.Tests/Security/Signatures/BinaryXmlSignatureReaderTests.cs on PowerPoint 2010-signed PPT fixtures.

#### T32.09.02 — CryptoAPI signatures

- Status: done
- Estimate: M
- Depends on: T32.05.05
- Spec: FR-SEC-171
- Files: src/PowerSharp/Security/Signatures/CryptoApiSignatureReader.cs
- Done when: `_signatures` storages parse and verify as [MS-OFFCRYPTO] 2.5 defines.
- Tests: tests/PowerSharp.Tests/Security/Signatures/CryptoApiSignatureReaderTests.cs on PowerPoint 2003-signed fixtures.

#### T32.09.03 — Preserving and removing binary signatures

- Status: done
- Estimate: S
- Depends on: T32.09.01, T22.18.03
- Spec: FR-SEC-172
- Files: src/PowerSharp/Formats/Ppt/Writer/BinarySignaturePolicy.cs
- Done when: Binary signature storages are kept for unchanged PPT saves and removed with `PS3203` otherwise.
- Tests: tests/PowerSharp.Tests/Formats/Ppt/Writer/BinarySignaturePolicyTests.cs covers both paths.

#### T32.09.04 — VBA signatures in the signature list

- Status: done
- Estimate: XS
- Depends on: T32.05.05
- Spec: FR-SEC-174
- Files: src/PowerSharp/Security/Signatures/VbaSignatureAdapter.cs
- Done when: VBA project signatures from E33 appear in `Signatures` with kind `VbaProject` and E33's validity.
- Tests: tests/PowerSharp.Tests/Security/Signatures/VbaSignatureAdapterTests.cs with a signed PPTM fixture.

#### T32.09.05 — Signatures of a loaded PPT file in the signature list

- Status: done
- Estimate: S
- Depends on: T32.09.01, T32.09.02, T32.09.03
- Spec: FR-SEC-170, FR-SEC-171
- Files: src/PowerSharp/Security/Signatures/SignatureCollection.cs, src/PowerSharp/Formats/Ppt/PptPresentationLoader.cs
- Done when: `Presentation.Security.Signatures` of a loaded PPT file lists the signatures of `_xmlsignatures` and `_signatures`, read from the kept file (`PptSourceDocument.SignedFile`), and their verification gives the result of `BinaryXmlSignatureReader` and `CryptoApiSignatureReader`; today only tests call the two readers.
- Tests: tests/PowerSharp.Tests/Security/Signatures/BinarySignatureListTests.cs with the signed files that the tests of T32.09.01 and T32.09.02 build: listed, valid, invalid after a changed stream, and empty for a file without signatures.

### S32.10 — Sensitivity labels

- Status: todo
- Milestone: M5
- Priority: P0
- Depends on: S21.04, S07.05
- Spec: FR-SEC-180..189, SR-SEC-012, SR-SEC-013
- Story: As a compliance engineer, I want to read, set and remove sensitivity labels in every format, so that governed decks keep their classification through PowerSharp pipelines.
- Acceptance criteria:
  1. Microsoft 365-labelled fixtures show the right labels; labels set by PowerSharp show in PowerPoint.
  2. Labels never change slide content.

#### T32.10.01 — Label model and collection

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-SEC-184, FR-SEC-185, FR-SEC-189
- Files: src/PowerSharp/Security/Labels/SensitivityLabel.cs, src/PowerSharp/Security/Labels/SensitivityLabelCollection.cs
- Done when: Labels keyed by (id, site) support set, mark-removed, delete and clear, validate GUIDs, and never touch slide content.
- Tests: tests/PowerSharp.Tests/Security/Labels/SensitivityLabelCollectionTests.cs covers each operation and a content-unchanged assertion.

#### T32.10.02 — LabelInfo part

- Status: done
- Estimate: S
- Depends on: T32.10.01
- Spec: FR-SEC-180, FR-SEC-181, FR-SEC-183, SR-SEC-012
- Files: src/PowerSharp/Security/Labels/LabelInfoReader.cs, src/PowerSharp/Security/Labels/LabelInfoWriter.cs
- Done when: The part, its relationship and content type read and write with attribute order, GUID case and preserved extensions; it is removed when no labels remain; malformed entries are preserved with `PS3212`.
- Tests: tests/PowerSharp.Tests/Security/Labels/LabelInfoTests.cs round-trips Microsoft 365 fixtures byte-identically when unchanged.

#### T32.10.03 — Legacy MSIP properties

- Status: done
- Estimate: S
- Depends on: T32.10.02
- Spec: FR-SEC-182, SR-SEC-013
- Files: src/PowerSharp/Security/Labels/MsipPropertyMapper.cs
- Done when: Legacy property groups read into labels or merge into `LabelInfo` labels (spec §6.5) and are written only when enabled.
- Tests: tests/PowerSharp.Tests/Security/Labels/MsipPropertyMapperTests.cs covers legacy-only, mixed and conflicting files.

#### T32.10.04 — PPT and ODF labels

- Status: done
- Estimate: S
- Depends on: T32.10.03, T22.03.05
- Spec: FR-SEC-186, FR-SEC-187
- Files: src/PowerSharp/Security/Labels/BinaryLabelMapper.cs
- Done when: PPT labels map through user-defined properties and the binary label stream where defined; ODF labels map through user-defined metadata.
- Tests: tests/PowerSharp.Tests/Security/Labels/BinaryLabelMapperTests.cs on labelled PPT and ODP fixtures.

#### T32.10.05 — Labels in Inspect

- Status: done
- Estimate: XS
- Depends on: T32.10.02, T32.03.04
- Spec: FR-SEC-188
- Files: src/PowerSharp/Security/SecurityInspector.cs
- Done when: `Inspect` lists labels without loading slides, and without a password where stored unencrypted.
- Tests: tests/PowerSharp.Tests/Security/Labels/LabelInspectTests.cs asserts no slide parts are read.

### S32.11 — IRM and unsupported protection

- Status: todo
- Milestone: M5
- Priority: P0
- Depends on: S32.03
- Spec: FR-SEC-002, FR-SEC-011, FR-SEC-200..202
- Story: As a server developer, I want rights-managed and unsupported files identified precisely, so that pipelines route them to the right tools instead of failing obscurely.
- Acceptance criteria:
  1. IRM fixtures raise `PS3206`; `Inspect` reports IRM without throwing.
  2. Extensible and other unsupported encryption raise `PS3207`.

#### T32.11.01 — IRM detection

- Status: done
- Estimate: S
- Depends on: T32.03.02
- Spec: FR-SEC-200, FR-SEC-201, FR-SEC-202
- Files: src/PowerSharp/Security/Irm/IrmDetector.cs
- Done when: Data-space maps routing through the IRM transform or a `DRMContent` stream are detected without touching the publishing license; loading raises `PS3206`.
- Tests: tests/PowerSharp.Tests/Security/Irm/IrmDetectorTests.cs on OOXML and binary IRM fixtures.

#### T32.11.02 — Inspect reporting for IRM

- Status: done
- Estimate: XS
- Depends on: T32.11.01, T32.03.04
- Spec: FR-SEC-201
- Files: src/PowerSharp/Security/SecurityInspector.cs
- Done when: `Inspect` reports `IsIrmProtected` and the inner format family without throwing.
- Tests: tests/PowerSharp.Tests/Security/Irm/IrmInspectTests.cs.

#### T32.11.03 — Unsupported-scheme catalogue

- Status: done
- Estimate: XS
- Depends on: T32.01.01
- Spec: FR-SEC-002, FR-SEC-011
- Files: tests/PowerSharp.Tests/Security/UnsupportedSchemeTests.cs
- Done when: Fixtures for extensible encryption, binary RC4 without CryptoAPI and XOR obfuscation each raise `PS3207` with a message naming the scheme.
- Tests: The test file itself.

### S32.12 — OLE package risk flags

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S15.07
- Spec: FR-SEC-210..213, SR-SEC-014
- Story: As a security engineer, I want embedded executables, scripts and shortcuts flagged statically, so that agents and scanners can warn before anyone opens an object.
- Acceptance criteria:
  1. Fixtures with embedded executables, scripts, shortcuts, archives and macro documents get the right flags.
  2. Flagging reads at most 64 KiB per object and never extracts files.

#### T32.12.01 — OLE 1.0 native package parser

- Status: done
- Estimate: S
- Depends on: none
- Spec: SR-SEC-014
- Files: src/PowerSharp/Security/Risk/Ole10NativeReader.cs
- Done when: `\001Ole10Native` streams parse with bounds checks on every length, exposing file name, temporary path and a bounded data prefix.
- Tests: tests/PowerSharp.Tests/Security/Risk/Ole10NativeReaderTests.cs covers ANSI and Unicode trailers and truncated streams; fuzzed in T32.13.04.

#### T32.12.02 — Risk classification

- Status: done
- Estimate: S
- Depends on: T32.12.01
- Spec: FR-SEC-210, FR-SEC-211
- Files: src/PowerSharp/Security/Risk/OleRiskClassifier.cs, src/PowerSharp/Security/Risk/OleRiskFlags.cs
- Done when: Executable, script, shortcut, archive, macro-enabled document and external-link flags are computed from signatures, names and storage contents.
- Tests: tests/PowerSharp.Tests/Security/Risk/OleRiskClassifierTests.cs with one fixture per flag and benign negatives.

#### T32.12.03 — Lazy evaluation and exposure

- Status: done
- Estimate: S
- Depends on: T32.12.02
- Spec: FR-SEC-212, FR-SEC-213
- Files: src/PowerSharp/Security/Risk/SecurityRiskSummary.cs
- Done when: Flags compute lazily per OLE frame within the 64 KiB read bound and appear on frames, in `Security` and for the chapter 40 scanner.
- Tests: tests/PowerSharp.Tests/Security/Risk/SecurityRiskSummaryTests.cs asserts read counters and summary contents.

### S32.13 — Limits and hardening

- Status: todo
- Milestone: M5
- Priority: P0
- Depends on: S32.01, S32.05
- Spec: FR-SEC-230..236, TR-SEC-006, TR-SEC-007, NFR-SEC-005
- Story: As a security engineer, I want the security code bounded, constant-time and leak-free, so that hostile files and logs cannot compromise users.
- Acceptance criteria:
  1. Spin-count and size bombs fail fast with limit exceptions.
  2. The secret-leak and fuzz suites are green.

#### T32.13.01 — Security limits

- Status: done
- Estimate: S
- Depends on: T32.01.01
- Spec: FR-SEC-230, FR-SEC-231
- Files: src/PowerSharp/Security/SecurityLimits.cs
- Done when: The limits of FR-SEC-230 exist with defaults and are enforced; size inconsistencies raise `PS3208`.
- Tests: tests/PowerSharp.Tests/Security/SecurityLimitsTests.cs with one breach fixture per limit, including a spin count of 2^31 − 1 failing in under 10 ms.

#### T32.13.02 — Constant-time and zeroization audit

- Status: done
- Estimate: S
- Depends on: T32.01.07, T32.02.04
- Spec: FR-SEC-232
- Files: tests/PowerSharp.Architecture.Tests/CryptoHygieneTests.cs
- Done when: An architecture test fails on `SequenceEqual` or `==` comparisons of byte spans in security namespaces and on key buffers not cleared on all paths (attribute-marked buffers checked by an analyzer rule).
- Tests: The architecture test with a deliberately bad sample.

#### T32.13.03 — Secret-leak test

- Status: done
- Estimate: S
- Depends on: T32.03.01
- Spec: FR-SEC-233, TR-SEC-006
- Files: tests/PowerSharp.Tests/Security/SecretLeakTests.cs
- Done when: All security suites run with recording sinks, telemetry listeners and exception capture, asserting that no password, key or decrypted byte sequence appears.
- Tests: The test itself with canary passwords.

#### T32.13.04 — Fuzzers

- Status: done
- Estimate: M
- Depends on: T32.13.01, T32.12.01
- Spec: FR-SEC-235, TR-SEC-007
- Files: fuzz/Security/SecurityFuzzer.cs, fuzz/Security/seeds/
- Done when: Mutators for `EncryptionInfo`, `CryptSession10Container`, data spaces, signature XML, `LabelInfo` and OLE packages run nightly with regression seeds.
- Tests: The fuzz job; tests/PowerSharp.Tests/Security/FuzzRegressionTests.cs replays seeds.

#### T32.13.05 — Network, transform and AOT audit

- Status: done
- Estimate: XS
- Depends on: T32.05.07
- Spec: FR-SEC-234, FR-SEC-236, NFR-SEC-005
- Files: tests/PowerSharp.Architecture.Tests/SecurityNoNetworkTests.cs, tests/PowerSharp.Aot.Smoke/SecuritySmoke.cs
- Done when: Security code references no network APIs or XSLT transforms, and the AOT smoke app decrypts, verifies and signs with zero warnings.
- Tests: The architecture test and the AOT smoke job.

### S32.14 — Security agent surface

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: T32.04.03, T32.04.04, T32.04.05, T32.06.02, T32.06.05, T32.06.06, S32.10, T38.02.05, T38.02.08, S38.03, S38.04, S39.01
- Spec: FR-SEC-300..306
- Story: As an AI agent, I want to see and manage a deck's protection, signatures and labels without ever handling raw secrets, so that I can follow security instructions safely and with human approval.
- Acceptance criteria:
  1. Operations reject literal passwords; secrets and certificates resolve only through host references.
  2. Destructive operations require approval when a handler is configured.
  3. PSL3201–PSL3206 fire on fixtures with working suggested operations.

#### T32.14.01 — DeckView security fields

- Status: todo
- Estimate: S
- Depends on: T32.05.05, T32.10.01, T32.12.03
- Spec: FR-SEC-300
- Files: src/PowerSharp/Agent/Views/SecurityDeckViewContributor.cs
- Done when: The fields of spec §12.1 appear at `Outline` and `Full` levels, computed without network access, with OLE names as untrusted data.
- Tests: tests/PowerSharp.Tests/Agent/Views/SecurityDeckViewContributorTests.cs snapshots signed, encrypted and labelled fixtures.

#### T32.14.02 — Secret and certificate references

- Status: done
- Estimate: S
- Depends on: T32.03.01
- Spec: FR-SEC-302
- Files: src/PowerSharp/Agent/Security/SecretReferenceResolver.cs, src/PowerSharp/Agent/Security/ICertificateProvider.cs
- Done when: Operations resolve `secretRef` and `certificateRef` through host providers; schemas have no literal secret fields and reject extra properties.
- Tests: tests/PowerSharp.Tests/Agent/Security/SecretReferenceResolverTests.cs covers unknown references (`PSA3201`, `PSA3202`) and a schema-rejected `password` field.

#### T32.14.03 — Encryption and protection operations

- Status: todo
- Estimate: M
- Depends on: T32.14.02, T32.04.03
- Spec: FR-SEC-301, FR-SEC-303, FR-SEC-304
- Files: src/PowerSharp/Agent/Operations/Security/PasswordOperations.cs, src/PowerSharp/Agent/Operations/Security/ProtectionOperations.cs
- Done when: `setPassword`, `removePassword`, `setWriteProtection`, `removeWriteProtection`, `setReadOnlyRecommended` and `setMarkedAsFinal` have schemas, validators (weak-settings rule `PSA3206`, format rule `PSA3205`) and appliers calling the typed API, with destructive annotations and approval (`PSA3203`).
- Tests: tests/PowerSharp.Tests/Agent/Operations/Security/PasswordOperationsTests.cs covers valid apply, each error, dry run, rollback and approval denial.

#### T32.14.04 — Label operations

- Status: todo
- Estimate: S
- Depends on: T32.14.02, T32.10.01
- Spec: FR-SEC-301, FR-SEC-303
- Files: src/PowerSharp/Agent/Operations/Security/LabelOperations.cs
- Done when: `setSensitivityLabel` and `removeSensitivityLabel` validate GUIDs (`PSA3204`), treat label replacement and removal as destructive, and report unknown labels as `PSA3803`.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Security/LabelOperationsTests.cs covers each path.

#### T32.14.05 — Signature operations

- Status: todo
- Estimate: S
- Depends on: T32.14.02, T32.06.05
- Spec: FR-SEC-301, FR-SEC-303
- Files: src/PowerSharp/Agent/Operations/Security/SignatureOperations.cs
- Done when: `signPresentation`, `removeSignatures` and `verifySignatures` work with certificate references, approval for signing and removal, and `PSA3207` for B-T without a timestamp client.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Security/SignatureOperationsTests.cs uses a test certificate provider.

#### T32.14.06 — Lint rules PSL3201–PSL3206

- Status: todo
- Estimate: S
- Depends on: T32.14.03, T32.14.05
- Spec: FR-SEC-305
- Files: src/PowerSharp/Agent/Lint/SecurityLintRules.cs
- Done when: The six rules run in the core package with `LintOptions.Security` thresholds and the suggested operations of spec §12.3.
- Tests: tests/PowerSharp.Tests/Agent/Lint/SecurityLintRulesTests.cs has positive and negative fixtures and applies suggestions where safe.

#### T32.14.07 — Code catalog

- Status: todo
- Estimate: XS
- Depends on: T32.14.06
- Spec: FR-SEC-306
- Files: docs/codes/PS32.md, docs/codes/PSA32.md, docs/codes/PSL32.md
- Done when: Every security code has a catalog entry with remediation text.
- Tests: tests/PowerSharp.Tests/Agent/Schemas/CodeCatalogCoverageTests.cs covers the `PS32`, `PSA32` and `PSL32` codes.

### S32.15 — Conformance, interop and performance

- Status: todo
- Milestone: M5
- Priority: P0
- Depends on: S32.01, S32.02, T32.06.02, T32.06.05, T32.06.06, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-SEC-001..005, TR-SEC-008, NFR-SEC-001..004
- Story: As the project owner, I want security behaviour proven against Office and LibreOffice and measured, so that compliance claims are evidence-based.
- Acceptance criteria:
  1. The fixture matrix of TR-SEC-001 passes.
  2. Interop and benchmarks meet their targets.

#### T32.15.01 — Known-answer fixtures

- Status: todo
- Estimate: M
- Depends on: T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-SEC-001
- Files: corpus/security/manifest.json, docs/corpus/security.md
- Done when: PowerPoint-made fixtures cover every encryption variant, write-protection form, signature algorithm and label form, with passwords and certificates stored as test secrets.
- Tests: tests/PowerSharp.Conformance/Security/SecurityFixtureTests.cs asserts the matrix is complete.

#### T32.15.02 — Interop matrix

- Status: todo
- Estimate: M
- Depends on: T32.15.01, T32.06.07
- Spec: TR-SEC-002, TR-SEC-004
- Files: tests/PowerSharp.Interop/SecurityInteropTests.cs
- Done when: PowerSharp output opens in PowerPoint and LibreOffice (encryption) and verifies in PowerPoint (signatures), and their output loads in PowerSharp.
- Tests: The interop job.

#### T32.15.03 — Negative and attack tests

- Status: todo
- Estimate: S
- Depends on: T32.15.01
- Spec: TR-SEC-003, TR-SEC-005
- Files: tests/PowerSharp.Conformance/Security/SecurityNegativeTests.cs
- Done when: Wrong passwords, tampering, truncation, bombs, inconsistent parameters and wrapping attacks all fail as specified.
- Tests: The suite itself.

#### T32.15.04 — Benchmarks

- Status: review (first nightly run on GitHub)
- Estimate: S
- Depends on: T32.01.07
- Spec: NFR-SEC-001, NFR-SEC-002, NFR-SEC-003, NFR-SEC-004
- Files: benchmarks/PowerSharp.Benchmarks/Security/SecurityBenchmarks.cs
- Done when: Key derivation, package throughput, buffer bound and signature verification benchmarks run nightly with budgets as thresholds.
- Tests: Benchmark results compared to budgets in CI.

### S32.16 — Documentation and samples

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: none
- Spec: TR-SEC-008, FR-SEC-140, FR-SEC-306
- Story: As an API consumer, I want clear guidance on encryption, signing and labels, so that I configure security correctly the first time.
- Acceptance criteria:
  1. The guide explains defaults, legacy schemes and their risks, signing and timestamps, labels without enforcement, and agent approvals.
  2. Samples run in CI.

#### T32.16.01 — Security guide

- Status: todo
- Estimate: S
- Depends on: T32.14.07
- Spec: TR-SEC-008
- Files: docs/guide/security.md
- Done when: The guide covers every public security API, defaults, weak-scheme warnings, signature policies, labels and the agent operations.
- Tests: tests/PowerSharp.Tests/Docs/DocsCodeReferenceTests.cs covers its codes.

#### T32.16.02 — Samples

- Status: done
- Estimate: S
- Depends on: T32.06.05
- Spec: FR-SEC-140
- Files: samples/Security/Program.cs
- Done when: Samples encrypt and decrypt, set write protection, sign with a test certificate, verify and set a label.
- Tests: The samples CI job runs them.

#### T32.16.03 — Agent documentation

- Status: todo
- Estimate: XS
- Depends on: T32.14.07
- Spec: FR-SEC-306
- Files: docs/ai/security-operations.md
- Done when: `llms.txt` sources describe the security operations, secret references and approvals with examples.
- Tests: The `llms.txt` generation check in CI includes the section.

### S32.17 — Deferred cryptography

- Status: todo
- Milestone: M7
- Priority: P3
- Depends on: S32.01, S32.09
- Spec: FR-SEC-030, FR-SEC-173
- Story: As an enterprise user with certificate-based protection, I want certificate-encrypted packages and signed PPT files supported, so that remaining legacy workflows run without Office.
- Acceptance criteria:
  1. Certificate-encrypted fixtures decrypt with the caller's private key.
  2. PowerSharp-signed PPT verifies in PowerPoint.

#### T32.17.01 — Certificate key encryptors

- Status: done
- Estimate: M
- Depends on: T32.01.02
- Spec: FR-SEC-030
- Files: src/PowerSharp/Security/Encryption/CertificateKeyEncryptor.cs
- Done when: Packages with certificate encryptors decrypt with a caller-supplied `X509Certificate2` private key, and writing can add certificate encryptors.
- Tests: tests/PowerSharp.Tests/Security/Encryption/CertificateKeyEncryptorTests.cs with Office-made fixtures.

#### T32.17.02 — PPT signing

- Status: review (open a signed file once in PowerPoint; the URI form of a reference is not in the standard)
- Estimate: M
- Depends on: T32.09.01
- Spec: FR-SEC-173
- Files: src/PowerSharp/Security/Signatures/BinaryXmlSigner.cs
- Done when: PPT files are signed with `_xmlsignatures` XML-DSig signatures over their streams and verify in PowerPoint.
- Tests: tests/PowerSharp.Tests/Security/Signatures/BinaryXmlSignerTests.cs and the interop job.

#### T32.17.03 — Certificate fixtures and interop

- Status: todo
- Estimate: S
- Depends on: T32.17.01
- Spec: FR-SEC-030
- Files: corpus/security/certificate-encryption/manifest.json, tests/PowerSharp.Tests/Security/Interop/CertificateEncryptionInteropTests.cs, eng/interop/save-encrypted-in-powerpoint.ps1
- Done when: Fixtures and an interop job cover certificate-encrypted files in both directions.
- Tests: The interop job.

### S32.18 — Fixtures from older PowerPoint versions

- Status: todo
- Milestone: M7
- Priority: P2
- Depends on: S32.01, S32.02
- Spec: FR-SEC-050, FR-SEC-077, SR-SEC-002
- Story: As a server developer, I want files that older PowerPoint versions encrypted in the test corpus, so that the variants today's PowerPoint no longer writes are checked against the real application.
- Acceptance criteria:
  1. PPTX files encrypted by PowerPoint 2007 and 2010 open with the right password.
  2. PPT files encrypted by PowerPoint 2003 with every key size and property setting open with the password.

#### T32.18.01 — PPTX fixtures of PowerPoint 2007 and 2010

- Status: todo
- Estimate: S
- Depends on: T32.01.09
- Spec: FR-SEC-050, SR-SEC-002
- Files: corpus/security/ooxml-agile/manifest.json, tests/PowerSharp.Tests/Security/Encryption/AgileFixtureTests.cs
- Done when: A standard-encryption PPTX saved by PowerPoint 2007 and an agile SHA-1/AES-128 PPTX saved by PowerPoint 2010 are in the corpus with their passwords and decrypt to the expected deck.
- Tests: AgileFixtureTests.cs.

#### T32.18.02 — PPT fixtures of PowerPoint 2003

- Status: todo
- Estimate: S
- Depends on: T32.02.06
- Spec: FR-SEC-077
- Files: corpus/security/ppt-rc4/manifest.json, tests/PowerSharp.Tests/Security/Rc4/PptRc4FixtureTests.cs
- Done when: PPT files saved by PowerPoint 2003 with 40-bit and 128-bit keys, with and without encrypted properties, are in the corpus with their passwords and open with the same content as their plain twin.
- Tests: PptRc4FixtureTests.cs.

