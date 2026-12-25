// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>Whether the XAdES qualifying properties of a signature were found in place (FR-SEC-118).</summary>
internal enum XadesStatus
{
    /// <summary>The signature has no <c>QualifyingProperties</c>: it is a plain XML-DSig signature, with no XAdES level.</summary>
    None,

    /// <summary>Exactly one <c>QualifyingProperties</c>, a child of an <c>Object</c> child of the <c>Signature</c>, with exactly one <c>SignedProperties</c>.</summary>
    Found,

    /// <summary>More than one <c>QualifyingProperties</c> or <c>SignedProperties</c> in the signature: which one is signed is ambiguous (a wrapping attack).</summary>
    Duplicated,

    /// <summary>The <c>QualifyingProperties</c> is not a child of an <c>Object</c> child of the <c>Signature</c>, or has no <c>SignedProperties</c> child.</summary>
    Misplaced,

    /// <summary>The <c>Target</c> of <c>QualifyingProperties</c> is not <c>#</c> followed by the <c>Id</c> of the <c>Signature</c>.</summary>
    TargetMismatch,
}

/// <summary>The outcome of the signing-certificate digest of the XAdES signed properties.</summary>
internal enum CertificateDigestStatus
{
    /// <summary>Each of <c>SigningCertificate</c> and <c>SigningCertificateV2</c> that is present has a <c>Cert</c> with the digest of the signing certificate.</summary>
    Matches,

    /// <summary>No <c>Cert</c> of one of the elements has the digest of the signing certificate.</summary>
    Mismatch,

    /// <summary>The signed properties have neither <c>SigningCertificate</c> nor <c>SigningCertificateV2</c>.</summary>
    Missing,

    /// <summary>No <c>Cert</c> matched, and at least one uses a digest the verifier does not compute.</summary>
    UnsupportedDigestMethod,

    /// <summary>An element occurs twice, a <c>Cert</c> is not in the form of XAdES, or there are more than <see cref="XadesVerifier.MaxCertificates"/>.</summary>
    Malformed,

    /// <summary>No signing certificate was given, so the digests were not compared.</summary>
    NotChecked,
}

/// <summary>The outcome of one <c>SignatureTimeStamp</c>, or of a token of an <c>ArchiveTimeStamp</c> (FR-SEC-118, RFC 3161).</summary>
internal enum TimestampStatus
{
    /// <summary>The token is a well-formed RFC 3161 token whose message imprint is the digest of what the time-stamp covers and whose signature verifies.</summary>
    Valid,

    /// <summary>The message imprint is not the digest of what the time-stamp covers: the token is for something else, or the signature changed since.</summary>
    ImprintMismatch,

    /// <summary>The CMS signature of the token does not verify with the certificate of the time-stamping authority.</summary>
    SignatureInvalid,

    /// <summary>The token carries no certificate of the time-stamping authority and the caller gave none, so its signature cannot be checked.</summary>
    SignerCertificateMissing,

    /// <summary>The element is not in the form of XAdES, the text is not Base64, or the bytes are not exactly one DER time-stamp token.</summary>
    Malformed,

    /// <summary>The token is larger than <see cref="XadesVerifier.MaxTimestampTokenBytes"/> (FR-SEC-230).</summary>
    TooLarge,

    /// <summary>The token uses a hash, a canonicalization or an encoding the verifier does not apply, is an <c>XMLTimeStamp</c>, or says itself what it covers.</summary>
    Unsupported,

    /// <summary>The signature has more than <see cref="XadesVerifier.MaxTimestamps"/> time-stamps; this one was not checked.</summary>
    NotChecked,
}

/// <summary>The outcome of one time-stamp token.</summary>
/// <param name="Status">The outcome.</param>
internal sealed record XadesTimestamp(TimestampStatus Status)
{
    /// <summary>Gets the time of the token (<c>genTime</c>), when it was decoded.</summary>
    internal DateTimeOffset? Time { get; init; }

    /// <summary>Gets the hash of the message imprint, when it was decoded and is supported.</summary>
    internal HashAlgorithmName? Hash { get; init; }

    /// <summary>Gets the certificate of the time-stamping authority that signed the token, when the signature verified.</summary>
    internal X509Certificate2? SignerCertificate { get; init; }

