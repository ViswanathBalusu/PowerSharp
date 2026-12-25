// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>What chain evaluation found wrong with a certificate (FR-SEC-115, FR-SEC-119).</summary>
[Flags]
internal enum ChainProblems
{
    /// <summary>The certificate chains to a trust anchor of the policy and nothing is wrong.</summary>
    None = 0,

    /// <summary>The chain does not end in a trust anchor of the policy, is longer than <see cref="SignatureVerifier.MaxChainLength"/>, or breaks another rule of the policy.</summary>
    Untrusted = 1,

    /// <summary>A certificate of the chain is not valid at the time of evaluation.</summary>
    Expired = 2,

    /// <summary>A certificate of the chain is revoked.</summary>
    Revoked = 4,

    /// <summary>The revocation status of a certificate of the chain is not known offline.</summary>
    RevocationUnknown = 8,
}

/// <summary>
/// Verifies the OPC signatures of a package and reports one <see cref="DigitalSignature"/> per signature (spec 32 section 6.3, FR-SEC-115,
/// FR-SEC-119, FR-SEC-121): the structure and the signed content, the signature value, the XAdES properties and time-stamps, the algorithm policy,
/// the certificate chain under the caller's policy at the right time, and the parts covered.
/// </summary>
/// <remarks>
/// <para>
/// The steps are the ones of section 6.3, each done by its own class under one <see cref="ReferenceGuard"/> per signature: the manifest references
/// (<see cref="ManifestReferenceVerifier"/>), the <c>SignedInfo</c> references and the signature value (<see cref="SignedInfoVerifier"/>), the Office
/// object and the signing time (<see cref="OfficeSignatureObject"/>), the XAdES properties (<see cref="XadesVerifier"/>) and the SHA-1 and
/// unsupported-algorithm policy (<see cref="SignatureAlgorithms.ApplyPolicy"/>). This class reads the signing certificate from
/// <c>KeyInfo/X509Data</c>, evaluates the chains, and turns the outcomes into a validity and a list of problems.
/// </para>
/// <para>
/// The signing certificate is the first certificate of <c>KeyInfo/X509Data</c> that issues none of the others (the leaf); the others are offered to
/// chain building as untrusted intermediates. Chains are built with <see cref="X509Chain"/> under a copy of the caller's <see cref="X509ChainPolicy"/>
/// (without one: the system trust store, revocation checked offline). Nothing is ever fetched (FR-SEC-121): certificate downloads are disabled and
/// online revocation checking becomes offline checking, whatever the policy says; the caller supplies intermediates, trust anchors and time-stamping
/// authorities through <see cref="X509ChainPolicy.ExtraStore"/> and <see cref="X509ChainPolicy.CustomTrustStore"/>. A chain longer than
/// <see cref="MaxChainLength"/> certificates is not trusted (FR-SEC-230).
/// </para>
/// <para>
/// A signature time-stamp is trusted when the token verified (<see cref="XadesVerifier"/>) and the certificate of its authority chains under the policy
/// at the verification time, or at the time of a trusted archive time-stamp. Certificates and revocation values that the signature carries are used for the
/// chains (<see cref="RevocationEvidence"/>). The signing certificate is then evaluated at the time of the earliest trusted time-stamp, which proves that the signature
/// existed then; without one, at <see cref="VerificationOptions.VerificationTime"/> or the current time of the operation (FR-SEC-115). The signing
/// time that the signer claims is never used as the time of evaluation.
/// </para>
/// <para>
/// The validity is <see cref="SignatureValidity.Invalid"/> when a check failed (content changed, signature value invalid, malformed or wrapped
/// signature, certificate mismatch, untrusted, expired or revoked, an invalid time-stamp, SHA-1 when it is not allowed); otherwise
/// <see cref="SignatureValidity.Unsupported"/> when an algorithm is not supported; otherwise <see cref="SignatureValidity.Unverified"/> when the
/// certificate is missing or its revocation status is not known offline; and <see cref="SignatureValidity.Valid"/> only when every check passed. A
/// weak (SHA-1) algorithm that is allowed and a time-stamp that cannot be relied on are reported as problems of a signature that can still be valid.
/// <see cref="Resolve"/> makes this a rule of the problems themselves (NFR-NFR-181): no other problem is ever found on a valid signature.
/// Whole-document coverage is decided by <see cref="OfficeSigningProfile"/> (FR-SEC-120).
/// </para>
/// </remarks>
internal static class SignatureVerifier
{
    /// <summary>The most certificates of a chain (FR-SEC-230).</summary>
    internal const int MaxChainLength = SecurityLimits.MaxChainLength;

    /// <summary>The most certificates read from <c>KeyInfo/X509Data</c>; more are ignored.</summary>
    internal const int MaxKeyInfoCertificates = 16;

    /// <summary>The most bytes of one certificate of <c>KeyInfo/X509Data</c>; a larger one is not read.</summary>
    internal const int MaxCertificateBytes = SecurityLimits.MaxCertificateBytes;

    // Base64 of 64 KiB is 87,384 characters; the rest is room for the white space that base64Binary allows.
    private const int MaxCertificateChars = 128 * 1024;

