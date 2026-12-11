# Private-key handling review: C2PA signing

Status: **Review record** · Task: [T40.37.07](../backlog/E40-enhancements.md#t403707--private-key-handling-review) · Requirements: [FR-ENH-403](../spec/40-enhancements.md#8-errors-limits-and-security), [FR-ENH-166](../spec/40-enhancements.md#49-en-09-content-provenance-and-ai-disclosure), with [FR-SEC-233](../spec/32-security.md#81-requirements) and [TR-SEC-006](../spec/32-security.md#10-test-and-acceptance) applied to provenance keys · Threat model: [C09.3](threat-model.md#c09--provenance-inspection-and-sanitization) · Checks: `tests/PowerSharp.Provenance.Tests/KeyHandlingTests.cs` · Reviewed: 2026-12-11

This record states how `PowerSharp.Provenance` handles the private keys that sign C2PA manifests, what was checked, and which tests keep it true. [FR-ENH-403](../spec/40-enhancements.md#8-errors-limits-and-security) requires that signing keys come from the caller and that PowerSharp never generates, stores or logs private keys. [FR-ENH-166](../spec/40-enhancements.md#49-en-09-content-provenance-and-ai-disclosure) requires that signing go through a caller-supplied `IProvenanceSigner`, so that a key can stay in a hardware module or a key vault.

## 1. Scope

The review covers the public API and the code of `src/PowerSharp.Provenance` as of 2026-12-11, built on commit `99151eb` plus the work in progress of that day:

| Area | Types | Task |
|---|---|---|
| Signer contract and X.509 adapter | `IProvenanceSigner`, `ProvenanceSigningAlgorithm`, `X509ProvenanceSigner` | [T40.22.04](../backlog/E40-enhancements.md#t402204--cose-signing-through-iprovenancesigner) |
| COSE signatures and the claim-signer seam | `CoseSign1`, `ClaimSigner`, `ManifestStoreWriter` | T40.22.03, T40.22.04 |
| Hard binding and time-stamps | `DataHashBinding`, `DataHashBindingOptions`, `ITimestampClient`, `TimestampRequest` | [T40.22.05](../backlog/E40-enhancements.md#t402205--hard-binding-and-timestamps) (in review) |
| CBOR, JUMBF and the manifest model | `CborCodec`, `CborValue`, `JumbfReader`, `JumbfWriter`, `JumbfBox`, `ProvenanceManifest` and the assertions | T40.22.01 to T40.22.03 |

The following code does not exist yet and is **not** covered by this review: embedding in JPEG, PNG, PDF and PPTX (T40.23.01 to T40.23.04), the `addProvenance` operation (T40.23.05), manifest verification (T40.24.01) and `readProvenance` (T40.24.02). Section 6 says what has to happen when they land.

## 2. How a private key is used

1. The caller creates the signer. With `X509ProvenanceSigner` the caller passes an `X509Certificate2` that has a private key (loaded from a store, a PKCS#12 file, a hardware module or a vault by the caller's own code) and optionally the intermediate certificates. For any other key store the caller implements `IProvenanceSigner` (certificate chain, algorithm, `Sign`).
2. The constructor checks the key type and size through the certificate's **public** key (`GetECDsaPublicKey`, `GetRSAPublicKey`, `ExportParameters(false)` for the curve) and checks that a private key is reachable by getting a handle and disposing it at once. It keeps a reference to the caller's certificate and the DER bytes of the public certificates (the `x5chain`), nothing else.
3. `CoseSign1` builds the protected header (`alg`, `x5chain`) and the RFC 9052 `Sig_structure`, and calls `IProvenanceSigner.Sign` with it. It is the only caller of `Sign` in the library.
4. `X509ProvenanceSigner.Sign` asks the certificate for a key handle (`GetECDsaPrivateKey` or `GetRSAPrivateKey`), signs (`SignData`, IEEE P1363 for ECDSA, PSS for RSA) and disposes the handle. The key stays where the platform keeps it; no key bytes enter managed memory that the library owns.
5. `CoseSign1` checks the form of the returned signature (non-empty; for ECDSA the fixed P1363 length) and encodes the COSE_Sign1. With an `ITimestampClient`, the client receives only a `TimestampRequest`: the hash algorithm and a digest of the signature.
6. `ManifestStoreWriter` and `DataHashBinding` put the COSE_Sign1 into the manifest store. The placeholder pass of `DataHashBinding` uses an all-zero signature and does not call the key at all.

## 3. Findings

| ID | Rule | Result | Evidence |
|---|---|---|---|
| K1 | No public member takes raw key bytes, PEM text or passwords | **Pass.** No public parameter, property, field or return value has a key type (`AsymmetricAlgorithm`, `SymmetricAlgorithm`, key parameter structures, `CngKey`, NCrypt handles, `SecureString`, `PbeParameters`), and no public name contains key, PEM, password, passphrase, secret, PFX, PKCS or PIN, except the CBOR map-entry key of `CborValue.TryGetValue(key)`. The byte-carrying parameters carry data to parse or hash (`data`, `cbor`, `utf8Json`, `value`, `asset`, `output`, `manifestStore`), digests (`hash`, `sha256`, `contentHash`) or data to sign (`claim`, `payload`, `data` of `Sign`); none carries key material. No string parameter carries a certificate. | `PublicApi_EveryMember_TakesAndExposesNoKeyBytesPemTextOrPasswords`; also `ApiSurface_OfTheSigningNamespace_TakesNoRawKeyBytes` in `Signing/CoseSign1Tests.cs` |
| K2 | Signers are used only through `IProvenanceSigner` | **Pass, with observation O1.** `X509ProvenanceSigner` (sealed) is the only `IProvenanceSigner` in the library. A certificate is accepted only by its constructor and no public member returns one. Inside the library only `CoseSign1` calls `Sign`, and only `X509ProvenanceSigner` gets a private-key handle or signs with a key object. The one other signing seam is the `ClaimSigner` delegate (O1). | `LibraryCode_Signing_GoesOnlyThroughIProvenanceSigner` |
| K3 | The library never generates, imports or exports a private key | **Pass.** No library method body creates, imports or exports a key, reads or writes PEM, derives a key from a password, loads PKCS#12, exports a certificate with its key or attaches a key to a certificate. The only export call is `ExportParameters(false)` on the public key, to read the curve. | `LibraryCode_PrivateKeys_AreNeverGeneratedImportedExportedOrKept` (scans the CIL of every method, lambdas and iterators included) |
| K4 | The library never stores a private key | **Pass, with observation O2.** No field of any library type holds a key object, key parameters, a key handle or a password; the only certificate field is the caller's certificate in `X509ProvenanceSigner`. Nothing is written to disk. | `LibraryCode_PrivateKeys_AreNeverGeneratedImportedExportedOrKept` |
| K5 | Diagnostics, telemetry, exceptions and text output never include key or certificate private material | **Pass.** A complete signing run (bare signature, detached COSE_Sign1, a manifest store with a time-stamp, the two passes of a hard binding) and six failure paths were run for an ECDSA P-256 and an RSA 2048 key. Every activity, metric, event-source event, diagnostic-source payload and trace line, every exception (`ToString` and `Data`), the `ToString` of every object of the run and every output byte contains no private scalar, prime, exponent or CRT value in raw, reversed, hexadecimal or Base64 form, and no PKCS#8 or PEM private key. One failure path has a signer and a claim signer return the key's PKCS#8 bytes instead of a signature: the library rejects them and the messages state only lengths and the CBOR error. Today the library emits no telemetry and no diagnostics of its own (O4). | `SigningRun_EveryCapturedChannel_HoldsNoPrivateKeyMaterial`; the capture is itself tested by `DiagnosticsCapture_KeyMaterialOnEveryChannel_IsFound` |
| K6 | Caller code receives no key material from the library | **Pass.** The signer receives the `Sig_structure` (protected header with public certificates, empty external data, the claim); the time-stamp client receives a digest and the name of its hash. | `SigningRun_EveryCapturedChannel_HoldsNoPrivateKeyMaterial` (channels "data passed to the signer" and "data passed to the time-stamp client") |
| K7 | No ad-hoc logging that the capture would not see | **Pass.** No library code writes to the console, to trace listeners, to the debugger or to an event source of its own. | `LibraryCode_Logging_UsesNoConsoleTraceOrAdHocEventSource` |

## 4. Observations and follow-ups

- **O1. `ClaimSigner` is a second signing seam.** `ManifestStoreWriter` takes a public `ClaimSigner` delegate that returns a finished COSE_Sign1. The library builds it from an `IProvenanceSigner` (`CoseSign1.CreateClaimSigner`), and `DataHashBinding` takes an `IProvenanceSigner` directly, but a caller can pass any delegate. The delegate receives only the encoded claim and the library never hands it key material, so FR-ENH-403 holds; FR-ENH-166 ("signing MUST go through a caller-supplied `IProvenanceSigner`") is met by everything the library itself signs, but not by a caller who writes a custom delegate. Default kept: the delegate stays public, because it lets a caller use a COSE implementation of its own and costs nothing in key safety; the API check allows `ClaimSigner` only as the `ManifestStoreWriter` constructor parameter. Owner question for the API review before the first release: keep it public, or make it internal and offer only `IProvenanceSigner`.
- **O2. The adapter keeps the caller's certificate alive.** `X509ProvenanceSigner` holds a reference to the caller's `X509Certificate2`, which owns the private-key handle, for as long as the signer lives. That is a reference, not a copy, and the documentation says the caller disposes the certificate after the last signature. This review reads "store" in FR-ENH-403 as copying or persisting key material, which does not happen.
- **O3. Platform exceptions pass through.** A `CryptographicException` from the platform (for example a key in a hardware module that refuses to sign) reaches the caller unchanged. Its message comes from the operating system or the provider and contains no key bytes; the library adds no key data to any exception.
- **O4. No diagnostics or telemetry yet.** The provenance API takes no `IDiagnosticsSink` and starts no `PowerSharpTelemetry` span. The capture of the signing-run test listens to every activity source, meter, event source (except the native runtime provider), diagnostic listener and trace listener, so new telemetry is covered automatically. A diagnostics sink is not process-wide: when an API of the embedding tasks or of `addProvenance` takes one, the test must pass a recording sink and add its messages to the capture.
- **O5. RSA signature length is not checked.** For ES256, ES384 and ES512 `CoseSign1` rejects a signature of the wrong length; for PS256, PS384 and PS512 it checks only that the signature is not empty. A misbehaving custom signer could therefore return arbitrary bytes, its own key included, and they would be written into the manifest. That is a fault of caller code, not a leak by the library, but checking that an RSA signature is exactly as long as the modulus of the signing certificate would catch it. Suggested for the owner of T40.22.04; not changed here because it is outside this task's files.
- **O6. Memory hygiene (FR-SEC-232).** The library never holds key bytes, so there is nothing to clear with `CryptographicOperations.ZeroMemory`. The buffers it does hold (the `Sig_structure`, digests, signatures, public certificates) are not secret.
- **O7. Guidance for signer implementers.** An `IProvenanceSigner` over a hardware module or a vault must not log the data it signs together with key identifiers it considers secret, must be safe to call from several threads, and must return the COSE signature form (IEEE P1363 `r || s` for ECDSA). The interface documentation says so; nothing in the library can enforce what caller code logs.

## 5. Checks that keep this true

| Test (`tests/PowerSharp.Provenance.Tests/KeyHandlingTests.cs`) | Rules |
|---|---|
| `PublicApi_EveryMember_TakesAndExposesNoKeyBytesPemTextOrPasswords` | K1. A new byte-carrying public parameter fails until this review classifies its name. |
| `LibraryCode_Signing_GoesOnlyThroughIProvenanceSigner` | K2 |
| `LibraryCode_PrivateKeys_AreNeverGeneratedImportedExportedOrKept` | K3, K4 |
| `LibraryCode_Logging_UsesNoConsoleTraceOrAdHocEventSource` | K7 |
| `SigningRun_EveryCapturedChannel_HoldsNoPrivateKeyMaterial` (ES256 and PS256) | K5, K6 |
| `DiagnosticsCapture_KeyMaterialOnEveryChannel_IsFound` | The capture sees each channel and recognizes each form of the key. |
| `ReviewChecks_KnownViolations_AreRecognized` | The name, type and CIL checks flag what they are meant to flag. |

## 6. When to review again

- A new public member of `PowerSharp.Provenance` takes bytes under a new parameter name: the API check fails; classify the name here and in the test.
- A new signer implementation, a new way to obtain a certificate, or any key operation outside `X509ProvenanceSigner`: the CIL checks fail; review the change against K2 to K4.
- The embedding tasks (T40.23.01 to T40.23.04), `addProvenance` (T40.23.05) and verification (T40.24.01, T40.24.02) land: extend the signing run with their entry points and, where they report diagnostics, a recording sink (O4). The `addProvenance` operation of the AI surface must take a credential reference that the host resolves (as `certificateRef` does in [32 §12](../spec/32-security.md#12-ai-surface)), never key material, and its result must not echo it.