    /// <summary>
    /// Gets the certificates that the token carries, when its signature verified: the intermediates of the time-stamping authority that chain
    /// evaluation may need (FR-SEC-115, FR-SEC-121). They are untrusted; trust comes only from the caller's policy.
    /// </summary>
    internal X509Certificate2Collection? TokenCertificates { get; init; }

    /// <summary>Gets a value indicating whether the time-stamp verified.</summary>
    internal bool IsValid => Status == TimestampStatus.Valid;
}

/// <summary>The outcome of the XAdES qualifying properties of one signature (FR-SEC-117, FR-SEC-118).</summary>
/// <param name="Status">Whether the properties were found in place.</param>
internal sealed record XadesVerification(XadesStatus Status)
{
    /// <summary>Gets the <c>SignedProperties</c> element, when found.</summary>
    internal XmlElement? SignedProperties { get; init; }

    /// <summary>Gets a value indicating whether a reference of <c>SignedInfo</c> names the <c>SignedProperties</c> and its digest verified.</summary>
    internal bool SignedPropertiesCovered { get; init; }

    /// <summary>Gets a value indicating whether that reference has the <c>Type</c> of XAdES signed properties.</summary>
    internal bool SignedPropertiesTyped { get; init; }

    /// <summary>Gets the <c>SigningTime</c>, when present and a valid <c>xs:dateTime</c>.</summary>
    internal DateTimeOffset? SigningTime { get; init; }

    /// <summary>Gets a value indicating whether a <c>SigningTime</c> element is present (whether or not its text is a valid time).</summary>
    internal bool HasSigningTime { get; init; }

    /// <summary>Gets the outcome of the signing-certificate digest.</summary>
    internal CertificateDigestStatus CertificateDigest { get; init; } = CertificateDigestStatus.Missing;

    /// <summary>Gets a value indicating whether the certificate reference is <c>SigningCertificateV2</c> (EN 319 132-1) rather than <c>SigningCertificate</c>.</summary>
    internal bool IsSigningCertificateV2 { get; init; }

    /// <summary>Gets the outcome of each <c>SignatureTimeStamp</c>, in document order.</summary>
    internal IReadOnlyList<XadesTimestamp> SignatureTimestamps { get; init; } = [];

    /// <summary>Gets a value indicating whether the unsigned properties hold <c>CertificateValues</c>.</summary>
    internal bool HasCertificateValues { get; init; }

    /// <summary>Gets a value indicating whether the unsigned properties hold <c>RevocationValues</c>.</summary>
    internal bool HasRevocationValues { get; init; }

    /// <summary>Gets the outcome of each token of each XAdES 1.4.1 <c>ArchiveTimeStamp</c>, in document order.</summary>
    internal IReadOnlyList<XadesTimestamp> ArchiveTimestamps { get; init; } = [];

    /// <summary>Gets a value indicating whether the unsigned properties hold an XAdES 1.4.1 <c>ArchiveTimeStamp</c>.</summary>
    internal bool HasArchiveTimestamp => ArchiveTimestamps.Count > 0;

    /// <summary>Gets the <c>UnsignedSignatureProperties</c> element, when present; <see cref="XadesLongTerm.Read"/> reads the values in it.</summary>
    internal XmlElement? UnsignedSignatureProperties { get; init; }

    /// <summary>Gets the detected baseline level (ETSI EN 319 132-1), or <see langword="null"/> when the signature is not a covered B-B signature.</summary>
    internal XadesLevel? Level { get; init; }