    // What X509Chain reports about time, revocation and the rest (every other flag means the chain is not trusted).
    private const X509ChainStatusFlags TimeFlags = X509ChainStatusFlags.NotTimeValid;
    private const X509ChainStatusFlags RevokedFlags = X509ChainStatusFlags.Revoked;
    private const X509ChainStatusFlags RevocationUnknownFlags = X509ChainStatusFlags.RevocationStatusUnknown | X509ChainStatusFlags.OfflineRevocation;

#pragma warning disable CS0618 // NotTimeNested is obsolete and no longer reported; it is ignored, not taken for an untrusted chain.
    private const X509ChainStatusFlags IgnoredFlags = X509ChainStatusFlags.NotTimeNested;
#pragma warning restore CS0618

    /// <summary>Verifies every signature of a package (spec 32 section 6.3).</summary>
    /// <param name="package">The package.</param>
    /// <param name="options">The caller's policy, or <see langword="null"/> for the defaults.</param>
    /// <param name="scope">The operation: limits, diagnostics (PS3204, PS3205), cancellation and the clock.</param>
    /// <param name="limits">The limits of the signature parts, or <see langword="null"/> for <see cref="SignatureReadLimits.Default"/>.</param>
    /// <returns>One result per signature that the origin part refers to, in the order of its relationships; empty for an unsigned package.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="package"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the signature parts or of the operation is exceeded.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    /// <exception cref="ObjectDisposedException">The package was disposed or its operation has ended.</exception>
    internal static IReadOnlyList<DigitalSignature> Verify(OpcPackage package, VerificationOptions? options, OperationScope scope, SignatureReadLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(scope);
        scope.Cancellation.ThrowIfCancellationRequested();
        VerificationOptions effective = options ?? new VerificationOptions();
        DateTimeOffset verificationTime = effective.VerificationTime ?? scope.TimeProvider.GetUtcNow();

        LocatedSignatures located = OpcSignatureLocator.Locate(package, scope, limits);
        HashSet<PartName> structure = StructureParts(package, located);
        var loaded = new Dictionary<PartName, LocatedSignature>();
        foreach (LocatedSignature signature in located.Signatures)
        {
            loaded[signature.Part] = signature;
        }

        // A signature part that the origin refers to but that cannot be read as a signature is still a signature of the document: it is reported, invalid.
        var unreadable = new HashSet<PartName>();
        foreach (SignatureLocationProblem problem in located.Problems)
        {
            if (problem is { Kind: SignatureLocationProblemKind.SignatureContentTypeMismatch or SignatureLocationProblemKind.SignatureNotWellFormed or SignatureLocationProblemKind.SignatureNotAnXmlSignature, Part: { } part })
            {
                unreadable.Add(part);
            }
        }

        var results = new List<DigitalSignature>(loaded.Count + unreadable.Count);
        var done = new HashSet<PartName>();
        foreach (PackageSignature known in package.Signatures.Signatures)
        {
            Add(known.Part);
        }

        foreach (LocatedSignature signature in located.Signatures)
        {
            Add(signature.Part);
        }

        foreach (PartName part in unreadable)
        {
            Add(part);
        }

        return results;

        void Add(PartName part)
        {
            if (!done.Add(part))
            {
                return;
            }

            scope.Cancellation.ThrowIfCancellationRequested();
            if (loaded.TryGetValue(part, out LocatedSignature? signature))
            {
                results.Add(VerifySignature(package, signature, effective, verificationTime, structure, scope));
            }
            else if (unreadable.Contains(part))
            {
                var problems = new ProblemList();
                problems.Add(SignatureProblemKind.MalformedSignature, part);
                results.Add(new DigitalSignature(SignatureKind.OpcXmlDsig, part, SignatureValidity.Invalid, problems.ToArray())
                {
                    UncoveredParts = Uncovered(package, structure, []),
                });
            }
        }
    }

    /// <summary>
    /// Makes the policy that a chain is built with: a copy of the caller's (or the system trust store with offline revocation), evaluated at a time,
    /// that fetches nothing (FR-SEC-115, FR-SEC-121).
    /// </summary>
    /// <param name="caller">The caller's policy, or <see langword="null"/>; it is not changed.</param>
    /// <param name="time">The time of evaluation.</param>
    /// <returns>A new policy.</returns>
    internal static X509ChainPolicy CreatePolicy(X509ChainPolicy? caller, DateTimeOffset time)
    {
        X509ChainPolicy policy = caller?.Clone() ?? new X509ChainPolicy { RevocationMode = X509RevocationMode.Offline };
        if (policy.RevocationMode == X509RevocationMode.Online)
        {
            policy.RevocationMode = X509RevocationMode.Offline;
        }

        policy.DisableCertificateDownloads = true;
        policy.VerificationTime = time.UtcDateTime;
        policy.VerificationTimeIgnored = false;
        return policy;
    }