    /// <summary>Gets the algorithms of the properties, for <see cref="SignatureAlgorithms.ApplyPolicy"/>: certificate digests and time-stamp hashes.</summary>
    internal IReadOnlyList<AlgorithmUse> Algorithms { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the properties verified: found, covered by <c>SignedInfo</c>, the signing-certificate digest matches, the
    /// signing time (when present) is valid, and every time-stamp verified.
    /// </summary>
    internal bool IsValid
    {
        get
        {
            if (Status != XadesStatus.Found || !SignedPropertiesCovered || CertificateDigest != CertificateDigestStatus.Matches || (HasSigningTime && SigningTime is null))
            {
                return false;
            }

            foreach (XadesTimestamp timestamp in (IEnumerable<XadesTimestamp>)[.. SignatureTimestamps, .. ArchiveTimestamps])
            {
                if (!timestamp.IsValid)
                {
                    return false;
                }
            }

            return true;
        }
    }
}

/// <summary>
/// Verifies the XAdES qualifying properties of an OPC signature (spec 32 section 6.3 step 5, FR-SEC-117, FR-SEC-118; ETSI EN 319 132-1; XAdES
/// namespace <c>http://uri.etsi.org/01903/v1.3.2#</c>): signed properties referenced from <c>SignedInfo</c>, the signing-certificate digests, the
/// signing time, the signature time-stamps as RFC 3161 tokens, and the baseline level.
/// </summary>
/// <remarks>
/// <para>
/// The properties are found as wrapping-safe as the rest of the signature: there must be exactly one <c>QualifyingProperties</c> in the whole signature,
/// a child of an <c>Object</c> child of the <c>Signature</c>, whose <c>Target</c> names the signature, with exactly one <c>SignedProperties</c>; and
/// they count only when a verified reference of <c>SignedInfo</c> names that very <c>SignedProperties</c> element (<see cref="SignedInfoVerification"/>).
/// </para>
/// <para>
/// <c>SigningCertificateV2</c> (EN 319 132-1) and the older <c>SigningCertificate</c> list <c>Cert</c> elements; one of them must carry the digest of
/// the DER encoding of the signing certificate. A signature may hold both (the schema of EN 319 132-1 allows it; its baseline signatures, clause 6.3,
/// have only the first), and then both must name the certificate. The digest is compared in constant time; SHA-1 digests are verified and reported to
/// the policy. <c>IssuerSerial</c> is a hint and is not compared: the digest binds the certificate.
/// </para>
/// <para>
/// Each <c>SignatureTimeStamp</c> holds one <c>EncapsulatedTimeStamp</c>: Base64 of a DER RFC 3161 token at most 64 KiB (FR-SEC-230), whose message
/// imprint must be the digest of the <c>SignatureValue</c> element canonicalized with the <c>CanonicalizationMethod</c> of the time-stamp (inclusive
/// C14N 1.0 when absent), and whose CMS signature must verify with the certificate of the time-stamping authority, taken from the token or from
/// certificates the caller gives. Whether that authority is trusted is chain evaluation (FR-SEC-115); nothing is fetched (FR-SEC-121).
/// </para>
/// <para>
/// An <c>ArchiveTimeStamp</c> holds tokens of the same kind over the whole signature with its earlier unsigned properties (<see cref="ArchiveTimestamp"/>). One
/// that lists what it covers with <c>Include</c> elements, or that covers a file outside the signature, is not checked and gives no trust.
/// </para>
/// <para>
/// The level is B-B for covered signed properties with a signing certificate and a signing time, B-T with at least one signature time-stamp, B-LT when
/// the unsigned properties also hold certificate and revocation values, and B-LTA with an archive time-stamp. It describes what the signature holds;
/// <see cref="XadesVerification.IsValid"/> says whether it verified.
/// </para>
/// </remarks>
internal static class XadesVerifier
{
    /// <summary>The XAdES 1.3.2 namespace, which EN 319 132-1 keeps for the baseline elements.</summary>
    internal const string Xades132Namespace = "http://uri.etsi.org/01903/v1.3.2#";

    /// <summary>The XAdES 1.4.1 namespace of the archive time-stamp.</summary>
    internal const string Xades141Namespace = "http://uri.etsi.org/01903/v1.4.1#";

    /// <summary>The <c>Type</c> of a reference to signed properties.</summary>
    internal const string SignedPropertiesType = "http://uri.etsi.org/01903#SignedProperties";

    /// <summary>The DER encoding of an <c>EncapsulatedTimeStamp</c>, the default.</summary>
    internal const string DerEncoding = "http://uri.etsi.org/01903/v1.2.2#DER";

    /// <summary>The most bytes of one time-stamp token (FR-SEC-230).</summary>
    internal const int MaxTimestampTokenBytes = SecurityLimits.MaxTimestampTokenBytes;

    /// <summary>The most <c>Cert</c> elements of the signing-certificate property, the certificate-chain bound of FR-SEC-230.</summary>
    internal const int MaxCertificates = 16;

    /// <summary>The most signature time-stamps that are checked; more are <see cref="TimestampStatus.NotChecked"/>.</summary>
    internal const int MaxTimestamps = 16;

    // Base64 of 64 KiB is 87,384 characters; the rest is room for white space.
    private const int MaxTimestampChars = 128 * 1024;

    private const string Sha1Oid = "1.3.14.3.2.26";
    private const string Sha256Oid = "2.16.840.1.101.3.4.2.1";
    private const string Sha384Oid = "2.16.840.1.101.3.4.2.2";
    private const string Sha512Oid = "2.16.840.1.101.3.4.2.3";

    /// <summary>Verifies the qualifying properties of a signature.</summary>
    /// <param name="guard">The guard of the signature.</param>
    /// <param name="signedInfo">The outcome of <see cref="SignedInfoVerifier.Verify"/> for the same signature.</param>
    /// <param name="certificate">The signing certificate, or <see langword="null"/> to leave the certificate digest unchecked.</param>
    /// <param name="extraCertificates">Certificates of time-stamping authorities that the caller gives, or <see langword="null"/>.</param>
    /// <param name="scope">The operation: cancellation.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="guard"/>, <paramref name="signedInfo"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static XadesVerification Verify(
        ReferenceGuard guard,
        SignedInfoVerification signedInfo,
        X509Certificate2? certificate,
        X509Certificate2Collection? extraCertificates,
        OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(signedInfo);
        ArgumentNullException.ThrowIfNull(scope);
        scope.Cancellation.ThrowIfCancellationRequested();

        XmlElement signature = guard.Signature;
        XadesStatus status = FindQualifyingProperties(guard, out XmlElement? qualifying, out XmlElement? signedProperties);
        if (status != XadesStatus.Found)
        {
            return new XadesVerification(status);
        }

        var algorithms = new List<AlgorithmUse>();
        SignedInfoReferenceResult? reference = signedInfo.VerifiedReferenceTo(signedProperties!);
        XmlElement? signatureProperties = Child(signedProperties!, Xades132Namespace, "SignedSignatureProperties");
        XmlElement? signingTimeElement = signatureProperties is null ? null : Child(signatureProperties, Xades132Namespace, "SigningTime");
        bool v2 = false;
        CertificateDigestStatus digest = CertificateDigestStatus.Missing;
        if (signatureProperties is not null)
        {
            digest = CheckSigningCertificate(signatureProperties, certificate, algorithms, out v2);
        }

        XmlElement? unsigned = Child(qualifying!, Xades132Namespace, "UnsignedProperties") is { } unsignedProperties
            ? Child(unsignedProperties, Xades132Namespace, "UnsignedSignatureProperties")
            : null;
        var timestamps = new List<XadesTimestamp>();
        bool certificateValues = false;
        bool revocationValues = false;
        var archives = new List<XadesTimestamp>();
        if (unsigned is not null)
        {
            XmlElement signatureValue = SignatureValueOf(signature);
            for (XmlNode? child = unsigned.FirstChild; child is not null; child = child.NextSibling)
            {
                if (child is not XmlElement element)
                {
                    continue;
                }

                if (Is(element, Xades132Namespace, "SignatureTimeStamp"))
                {
                    scope.Cancellation.ThrowIfCancellationRequested();
                    if (timestamps.Count < MaxTimestamps)
                    {
                        // Clause 6.3 requirement n: only one token in each.
                        List<XadesTimestamp> found = CheckTimestamp(
                            element,
                            (canonicalization, hash) => hash.HashData(canonicalization.CanonicalizeElement(signatureValue, canonicalization.WithComments, prefixList: null)),
                            extraCertificates,
                            algorithms);
                        timestamps.Add(found.Count == 1 ? found[0] : new XadesTimestamp(TimestampStatus.Malformed));
                    }
                    else
                    {
                        timestamps.Add(new XadesTimestamp(TimestampStatus.NotChecked));
                    }
                }
                else if (Is(element, Xades132Namespace, "CertificateValues"))
                {
                    certificateValues = true;
                }
                else if (Is(element, Xades132Namespace, "RevocationValues"))
                {
                    revocationValues = true;
                }
                else if (Is(element, Xades141Namespace, ArchiveTimestamp.ElementName))
                {
                    scope.Cancellation.ThrowIfCancellationRequested();
                    if (archives.Count >= MaxTimestamps)
                    {
                        archives.Add(new XadesTimestamp(TimestampStatus.NotChecked));
                        continue;
                    }

                    List<ArchiveTimestamp.SignedElement>? references = SignedElements(signedInfo);
                    archives.AddRange(references is null
                        ? [new XadesTimestamp(TimestampStatus.Unsupported)]
                        : CheckTimestamp(
                            element,
                            (canonicalization, hash) => ArchiveTimestamp.ComputeImprint(signature, unsigned, element, references, canonicalization, hash),
                            extraCertificates,
                            algorithms));
                }
            }
        }