    /// <summary>Builds the chain of a certificate under the caller's policy at a time, without network access, and says what is wrong with it.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="caller">The caller's policy, or <see langword="null"/>.</param>
    /// <param name="time">The time of evaluation.</param>
    /// <param name="extra">Untrusted certificates that may be intermediates, added to a copy of the policy's extra store.</param>
    /// <param name="evidence">Revocation values for certificates whose status the platform does not know, or <see langword="null"/>. A policy that does not check revocation does not use them.</param>
    /// <param name="now">The time of the verification, after which no value was issued; without it, <paramref name="time"/>.</param>
    /// <returns>The problems; <see cref="ChainProblems.None"/> for a trusted chain.</returns>
    internal static ChainProblems EvaluateChain(
        X509Certificate2 certificate, X509ChainPolicy? caller, DateTimeOffset time, IEnumerable<X509Certificate2> extra, RevocationEvidence? evidence = null, DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(extra);
        X509ChainPolicy policy = CreatePolicy(caller, time);
        foreach (X509Certificate2 candidate in extra)
        {
            policy.ExtraStore.Add(candidate);
        }

        using var chain = new X509Chain { ChainPolicy = policy };
        try
        {
            bool built;
            try
            {
                built = chain.Build(certificate);
            }
            catch (CryptographicException)
            {
                // A certificate that the platform cannot process does not chain.
                return ChainProblems.Untrusted;
            }

            ChainProblems whole = ChainProblems.None;
            foreach (X509ChainStatus status in chain.ChainStatus)
            {
                whole |= Map(status.Status);
            }

            RevocationEvidence? usable = policy.RevocationMode == X509RevocationMode.NoCheck ? null : evidence;
            ChainProblems stated = ChainProblems.None;
            ChainProblems problems = ChainProblems.None;
            for (int i = 0; i < chain.ChainElements.Count; i++)
            {
                ChainProblems found = ChainProblems.None;
                foreach (X509ChainStatus status in chain.ChainElements[i].ChainElementStatus)
                {
                    found |= Map(status.Status);
                }

                stated |= found;
                if (usable is not null && i + 1 < chain.ChainElements.Count)
                {
                    found = usable.Check(chain.ChainElements[i].Certificate, chain.ChainElements[i + 1].Certificate, time, now ?? time) switch
                    {
                        RevocationStatus.Good => found & ~ChainProblems.RevocationUnknown,
                        RevocationStatus.Revoked => found | ChainProblems.Revoked,
                        _ => found,
                    };
                }

                problems |= found;
            }

            // The chain repeats what its certificates say, and there the values of the signature have settled what they could.
            problems |= whole & ~(stated & ChainProblems.RevocationUnknown);
            if ((!built && (whole | stated) == ChainProblems.None) || chain.ChainElements.Count > MaxChainLength)
            {
                problems |= ChainProblems.Untrusted;
            }

            return problems;
        }
        finally
        {
            foreach (X509ChainElement element in chain.ChainElements)
            {
                element.Certificate.Dispose();
            }
        }
    }

    private static ChainProblems Map(X509ChainStatusFlags flags)
    {
        ChainProblems problems = ChainProblems.None;
        if ((flags & TimeFlags) != 0)
        {
            problems |= ChainProblems.Expired;
        }

        if ((flags & RevokedFlags) != 0)
        {
            problems |= ChainProblems.Revoked;
        }

        if ((flags & RevocationUnknownFlags) != 0)
        {
            problems |= ChainProblems.RevocationUnknown;
        }

        if ((flags & ~(TimeFlags | RevokedFlags | RevocationUnknownFlags | IgnoredFlags)) != 0)
        {
            problems |= ChainProblems.Untrusted;
        }

        return problems;
    }

    private static DigitalSignature VerifySignature(
        OpcPackage package,
        LocatedSignature signature,
        VerificationOptions options,
        DateTimeOffset verificationTime,
        HashSet<PartName> structure,
        OperationScope scope)
    {
        var content = new SignedContent(
            SignatureKind.OpcXmlDsig,
            guard => ManifestReferenceVerifier.Verify(signature, guard, new PackagePartResolver(package), scope),
            manifest =>
            {
                List<string> covered = Covered(manifest);
                return (covered, Uncovered(package, structure, covered), OfficeSigningProfile.CoversDocument(package, structure, manifest));
            });
        return VerifyXml(content, signature, options, verificationTime, scope);
    }

    /// <summary>
    /// Verifies one XML signature: everything but the manifest, which names the signed content of its container (FR-SEC-119, FR-SEC-170).
    /// </summary>
    /// <param name="content">The kind of signature and how its container verifies the manifest and tells the coverage.</param>
    /// <param name="signature">The loaded signature.</param>
    /// <param name="options">The options.</param>
    /// <param name="verificationTime">The time of verification.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The signature and the outcome of its verification.</returns>
    internal static DigitalSignature VerifyXml(
        SignedContent content,
        LocatedSignature signature,
        VerificationOptions options,
        DateTimeOffset verificationTime,
        OperationScope scope)
    {
        PartName part = signature.Part;
        var problems = new ProblemList();
        var outcome = new Outcome();
        var guard = ReferenceGuard.Create(signature);
        List<X509Certificate2> keyInfo = ReadKeyInfoCertificates(guard.Signature);
        X509Certificate2? certificate = SelectSigner(keyInfo);
        try
        {
            ManifestVerification manifest = content.VerifyManifest(guard);
            SignedInfoVerification signedInfo = SignedInfoVerifier.Verify(signature, guard, certificate, scope, content.ExternalReference);
            OfficeObjectResult office = OfficeSignatureObject.Read(guard, signedInfo);
            XadesVerification xades = XadesVerifier.Verify(guard, signedInfo, certificate, TimestampCandidates(options.ChainPolicy, keyInfo), scope);
            SigningTimeInfo? signingTime = OfficeSignatureObject.ResolveSigningTime(xades, (content.ReadTime ?? OfficeSignatureObject.ReadPackageSignatureTime)(guard), signedInfo);

            if (guard.RejectsDocument)
            {
                outcome.Fail(problems, SignatureProblemKind.MalformedSignature);
            }

            bool signedObjectChanged = CheckSignedInfo(signedInfo, part, problems, outcome);
            CheckManifest(manifest, signedInfo, signedObjectChanged, problems, outcome);
            CheckSignatureValue(signedInfo.SignatureValue, certificate is null, problems, outcome);
            CheckXades(xades, signedObjectChanged, problems, outcome);
            CheckAlgorithms(signedInfo, manifest, xades, options.AllowSha1, scope, part, problems, outcome);
            if (certificate is null)
            {
                problems.Add(SignatureProblemKind.CertificateMissing);
                outcome.Unverifiable = true;
            }

            if (!outcome.Failed && !outcome.Unsupported && !outcome.Unverifiable && !(signedInfo.IsValid && manifest.IsValid))
            {
                // Every outcome that is not valid is mapped above; this keeps a signature that is not fully verified from ever reading as valid.
                outcome.Fail(problems, SignatureProblemKind.MalformedSignature);
            }

            TimestampInfo? timestamp = null;
            if (certificate is not null)
            {
                using RevocationEvidence evidence = xades.UnsignedSignatureProperties is { } unsigned ? XadesLongTerm.Read(unsigned) : new RevocationEvidence();
                List<X509Certificate2> others = Others(keyInfo, certificate);
                others.AddRange(evidence.Certificates);
                timestamp = EvaluateTimestamps(xades, options.ChainPolicy, verificationTime, [.. keyInfo, .. evidence.Certificates], evidence, problems);
                DateTimeOffset evaluationTime = timestamp is { IsTrusted: true } trusted ? trusted.Time : verificationTime;
                CheckChain(EvaluateChain(certificate, options.ChainPolicy, evaluationTime, others, evidence, verificationTime), problems, outcome);
            }

            (List<string> covered, List<string> uncovered, bool coversDocument) = content.Coverage(manifest);
            if (content.Kind is SignatureKind.BinaryXmlDsig or SignatureKind.OdfXmlDsig && !coversDocument)
            {
                // [MS-OFFCRYPTO] 2.5.2.4 requires every stream outside its exclusion list in the manifest, ODF 1.4 Part 2 every file of the package.
                outcome.Fail(problems, SignatureProblemKind.IncompleteCoverage);
            }

            SignatureProblem[] found = problems.ToArray();
            return new DigitalSignature(content.Kind, content.Kind == SignatureKind.OpcXmlDsig ? part : null, Resolve(outcome.Validity, found), found)
            {
                Certificate = certificate,
                SigningTime = signingTime is { IsSigned: true } time ? time.Time : null,
                Comments = content.ReadComments is { } readComments ? readComments(guard, signedInfo)
                    : office is { Status: OfficeObjectStatus.Found, IsSigned: true, Info: { } info } ? info.Comments : null,
                SignatureAlgorithm = signedInfo.SignatureMethodUri ?? string.Empty,
                DigestAlgorithm = DigestAlgorithmOf(manifest, office, signedInfo),
                CoveredParts = covered,
                UncoveredParts = uncovered,
                CoversDocument = coversDocument && signedInfo.IsValid && manifest.IsValid && !outcome.Failed,
                Timestamp = timestamp,
                XadesLevel = xades.Level,
            };
        }
        finally
        {
            foreach (X509Certificate2 other in keyInfo)
            {
                if (!ReferenceEquals(other, certificate))
                {
                    other.Dispose();
                }
            }
        }
    }

    /// <summary>
    /// Settles the validity of a signature from what the checks proposed and the problems that were found, so that a signature with a problem that
    /// means "do not trust" is never <see cref="SignatureValidity.Valid"/> (NFR-NFR-181, FR-SEC-119), whatever path found the problem.
    /// </summary>
    /// <remarks>
    /// Every problem kind has the weakest validity that it allows: the kinds that say a check failed (changed content, signature value, malformed
    /// or wrapped signature, certificate mismatch, untrusted, expired or revoked certificate, invalid time-stamp, incomplete coverage) allow only
    /// <see cref="SignatureValidity.Invalid"/>; an unsupported algorithm allows <see cref="SignatureValidity.Unsupported"/> at best; a missing
    /// certificate or unknown revocation status allows <see cref="SignatureValidity.Unverified"/> at best. Only a weak algorithm that the caller
    /// allowed (a rejected one is a failure) and a time-stamp that cannot be relied on leave a signature valid. A kind that is not listed here fails
    /// closed. The result is the less trustworthy of the proposed validity and that floor.
    /// </remarks>
    /// <param name="proposed">The validity that the checks decided.</param>
    /// <param name="problems">The problems found.</param>
    /// <returns>The validity to report.</returns>
    internal static SignatureValidity Resolve(SignatureValidity proposed, IReadOnlyList<SignatureProblem> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);
        SignatureValidity result = proposed;
        foreach (SignatureProblem problem in problems)
        {
            SignatureValidity floor = problem.Kind switch
            {
                SignatureProblemKind.WeakAlgorithm or SignatureProblemKind.TimestampUntrusted => SignatureValidity.Valid,
                SignatureProblemKind.CertificateMissing or SignatureProblemKind.RevocationUnknown => SignatureValidity.Unverified,
                SignatureProblemKind.UnsupportedAlgorithm => SignatureValidity.Unsupported,
                _ => SignatureValidity.Invalid,
            };
            if (Rank(floor) > Rank(result))
            {
                result = floor;
            }
        }