        bool covered = reference is not null;
        DateTimeOffset? signingTime = signingTimeElement is null ? null : ReadDateTime(signingTimeElement);
        bool hasCertificateReference = digest != CertificateDigestStatus.Missing;
        XadesLevel? level = null;
        if (covered && hasCertificateReference && signingTimeElement is not null)
        {
            level = timestamps.Count == 0 ? XadesLevel.BaselineB
                : !(certificateValues && revocationValues) ? XadesLevel.BaselineT
                : archives.Count > 0 ? XadesLevel.BaselineLTA
                : XadesLevel.BaselineLT;
        }

        return new XadesVerification(XadesStatus.Found)
        {
            SignedProperties = signedProperties,
            SignedPropertiesCovered = covered,
            SignedPropertiesTyped = reference is { Type: SignedPropertiesType },
            HasSigningTime = signingTimeElement is not null,
            SigningTime = signingTime,
            CertificateDigest = digest,
            IsSigningCertificateV2 = v2,
            SignatureTimestamps = timestamps,
            HasCertificateValues = certificateValues,
            HasRevocationValues = revocationValues,
            ArchiveTimestamps = archives,
            UnsignedSignatureProperties = unsigned,
            Level = level,
            Algorithms = algorithms,
        };
    }

    // Exactly one QualifyingProperties in the whole signature, a child of an Object child of the Signature, targeting the signature, with exactly one
    // SignedProperties child and no other SignedProperties anywhere.
    private static XadesStatus FindQualifyingProperties(ReferenceGuard guard, out XmlElement? qualifying, out XmlElement? signedProperties)
    {
        qualifying = null;
        signedProperties = null;
        XmlElement signature = guard.Signature;
        List<XmlElement> all = Descendants(signature, Xades132Namespace, "QualifyingProperties");
        if (all.Count == 0)
        {
            return XadesStatus.None;
        }

        List<XmlElement> signed = Descendants(signature, Xades132Namespace, "SignedProperties");
        if (all.Count > 1 || signed.Count > 1)
        {
            return XadesStatus.Duplicated;
        }

        XmlElement candidate = all[0];
        if (candidate.ParentNode is not XmlElement parent || !guard.IsSignatureObject(parent) || signed.Count == 0 || !ReferenceEquals(signed[0].ParentNode, candidate))
        {
            return XadesStatus.Misplaced;
        }

        string? signatureId = signature.GetAttributeNode("Id")?.Value;
        string? target = candidate.GetAttributeNode("Target")?.Value;
        if (signatureId is null || !string.Equals(target, "#" + signatureId, StringComparison.Ordinal))
        {
            return XadesStatus.TargetMismatch;
        }

        qualifying = candidate;
        signedProperties = signed[0];
        return XadesStatus.Found;
    }

    private static CertificateDigestStatus CheckSigningCertificate(XmlElement signatureProperties, X509Certificate2? certificate, List<AlgorithmUse> algorithms, out bool v2)
    {
        XmlElement? v1Element = null;
        XmlElement? v2Element = null;
        bool twice = false;
        for (XmlNode? child = signatureProperties.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is not XmlElement element)
            {
                continue;
            }

            if (Is(element, Xades132Namespace, "SigningCertificate"))
            {
                twice |= v1Element is not null;
                v1Element = element;
            }
            else if (Is(element, Xades132Namespace, "SigningCertificateV2"))
            {
                twice |= v2Element is not null;
                v2Element = element;
            }
        }

        v2 = v2Element is not null;
        if (twice)
        {
            return CertificateDigestStatus.Malformed;
        }

        CertificateDigestStatus? first = v1Element is null ? null : CheckCertificateList(v1Element, certificate, algorithms);
        CertificateDigestStatus? second = v2Element is null ? null : CheckCertificateList(v2Element, certificate, algorithms);
        return (first, second) switch
        {
            (null, null) => CertificateDigestStatus.Missing,
            (null, { } only) => only,
            ({ } only, null) => only,
            (CertificateDigestStatus.Malformed, _) or (_, CertificateDigestStatus.Malformed) => CertificateDigestStatus.Malformed,
            (CertificateDigestStatus.Mismatch, _) or (_, CertificateDigestStatus.Mismatch) => CertificateDigestStatus.Mismatch,
            ({ } one, { } other) => one == CertificateDigestStatus.Matches ? other : one,
        };
    }

    private static CertificateDigestStatus CheckCertificateList(XmlElement list, X509Certificate2? certificate, List<AlgorithmUse> algorithms)
    {
        var certs = new List<(DigestAlgorithm? Digest, byte[]? Value)>();
        for (XmlNode? child = list.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is not XmlElement cert)
            {
                if (child.NodeType is XmlNodeType.Text or XmlNodeType.CDATA && !string.IsNullOrWhiteSpace(child.Value))
                {
                    return CertificateDigestStatus.Malformed;
                }

                continue;
            }

            if (!Is(cert, Xades132Namespace, "Cert") || certs.Count == MaxCertificates
                || Child(cert, Xades132Namespace, "CertDigest") is not { } certDigest
                || !TryReadCertDigest(certDigest, out string? method, out XmlElement? value))
            {
                return CertificateDigestStatus.Malformed;
            }

            algorithms.Add(SignatureAlgorithms.DigestUse(method!));
            if (SignatureAlgorithms.TryGetDigest(method, out DigestAlgorithm? digest))
            {
                byte[]? expected = ManifestReferenceVerifier.ReadDigestValue(value!, digest!.SizeInBytes);
                if (expected is null)
                {
                    return CertificateDigestStatus.Malformed;
                }

                certs.Add((digest, expected));
            }
            else
            {
                certs.Add((null, null));
            }
        }

        if (certs.Count == 0)
        {
            return CertificateDigestStatus.Malformed;
        }

        if (certificate is null)
        {
            return CertificateDigestStatus.NotChecked;
        }

        bool unsupported = false;
        foreach ((DigestAlgorithm? digest, byte[]? expected) in certs)
        {
            if (digest is null)
            {
                unsupported = true;
            }
            else if (CryptographicOperations.FixedTimeEquals(digest.HashData(certificate.RawData), expected))
            {
                return CertificateDigestStatus.Matches;
            }
        }

        return unsupported ? CertificateDigestStatus.UnsupportedDigestMethod : CertificateDigestStatus.Mismatch;
    }

    // CertDigest = ds:DigestMethod, ds:DigestValue.
    private static bool TryReadCertDigest(XmlElement certDigest, out string? method, out XmlElement? value)
    {
        method = null;
        value = null;
        XmlElement? methodElement = null;
        for (XmlNode? child = certDigest.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is not XmlElement element)
            {
                if (child.NodeType is XmlNodeType.Text or XmlNodeType.CDATA && !string.IsNullOrWhiteSpace(child.Value))
                {
                    return false;
                }

                continue;
            }

            if (methodElement is null && ManifestReferenceVerifier.IsDsig(element, "DigestMethod"))
            {
                methodElement = element;
            }
            else if (methodElement is not null && value is null && ManifestReferenceVerifier.IsDsig(element, "DigestValue"))
            {
                value = element;
            }
            else
            {
                return false;
            }
        }

        method = methodElement?.GetAttributeNode("Algorithm")?.Value;
        return method is not null && value is not null;
    }

    // What the references of SignedInfo refer to, or null when one of them is not resolved or stands outside the signature.
    private static List<ArchiveTimestamp.SignedElement>? SignedElements(SignedInfoVerification signedInfo)
    {
        var elements = new List<ArchiveTimestamp.SignedElement>(signedInfo.References.Count);
        foreach (SignedInfoReferenceResult reference in signedInfo.References)
        {
            if (reference.Target is not { } target || reference.IsExternal)
            {
                return null;
            }

            elements.Add(new ArchiveTimestamp.SignedElement(
                target, reference.Transforms.Count == 0 ? null : CanonicalizationAlgorithm.FromUri(reference.Transforms[0]), reference.PrefixList));
        }

        return elements;
    }

    // Include*, ds:CanonicalizationMethod?, EncapsulatedTimeStamp+ (XAdESTimeStampType): one outcome for each token, or one for what is wrong with the element.
    private static List<XadesTimestamp> CheckTimestamp(
        XmlElement timestamp, Func<CanonicalizationAlgorithm, DigestAlgorithm, byte[]> getImprint, X509Certificate2Collection? extraCertificates, List<AlgorithmUse> algorithms)
    {
        XmlElement? canonicalizationMethod = null;
        var tokens = new List<XmlElement>();
        for (XmlNode? child = timestamp.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is not XmlElement element)
            {
                if (child.NodeType is XmlNodeType.Text or XmlNodeType.CDATA && !string.IsNullOrWhiteSpace(child.Value))
                {
                    return Only(TimestampStatus.Malformed);
                }

                continue;
            }

            if (canonicalizationMethod is null && tokens.Count == 0 && ManifestReferenceVerifier.IsDsig(element, "CanonicalizationMethod"))
            {
                canonicalizationMethod = element;
            }
            else if (Is(element, Xades132Namespace, "EncapsulatedTimeStamp"))
            {
                if (tokens.Count == MaxTimestamps)
                {
                    return Only(TimestampStatus.NotChecked);
                }

                tokens.Add(element);
            }
            else
            {
                // Include has a meaning in an archive time-stamp of a signature that lies apart from what it signs, and none in a signature time-stamp.
                bool isUnsupported = Is(element, Xades132Namespace, "XMLTimeStamp") || (Is(element, Xades132Namespace, "Include") && !Is(timestamp, Xades132Namespace, "SignatureTimeStamp"));
                return Only(isUnsupported ? TimestampStatus.Unsupported : TimestampStatus.Malformed);
            }
        }

        if (tokens.Count == 0)
        {
            return Only(TimestampStatus.Malformed);
        }

        CanonicalizationAlgorithm canonicalization = CanonicalizationAlgorithm.C14N10;
        if (canonicalizationMethod is not null)
        {
            string? uri = canonicalizationMethod.GetAttributeNode("Algorithm")?.Value;
            if (uri is null)
            {
                return Only(TimestampStatus.Malformed);
            }

            if (CanonicalizationAlgorithm.FromUri(uri) is not { } named || named.IsExclusive && canonicalizationMethod.HasChildNodes)
            {
                return Only(TimestampStatus.Unsupported);
            }

            canonicalization = named;
        }

        return tokens.ConvertAll(token => CheckToken(token, hash => getImprint(canonicalization, hash), extraCertificates, algorithms));

        static List<XadesTimestamp> Only(TimestampStatus status)
        {
            return [new XadesTimestamp(status)];
        }
    }

    private static XadesTimestamp CheckToken(
        XmlElement encapsulated, Func<DigestAlgorithm, byte[]> getImprint, X509Certificate2Collection? extraCertificates, List<AlgorithmUse> algorithms)
    {
        if (encapsulated.GetAttributeNode("Encoding") is { } encoding && !string.Equals(encoding.Value, DerEncoding, StringComparison.Ordinal))
        {
            return new XadesTimestamp(TimestampStatus.Unsupported);
        }

        TimestampStatus read = ReadToken(encapsulated, out Rfc3161TimestampToken? token);
        if (read != TimestampStatus.Valid)
        {
            return new XadesTimestamp(read);
        }

        Rfc3161TimestampTokenInfo info = token!.TokenInfo;
        var result = new XadesTimestamp(TimestampStatus.Valid) { Time = info.Timestamp };
        if (!TryGetHash(info.HashAlgorithmId.Value, out DigestAlgorithm? hash))
        {
            algorithms.Add(new AlgorithmUse("urn:oid:" + info.HashAlgorithmId.Value, IsSupported: false, IsSha1: false));
            return result with { Status = TimestampStatus.Unsupported };
        }

        algorithms.Add(new AlgorithmUse(hash!.Uri, IsSupported: true, hash.IsSha1));
        byte[] imprint = getImprint(hash);
        result = result with { Hash = hash.Name };
        if (!CryptographicOperations.FixedTimeEquals(imprint, info.GetMessageHash().Span))
        {
            return result with { Status = TimestampStatus.ImprintMismatch };
        }

        try
        {
            if (token.VerifySignatureForHash(imprint, hash.Name, out X509Certificate2? signer, extraCertificates))
            {
                return result with { SignerCertificate = signer, TokenCertificates = token.AsSignedCms().Certificates };
            }
        }
        catch (CryptographicException)
        {
            // A certificate or signature that the platform cannot process: not a verified token.
        }

        bool candidates = token.AsSignedCms().Certificates.Count > 0 || extraCertificates is { Count: > 0 };
        return result with { Status = candidates ? TimestampStatus.SignatureInvalid : TimestampStatus.SignerCertificateMissing };
    }

    private static TimestampStatus ReadToken(XmlElement encapsulated, out Rfc3161TimestampToken? token)
    {
        token = null;
        for (XmlNode? child = encapsulated.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child.NodeType == XmlNodeType.Element)
            {
                return TimestampStatus.Malformed;
            }
        }

        string text = encapsulated.InnerText;
        if (text.Length > MaxTimestampChars)
        {
            return TimestampStatus.TooLarge;
        }

        byte[] buffer = new byte[(text.Length / 4 * 3) + 3];
        if (!Convert.TryFromBase64String(text, buffer, out int written) || written == 0)
        {
            return TimestampStatus.Malformed;
        }

        if (written > MaxTimestampTokenBytes)
        {
            return TimestampStatus.TooLarge;
        }

        try
        {
            return Rfc3161TimestampToken.TryDecode(buffer.AsMemory(0, written), out token, out int consumed) && consumed == written
                ? TimestampStatus.Valid
                : TimestampStatus.Malformed;
        }
        catch (CryptographicException)
        {
            return TimestampStatus.Malformed;
        }
    }

    /// <summary>Gets the digest algorithm of an object identifier.</summary>
    /// <param name="oid">The identifier.</param>
    /// <param name="digest">The algorithm: SHA-1, SHA-256, SHA-384 or SHA-512.</param>
    /// <returns>Whether it is known.</returns>
    internal static bool TryGetHash(string? oid, out DigestAlgorithm? digest)
    {
        digest = oid switch
        {
            Sha1Oid => DigestAlgorithm.Sha1,
            Sha256Oid => DigestAlgorithm.Sha256,
            Sha384Oid => DigestAlgorithm.Sha384,
            Sha512Oid => DigestAlgorithm.Sha512,
            _ => null,
        };
        return digest is not null;
    }

    private static DateTimeOffset? ReadDateTime(XmlElement element)
    {
        for (XmlNode? child = element.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child.NodeType == XmlNodeType.Element)
            {
                return null;
            }
        }

        try
        {
            return XmlConvert.ToDateTimeOffset(element.InnerText.Trim());
        }
        catch (FormatException)
        {
            return null;
        }
    }

    // SignedInfoVerifier has checked that the second child element of the Signature is the SignatureValue; this finds it again for the time-stamp.
    private static XmlElement SignatureValueOf(XmlElement signature)
    {
        for (XmlNode? child = signature.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is XmlElement element && ManifestReferenceVerifier.IsDsig(element, "SignatureValue"))
            {
                return element;
            }
        }

        // Without a SignatureValue there is nothing a time-stamp can cover; an empty element gives an imprint no token has.
        return signature.OwnerDocument.CreateElement("SignatureValue", SignatureAlgorithms.DsigNamespace);
    }

    private static XmlElement? Child(XmlElement parent, string namespaceUri, string localName)
    {
        for (XmlNode? child = parent.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is XmlElement element && Is(element, namespaceUri, localName))
            {
                return element;
            }
        }

        return null;
    }

    private static List<XmlElement> Descendants(XmlElement root, string namespaceUri, string localName)
    {
        var found = new List<XmlElement>();
        foreach (XmlNode node in root.GetElementsByTagName(localName, namespaceUri))
        {
            found.Add((XmlElement)node);
        }

        return found;
    }

    private static bool Is(XmlNode node, string namespaceUri, string localName)
    {
        return node.NodeType == XmlNodeType.Element
            && string.Equals(node.LocalName, localName, StringComparison.Ordinal)
            && string.Equals(node.NamespaceURI, namespaceUri, StringComparison.Ordinal);
    }
}