        return result;
    }

    /// <summary>
    /// Describes the status of a signature in the words that <c>DeckView</c>, reports and agent-facing results use: the validity, then the problems
    /// found. The words are those of the verifier, so no text says a signature is trusted or verified unless <see cref="SignatureValidity.Valid"/>
    /// says so (NFR-NFR-181).
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <returns><c>valid</c>, <c>invalid</c>, <c>unverified</c> or <c>unsupported</c>, followed by <c>: </c> and the problems when there are any.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="signature"/> is <see langword="null"/>.</exception>
    internal static string StatusText(DigitalSignature signature)
    {
        ArgumentNullException.ThrowIfNull(signature);
        string status = signature.Validity switch
        {
            SignatureValidity.Valid => "valid",
            SignatureValidity.Unverified => "unverified",
            SignatureValidity.Unsupported => "unsupported",
            _ => "invalid",
        };
        if (signature.Problems.Count == 0)
        {
            return status;
        }

        StringBuilder text = new StringBuilder(status).Append(':');
        for (int i = 0; i < signature.Problems.Count; i++)
        {
            text.Append(i == 0 ? " " : ", ").Append(signature.Problems[i].ToString());
        }

        return text.ToString();
    }

    // The order of the validities by how little they can be relied on: valid, unverified, unsupported, invalid.
    private static int Rank(SignatureValidity validity)
    {
        return validity switch
        {
            SignatureValidity.Valid => 0,
            SignatureValidity.Unverified => 1,
            SignatureValidity.Unsupported => 2,
            _ => 3,
        };
    }

    // SignedInfo and its references to the objects of the signature (section 6.3 step 3). Returns whether a signed object changed.
    private static bool CheckSignedInfo(SignedInfoVerification signedInfo, PartName part, ProblemList problems, Outcome outcome)
    {
        if (signedInfo.Status != SignedInfoStatus.Found)
        {
            outcome.Fail(problems, SignatureProblemKind.MalformedSignature);
            return false;
        }

        bool changed = false;
        foreach (SignedInfoReferenceResult reference in signedInfo.References)
        {
            if (reference.IsExternal)
            {
                // CheckManifest reports it with the name of the file; a failed one keeps SignedInfoVerification.IsValid false all the same.
                continue;
            }

            switch (reference.Status)
            {
                case SignedInfoReferenceStatus.Valid:
                    break;
                case SignedInfoReferenceStatus.DigestMismatch:
                    outcome.Fail(problems, SignatureProblemKind.ContentChanged, part);
                    changed = true;
                    break;
                case SignedInfoReferenceStatus.UnsupportedTransform:
                case SignedInfoReferenceStatus.UnsupportedDigestMethod:
                    outcome.Unsupport(problems);
                    break;
                default:
                    outcome.Fail(problems, SignatureProblemKind.MalformedSignature);
                    break;
            }
        }

        return changed;
    }

    // The package object and its manifest references (section 6.3 step 2).
    private static void CheckManifest(ManifestVerification manifest, SignedInfoVerification signedInfo, bool signedObjectChanged, ProblemList problems, Outcome outcome)
    {
        if (manifest.Status != ManifestStatus.Found || manifest.References.Count == 0)
        {
            outcome.Fail(problems, SignatureProblemKind.MalformedSignature);
            return;
        }

        // The manifest counts only when SignedInfo signs the package object; a changed object is already reported as changed content.
        if (manifest.PackageObject is { } packageObject && !signedInfo.Covers(packageObject) && !signedObjectChanged)
        {
            outcome.Fail(problems, SignatureProblemKind.MalformedSignature);
        }

        foreach (ManifestReferenceResult reference in manifest.References)
        {
            switch (reference.Status)
            {
                case ManifestReferenceStatus.Valid:
                    break;
                case ManifestReferenceStatus.DigestMismatch:
                case ManifestReferenceStatus.ContentNotWellFormed:
                    outcome.Fail(problems, SignatureProblemKind.ContentChanged, reference.EntryName ?? reference.Reference?.Part.Value);
                    break;
                case ManifestReferenceStatus.Unresolved when reference.ResolveError is PackageReferenceError.PartMissing or PackageReferenceError.ContentTypeMismatch:
                    // A signed part that is gone, or whose content type changed: the package changed after signing.
                    outcome.Fail(
                        problems,
                        SignatureProblemKind.ContentChanged,
                        reference.EntryName ?? (PackagePartResolver.TryParse(reference.Uri, out PackageReference named) == PackageReferenceError.None ? named.Part.Value : null));
                    break;
                case ManifestReferenceStatus.UnsupportedTransform:
                case ManifestReferenceStatus.UnsupportedDigestMethod:
                    outcome.Unsupport(problems);
                    break;
                default:
                    outcome.Fail(problems, SignatureProblemKind.MalformedSignature);
                    break;
            }
        }
    }

    // The signature value (section 6.3 step 4).
    private static void CheckSignatureValue(SignatureValueStatus value, bool certificateMissing, ProblemList problems, Outcome outcome)
    {
        switch (value)
        {
            case SignatureValueStatus.Valid:
                break;
            case SignatureValueStatus.Invalid:
            case SignatureValueStatus.KeyMismatch:
                outcome.Fail(problems, SignatureProblemKind.SignatureValueInvalid);
                break;
            case SignatureValueStatus.UnsupportedKey:
            case SignatureValueStatus.UnsupportedAlgorithm:
                outcome.Unsupport(problems);
                break;
            case SignatureValueStatus.NotChecked when certificateMissing:
                // Reported with the certificate (CertificateMissing).
                break;
            default:
                outcome.Fail(problems, SignatureProblemKind.MalformedSignature);
                break;
        }
    }

    // The XAdES qualifying properties (section 6.3 step 5). Time-stamps that do not verify are invalid; those that cannot be checked are not used.
    private static void CheckXades(XadesVerification xades, bool signedObjectChanged, ProblemList problems, Outcome outcome)
    {
        if (xades.Status == XadesStatus.None)
        {
            return;
        }

        if (xades.Status != XadesStatus.Found)
        {
            outcome.Fail(problems, SignatureProblemKind.MalformedSignature);
            return;
        }

        if (!xades.SignedPropertiesCovered && !signedObjectChanged)
        {
            outcome.Fail(problems, SignatureProblemKind.MalformedSignature);
        }

        switch (xades.CertificateDigest)
        {
            case CertificateDigestStatus.Mismatch:
                outcome.Fail(problems, SignatureProblemKind.CertificateMismatch);
                break;
            case CertificateDigestStatus.Missing:
            case CertificateDigestStatus.Malformed:
                outcome.Fail(problems, SignatureProblemKind.MalformedSignature);
                break;
            case CertificateDigestStatus.UnsupportedDigestMethod:
                outcome.Unsupport(problems);
                break;
            default:
                break;
        }

        if (xades.HasSigningTime && xades.SigningTime is null)
        {
            outcome.Fail(problems, SignatureProblemKind.MalformedSignature);
        }

        foreach (XadesTimestamp timestamp in (IEnumerable<XadesTimestamp>)[.. xades.SignatureTimestamps, .. xades.ArchiveTimestamps])
        {
            switch (timestamp.Status)
            {
                case TimestampStatus.Valid:
                    break;
                case TimestampStatus.ImprintMismatch:
                case TimestampStatus.SignatureInvalid:
                case TimestampStatus.Malformed:
                case TimestampStatus.TooLarge:
                    outcome.Fail(problems, SignatureProblemKind.TimestampInvalid);
                    break;
                default:
                    problems.Add(SignatureProblemKind.TimestampUntrusted);
                    break;
            }
        }
    }

    // The SHA-1 and unsupported-algorithm policy over every algorithm of the signature (FR-SEC-113, FR-SEC-114); reports PS3204 and PS3205.
    private static void CheckAlgorithms(
        SignedInfoVerification signedInfo,
        ManifestVerification manifest,
        XadesVerification xades,
        bool allowSha1,
        OperationScope scope,
        PartName part,
        ProblemList problems,
        Outcome outcome)
    {
        var uses = new List<AlgorithmUse>(signedInfo.Algorithms);
        foreach (ManifestReferenceResult reference in manifest.References)
        {
            if (reference.DigestMethod is { } digest)
            {
                uses.Add(SignatureAlgorithms.DigestUse(digest));
            }
        }

        uses.AddRange(xades.Algorithms);
        switch (SignatureAlgorithms.ApplyPolicy(uses, allowSha1, scope, part).Verdict)
        {
            case AlgorithmPolicyVerdict.Unsupported:
                outcome.Unsupport(problems);
                break;
            case AlgorithmPolicyVerdict.AcceptedWithSha1:
                problems.Add(SignatureProblemKind.WeakAlgorithm);
                break;
            case AlgorithmPolicyVerdict.RejectedSha1:
                outcome.Fail(problems, SignatureProblemKind.WeakAlgorithm);
                break;
            default:
                break;
        }
    }

    // The signature time-stamps that verified, each trusted when its authority chains under the policy; the earliest trusted one, else the first that verified,
    // is the one reported. An archive time-stamp covers what stands before it, so its authority is evaluated at the verification time, or at the time of a later
    // trusted one, and the authority of a signature time-stamp at the time of the first trusted archive time-stamp.
    private static TimestampInfo? EvaluateTimestamps(
        XadesVerification xades,
        X509ChainPolicy? policy,
        DateTimeOffset verificationTime,
        List<X509Certificate2> extra,
        RevocationEvidence evidence,
        ProblemList problems)
    {
        DateTimeOffset time = verificationTime;
        for (int i = xades.ArchiveTimestamps.Count - 1; i >= 0; i--)
        {
            if (Evaluate(xades.ArchiveTimestamps[i]) is { IsTrusted: true } archive && archive.Time < time)
            {
                time = archive.Time;
            }
        }

        TimestampInfo? trusted = null;
        TimestampInfo? first = null;
        foreach (XadesTimestamp timestamp in xades.SignatureTimestamps)
        {
            if (Evaluate(timestamp) is not { } info)
            {
                continue;
            }

            first ??= info;
            if (info.IsTrusted && (trusted is null || info.Time < trusted.Time))
            {
                trusted = info;
            }
        }

        return trusted ?? first;

        TimestampInfo? Evaluate(XadesTimestamp timestamp)
        {
            if (timestamp is not { IsValid: true, Time: { } stamped, Hash: { } hash })
            {
                return null;
            }

            bool isTrusted = false;
            if (timestamp.SignerCertificate is { } authority)
            {
                var intermediates = new List<X509Certificate2>(extra);
                if (timestamp.TokenCertificates is { } carried)
                {
                    intermediates.AddRange(carried);
                }

                isTrusted = EvaluateChain(authority, policy, time, intermediates, evidence, verificationTime) == ChainProblems.None;
            }

            if (!isTrusted)
            {
                problems.Add(SignatureProblemKind.TimestampUntrusted);
            }

            return new TimestampInfo(stamped, hash, timestamp.SignerCertificate, isTrusted);
        }
    }

    internal static void CheckChain(ChainProblems chain, ProblemList problems, Outcome outcome)
    {
        if ((chain & ChainProblems.Untrusted) != 0)
        {
            outcome.Fail(problems, SignatureProblemKind.CertificateUntrusted);
        }

        if ((chain & ChainProblems.Expired) != 0)
        {
            outcome.Fail(problems, SignatureProblemKind.CertificateExpired);
        }

        if ((chain & ChainProblems.Revoked) != 0)
        {
            outcome.Fail(problems, SignatureProblemKind.CertificateRevoked);
        }

        if ((chain & ChainProblems.RevocationUnknown) != 0)
        {
            problems.Add(SignatureProblemKind.RevocationUnknown);
            outcome.Unverifiable = true;
        }
    }

    // The candidates for the certificate of a time-stamping authority whose token does not carry it: what the caller supplied and the KeyInfo.
    private static X509Certificate2Collection TimestampCandidates(X509ChainPolicy? policy, List<X509Certificate2> keyInfo)
    {
        var candidates = new X509Certificate2Collection();
        if (policy is not null)
        {
            candidates.AddRange(policy.ExtraStore);
            candidates.AddRange(policy.CustomTrustStore);
        }

        foreach (X509Certificate2 certificate in keyInfo)
        {
            candidates.Add(certificate);
        }

        return candidates;
    }

    // KeyInfo/X509Data/X509Certificate (FR-SEC-115). KeyInfo is the child element of the Signature that follows SignedInfo and SignatureValue
    // (XML-DSig: SignedInfo, SignatureValue, KeyInfo?, Object*); a KeyInfo anywhere else is not the one of this signature.
    private static List<X509Certificate2> ReadKeyInfoCertificates(XmlElement signature)
    {
        var certificates = new List<X509Certificate2>();
        XmlElement? keyInfo = null;
        int position = 0;
        for (XmlNode? child = signature.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is not XmlElement element)
            {
                continue;
            }

            if (position++ == 2)
            {
                keyInfo = ManifestReferenceVerifier.IsDsig(element, "KeyInfo") ? element : null;
                break;
            }
        }

        if (keyInfo is null)
        {
            return certificates;
        }

        for (XmlNode? data = keyInfo.FirstChild; data is not null; data = data.NextSibling)
        {
            if (!ManifestReferenceVerifier.IsDsig(data, "X509Data"))
            {
                continue;
            }

            for (XmlNode? item = data.FirstChild; item is not null; item = item.NextSibling)
            {
                if (certificates.Count == MaxKeyInfoCertificates)
                {
                    return certificates;
                }

                if (ManifestReferenceVerifier.IsDsig(item, "X509Certificate") && ReadCertificate((XmlElement)item) is { } certificate)
                {
                    certificates.Add(certificate);
                }
            }
        }

        return certificates;
    }

    private static X509Certificate2? ReadCertificate(XmlElement element)
    {
        for (XmlNode? child = element.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child.NodeType == XmlNodeType.Element)
            {
                return null;
            }
        }

        string text = element.InnerText;
        if (text.Length > MaxCertificateChars)
        {
            return null;
        }

        byte[] buffer = new byte[(text.Length / 4 * 3) + 3];
        if (!Convert.TryFromBase64String(text, buffer, out int written) || written == 0 || written > MaxCertificateBytes)
        {
            return null;
        }

        try
        {
            return X509CertificateLoader.LoadCertificate(buffer.AsSpan(0, written));
        }
        catch (CryptographicException)
        {
            // Not a certificate that the platform can read: as if it were absent.
            return null;
        }
    }

    // The leaf: the first certificate that issues none of the others; the first one when they issue each other in a cycle.
    private static X509Certificate2? SelectSigner(List<X509Certificate2> certificates)
    {
        foreach (X509Certificate2 candidate in certificates)
        {
            bool issuesAnother = false;
            foreach (X509Certificate2 other in certificates)
            {
                if (!ReferenceEquals(other, candidate)
                    && !other.SubjectName.RawData.AsSpan().SequenceEqual(other.IssuerName.RawData)
                    && other.IssuerName.RawData.AsSpan().SequenceEqual(candidate.SubjectName.RawData))
                {
                    issuesAnother = true;
                    break;
                }
            }

            if (!issuesAnother)
            {
                return candidate;
            }
        }

        return certificates.Count > 0 ? certificates[0] : null;
    }

    private static List<X509Certificate2> Others(List<X509Certificate2> certificates, X509Certificate2 signer)
    {
        var others = new List<X509Certificate2>(certificates.Count);
        foreach (X509Certificate2 certificate in certificates)
        {
            if (!ReferenceEquals(certificate, signer))
            {
                others.Add(certificate);
            }
        }

        return others;
    }

    // The digest of the signed parts: the method of the manifest references, else the one the Office object declares, else that of SignedInfo.
    private static string DigestAlgorithmOf(ManifestVerification manifest, OfficeObjectResult office, SignedInfoVerification signedInfo)
    {
        foreach (ManifestReferenceResult reference in manifest.References)
        {
            if (reference.DigestMethod is { } digest)
            {
                return digest;
            }
        }

        if (office.Info?.ManifestHashAlgorithm is { Length: > 0 } declared)
        {
            return declared.Trim();
        }

        foreach (SignedInfoReferenceResult reference in signedInfo.References)
        {
            if (reference.DigestMethod is { } digest)
            {
                return digest;
            }
        }

        return string.Empty;
    }

    private static List<string> Covered(ManifestVerification manifest)
    {
        var covered = new List<string>();
        var seen = new HashSet<PartName>();
        foreach (PartName part in manifest.VerifiedParts)
        {
            if (seen.Add(part))
            {
                covered.Add(part.Value);
            }
        }

        return covered;
    }

    // The parts of the package, in package order, that no verified reference covers; the signature structure is not content to cover.
    private static List<string> Uncovered(OpcPackage package, HashSet<PartName> structure, List<string> covered)
    {
        var coveredParts = new HashSet<PartName>();
        foreach (string name in covered)
        {
            coveredParts.Add(PartName.Parse(name));
        }

        var uncovered = new List<string>();
        foreach (OpcPart part in package.Parts)
        {
            if (!structure.Contains(part.Name) && !coveredParts.Contains(part.Name))
            {
                uncovered.Add(part.Name.Value);
            }
        }

        return uncovered;
    }

    /// <summary>Gets the parts of the signature structure: the origin, the signatures and their certificates.</summary>
    /// <param name="package">The package.</param>
    /// <param name="located">The signatures that were located in it.</param>
    /// <returns>The parts.</returns>
    internal static HashSet<PartName> StructureParts(OpcPackage package, LocatedSignatures located)
    {
        var structure = new HashSet<PartName>(package.Signatures.StructureParts);
        if (located.OriginPart is { } origin)
        {
            structure.Add(origin);
        }

        foreach (LocatedSignature signature in located.Signatures)
        {
            structure.Add(signature.Part);
            foreach (PartName certificate in signature.CertificateParts)
            {
                structure.Add(certificate);
            }
        }

        return structure;
    }

    // The problems of one signature, each kind and part once, in the order found.
    /// <summary>What a container of XML signatures knows: the kind, the verification of the manifest and the coverage.</summary>
    internal sealed record SignedContent(
        SignatureKind Kind,
        Func<ReferenceGuard, ManifestVerification> VerifyManifest,
        Func<ManifestVerification, (List<string> Covered, List<string> Uncovered, bool CoversDocument)> Coverage)
    {
        /// <summary>Gets what gives the outcome of a <c>SignedInfo</c> reference to a file of the container, or <see langword="null"/> when only objects of the signature may be referred to.</summary>
        internal Func<XmlElement, SignedInfoReferenceResult?>? ExternalReference { get; init; }

        /// <summary>Gets what reads the signing time of the container outside XAdES, or <see langword="null"/> for the package object of OPC.</summary>
        internal Func<ReferenceGuard, PackageSignatureTime?>? ReadTime { get; init; }

        /// <summary>Gets what reads the comment that the signature covers, or <see langword="null"/> for the Office object.</summary>
        internal Func<ReferenceGuard, SignedInfoVerification, string?>? ReadComments { get; init; }
    }

    internal sealed class ProblemList
    {
        private readonly List<SignatureProblem> _problems = [];

        internal void Add(SignatureProblemKind kind, PartName? part = null)
        {
            Add(kind, part?.Value);
        }

        internal void Add(SignatureProblemKind kind, string? name)
        {
            foreach (SignatureProblem problem in _problems)
            {
                if (problem.Kind == kind && string.Equals(problem.Part, name, StringComparison.Ordinal))
                {
                    return;
                }
            }

            _problems.Add(new SignatureProblem(kind, name));
        }

        internal SignatureProblem[] ToArray()
        {
            return [.. _problems];
        }
    }

    // What the checks decided, from which the validity follows: a failure wins over an unsupported algorithm, which wins over what cannot be checked.
    internal sealed class Outcome
    {
        internal bool Failed { get; private set; }

        internal bool Unsupported { get; private set; }

        internal bool Unverifiable { get; set; }

        internal SignatureValidity Validity => Failed ? SignatureValidity.Invalid
            : Unsupported ? SignatureValidity.Unsupported
            : Unverifiable ? SignatureValidity.Unverified
            : SignatureValidity.Valid;

        internal void Fail(ProblemList problems, SignatureProblemKind kind, PartName? part = null)
        {
            Fail(problems, kind, part?.Value);
        }

        internal void Fail(ProblemList problems, SignatureProblemKind kind, string? name)
        {
            Failed = true;
            problems.Add(kind, name);
        }

        internal void Unsupport(ProblemList problems)
        {
            Unsupported = true;
            problems.Add(SignatureProblemKind.UnsupportedAlgorithm);
        }
    }
}
