// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>Whether the <c>SignedInfo</c> of a signature was found in the form of XML-DSig.</summary>
internal enum SignedInfoStatus
{
    /// <summary>The <c>Signature</c> starts with <c>SignedInfo</c> and <c>SignatureValue</c>, and <c>SignedInfo</c> holds its canonicalization, its signature method and references.</summary>
    Found,

    /// <summary>The first child element of the <c>Signature</c> is not <c>SignedInfo</c>, or the second not <c>SignatureValue</c>.</summary>
    SignedInfoMissing,

    /// <summary>The children of <c>SignedInfo</c> are not <c>CanonicalizationMethod</c>, <c>SignatureMethod</c> and <c>Reference</c> elements in that order, or have text.</summary>
    Malformed,

    /// <summary><see cref="ReferenceGuard"/> rejects the signature document (a duplicate identifier or a DTD); no reference is resolved (FR-SEC-234).</summary>
    SignatureRejected,
}

/// <summary>The outcome of one <c>Reference</c> of <c>SignedInfo</c> (spec 32 section 6.3 step 3).</summary>
internal enum SignedInfoReferenceStatus
{
    /// <summary>The reference names an element of the signature, and the digest of its canonical form is the digest of the reference.</summary>
    Valid,

    /// <summary>The digest differs: the element changed after signing.</summary>
    DigestMismatch,

    /// <summary>The reference is not in the form of XML-DSig (children, digest value, transform parameters).</summary>
    Malformed,

    /// <summary>The reference breaks a rule of <see cref="ReferenceGuard"/>; <see cref="SignedInfoReferenceResult.GuardViolation"/> says which.</summary>
    Rejected,

    /// <summary>A transform is not a canonicalization (and not forbidden either).</summary>
    UnsupportedTransform,

    /// <summary>More than one canonicalization.</summary>
    InvalidTransformChain,

    /// <summary>The <c>DigestMethod</c> is not SHA-1, SHA-256, SHA-384 or SHA-512.</summary>
    UnsupportedDigestMethod,
}

/// <summary>The outcome of one reference of <c>SignedInfo</c>.</summary>
/// <param name="Index">The position of the reference, from 0.</param>
/// <param name="Uri">The <c>URI</c> as written, or <see langword="null"/>; it comes from the file.</param>
/// <param name="Type">The <c>Type</c> as written, or <see langword="null"/>.</param>
/// <param name="Status">The outcome.</param>
internal sealed record SignedInfoReferenceResult(int Index, string? Uri, string? Type, SignedInfoReferenceStatus Status)
{
    /// <summary>Gets the element that the reference names, when it was resolved.</summary>
    internal XmlElement? Target { get; init; }

    /// <summary>Gets the rule of <see cref="ReferenceGuard"/> that the reference breaks, when <see cref="Status"/> is <see cref="SignedInfoReferenceStatus.Rejected"/>.</summary>
    internal ReferenceGuardViolation GuardViolation { get; init; }

    /// <summary>Gets the <c>Algorithm</c> of the <c>DigestMethod</c>, or <see langword="null"/> when it was not read.</summary>
    internal string? DigestMethod { get; init; }

    /// <summary>Gets whether the reference names a file of the container, which the verification of the manifest checked and reports (ODF).</summary>
    internal bool IsExternal { get; init; }

    /// <summary>Gets the <c>Algorithm</c> of each <c>Transform</c>, in order, as far as they were read.</summary>
    internal IReadOnlyList<string> Transforms { get; init; } = [];

    /// <summary>Gets the prefix list of the exclusive canonicalization of the reference, or <see langword="null"/>.</summary>
    internal string? PrefixList { get; init; }

    /// <summary>Gets a value indicating whether the reference verified.</summary>
    internal bool IsValid => Status == SignedInfoReferenceStatus.Valid;
}

/// <summary>The outcome of the <c>SignedInfo</c> and the signature value of one signature (spec 32 section 6.3 steps 3 and 4).</summary>
/// <param name="Status">Whether <c>SignedInfo</c> was found.</param>
/// <param name="References">The references, in document order; empty unless <paramref name="Status"/> is <see cref="SignedInfoStatus.Found"/>.</param>
/// <param name="SignatureValue">The outcome of the signature value.</param>
internal sealed record SignedInfoVerification(SignedInfoStatus Status, IReadOnlyList<SignedInfoReferenceResult> References, SignatureValueStatus SignatureValue)
{
    /// <summary>Gets the <c>Algorithm</c> of the <c>CanonicalizationMethod</c>, or <see langword="null"/>.</summary>
    internal string? CanonicalizationMethod { get; init; }

    /// <summary>Gets the <c>Algorithm</c> of the <c>SignatureMethod</c>, or <see langword="null"/>.</summary>
    internal string? SignatureMethodUri { get; init; }

    /// <summary>Gets whether the signature method is supported.</summary>
    internal SignatureMethodStatus SignatureMethodStatus { get; init; } = SignatureMethodStatus.Malformed;

    /// <summary>Gets the signature method, when it is supported.</summary>
    internal XmlSignatureMethod? SignatureMethod { get; init; }

    /// <summary>Gets the algorithms of <c>SignedInfo</c>, for <see cref="SignatureAlgorithms.ApplyPolicy"/>: the signature method, the canonicalization when it is unsupported, and the digest of each reference.</summary>
    internal IReadOnlyList<AlgorithmUse> Algorithms { get; init; } = [];

    /// <summary>Gets a value indicating whether <c>SignedInfo</c> was found, every reference verified, there is at least one, and the signature value is valid.</summary>
    internal bool IsValid
    {
        get
        {
            if (Status != SignedInfoStatus.Found || References.Count == 0 || SignatureValue != SignatureValueStatus.Valid)
            {
                return false;
            }

            foreach (SignedInfoReferenceResult reference in References)
            {
                if (!reference.IsValid)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// Tells whether an element is covered by a verified reference: the element itself or one of its ancestors is the target of a reference whose digest
    /// matched. The signature value is not considered; <see cref="IsValid"/> says whether it holds.
    /// </summary>
    /// <param name="element">An element of the signature.</param>
    /// <returns><see langword="true"/> when a verified reference covers it.</returns>
    internal bool Covers(XmlElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        for (XmlNode? node = element; node is XmlElement current; node = current.ParentNode)
        {
            foreach (SignedInfoReferenceResult reference in References)
            {
                if (reference.IsValid && ReferenceEquals(reference.Target, current))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Gets the verified reference whose target is exactly an element, or <see langword="null"/>.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The reference.</returns>
    internal SignedInfoReferenceResult? VerifiedReferenceTo(XmlElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        foreach (SignedInfoReferenceResult reference in References)
        {
            if (reference.IsValid && ReferenceEquals(reference.Target, element))
            {
                return reference;
            }
        }

        return null;
    }
}

/// <summary>
/// Verifies the <c>SignedInfo</c> of an OPC signature and its signature value (spec 32 section 6.3 steps 3 and 4, FR-SEC-114, FR-SEC-118, FR-SEC-234):
/// the references to the package, Office and signed-properties objects, and the value over the canonical <c>SignedInfo</c>.
/// </summary>
/// <remarks>
/// <para>
/// Each reference must be a bare-name reference to an element of the signature that <see cref="ReferenceGuard.ResolveSameDocument"/> accepts (an
/// <c>Object</c> child of the <c>Signature</c>, something inside one, or the <c>KeyInfo</c>), resolved once. Its transforms may be one canonicalization
/// and nothing else; forbidden transforms are rejected before anything is resolved. The element is dereferenced as XML-DSig says for a bare name:
/// the element and its descendants without comments, with the namespaces and (for inclusive Canonical XML) the <c>xml:</c> attributes in scope, and
/// converted to octets with the canonicalization of the reference or inclusive C14N 1.0. The digest is compared in constant time.
/// </para>
/// <para>
/// The signature value is checked over <c>SignedInfo</c> canonicalized with its <c>CanonicalizationMethod</c> (comments kept when the method says so),
/// with the public key of the certificate that the caller gives and the method of <see cref="SignatureAlgorithms"/>. Where the certificate comes from
/// (<c>KeyInfo/X509Data</c>, FR-SEC-115) and whether it is trusted is the caller's concern; without one the value is
/// <see cref="SignatureValueStatus.NotChecked"/>. Nothing is resolved outside the signature, so the signature library's resolver is never involved.
/// </para>
/// </remarks>
internal static class SignedInfoVerifier
{
    private const string UriAttribute = "URI";
    private const string TypeAttribute = "Type";
    private const string AlgorithmAttribute = "Algorithm";

    /// <summary>Verifies the <c>SignedInfo</c> references and the signature value of a signature.</summary>
    /// <param name="signature">The signature, as <see cref="OpcSignatureLocator"/> loaded it.</param>
    /// <param name="guard">The guard of the signature; the targets are claimed in it.</param>
    /// <param name="certificate">The signing certificate, or <see langword="null"/> to leave the signature value unchecked.</param>
    /// <param name="scope">The operation: cancellation.</param>
    /// <param name="external">
    /// Gives the outcome of a reference to a file outside the signature that the caller has checked, by its element, or <see langword="null"/> for every
    /// other one. Without it, or for a reference that it does not know, a reference to anything outside the signature is rejected.
    /// </param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="signature"/>, <paramref name="guard"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static SignedInfoVerification Verify(LocatedSignature signature, ReferenceGuard guard, X509Certificate2? certificate, OperationScope scope, Func<XmlElement, SignedInfoReferenceResult?>? external = null)
    {
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(scope);
        scope.Cancellation.ThrowIfCancellationRequested();

        if (!TryFindSignedInfo(signature.Element, out XmlElement? signedInfo, out XmlElement? signatureValue))
        {
            return new SignedInfoVerification(SignedInfoStatus.SignedInfoMissing, [], SignatureValueStatus.Malformed);
        }

        if (!TryReadSignedInfo(signedInfo!, out XmlElement? canonicalizationMethod, out XmlElement? signatureMethod, out List<XmlElement> references))
        {
            return new SignedInfoVerification(SignedInfoStatus.Malformed, [], SignatureValueStatus.Malformed);
        }

        if (guard.RejectsDocument)
        {
            return new SignedInfoVerification(SignedInfoStatus.SignatureRejected, [], SignatureValueStatus.NotChecked);
        }

        var algorithms = new List<AlgorithmUse>();
        string? canonicalizationUri = canonicalizationMethod!.GetAttributeNode(AlgorithmAttribute)?.Value;
        var canonicalization = CanonicalizationAlgorithm.FromUri(canonicalizationUri);
        string? signedInfoPrefixList = null;
        bool canonicalizationReadable = canonicalization is not null
            && ManifestReferenceVerifier.TryReadCanonicalizationParameters(canonicalizationMethod, canonicalization, out signedInfoPrefixList);
        if (canonicalization is null && canonicalizationUri is not null)
        {
            algorithms.Add(new AlgorithmUse(canonicalizationUri, IsSupported: false, IsSha1: false));
        }

        string? methodUri = signatureMethod!.GetAttributeNode(AlgorithmAttribute)?.Value;
        SignatureMethodStatus methodStatus = SignatureAlgorithms.ReadSignatureMethod(signatureMethod, out XmlSignatureMethod? method);
        if (methodUri is not null)
        {
            algorithms.Add(SignatureAlgorithms.SignatureMethodUse(methodUri, methodStatus, method));
        }

        var results = new List<SignedInfoReferenceResult>(references.Count);
        foreach (XmlElement reference in references)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            SignedInfoReferenceResult result = external?.Invoke(reference) ?? VerifyReference(reference, results.Count, guard);
            if (result.DigestMethod is { } digestUri)
            {
                algorithms.Add(SignatureAlgorithms.DigestUse(digestUri));
            }

            results.Add(result);
        }

        SignatureValueStatus value;
        if (canonicalizationUri is null || methodStatus == SignatureMethodStatus.Malformed || (canonicalization is not null && !canonicalizationReadable))
        {
            value = SignatureValueStatus.Malformed;
        }
        else if (canonicalization is null || methodStatus != SignatureMethodStatus.Supported)
        {
            value = SignatureValueStatus.UnsupportedAlgorithm;
        }
        else if (SignatureAlgorithms.ReadSignatureValue(signatureValue!) is not { } bytes)
        {
            value = SignatureValueStatus.Malformed;
        }
        else if (certificate is null)
        {
            value = SignatureValueStatus.NotChecked;
        }
        else
        {
            using HashAlgorithm hash = method!.Digest.CreateHash();
            byte[] digest = canonicalization.LoadElement(signedInfo!, canonicalization.WithComments, signedInfoPrefixList).GetDigestedOutput(hash);
            value = SignatureAlgorithms.VerifySignatureValue(method, certificate, digest, bytes);
        }

        return new SignedInfoVerification(SignedInfoStatus.Found, results, value)
        {
            CanonicalizationMethod = canonicalizationUri,
            SignatureMethodUri = methodUri,
            SignatureMethodStatus = methodStatus,
            SignatureMethod = method,
            Algorithms = algorithms,
        };
    }

    // XML-DSig: Signature = SignedInfo, SignatureValue, KeyInfo?, Object*. Only the first two are fixed here; the guard decides what a reference may name.
    private static bool TryFindSignedInfo(XmlElement signature, out XmlElement? signedInfo, out XmlElement? signatureValue)
    {
        signedInfo = null;
        signatureValue = null;
        int position = 0;
        for (XmlNode? child = signature.FirstChild; child is not null && position < 2; child = child.NextSibling)
        {
            if (child is not XmlElement element)
            {
                continue;
            }

            if (position == 0)
            {
                if (!ManifestReferenceVerifier.IsDsig(element, "SignedInfo"))
                {
                    return false;
                }

                signedInfo = element;
            }
            else
            {
                if (!ManifestReferenceVerifier.IsDsig(element, "SignatureValue"))
                {
                    return false;
                }

                signatureValue = element;
            }

            position++;
        }

        return position == 2;
    }

    // SignedInfo = CanonicalizationMethod, SignatureMethod, Reference+; white space and comments between them.
    private static bool TryReadSignedInfo(XmlElement signedInfo, out XmlElement? canonicalizationMethod, out XmlElement? signatureMethod, out List<XmlElement> references)
    {
        canonicalizationMethod = null;
        signatureMethod = null;
        references = [];
        for (XmlNode? child = signedInfo.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
            {
                if (!string.IsNullOrWhiteSpace(child.Value))
                {
                    return false;
                }

                continue;
            }

            if (child is not XmlElement element)
            {
                continue;
            }

            if (canonicalizationMethod is null && ManifestReferenceVerifier.IsDsig(element, "CanonicalizationMethod"))
            {
                canonicalizationMethod = element;
            }
            else if (canonicalizationMethod is not null && signatureMethod is null && ManifestReferenceVerifier.IsDsig(element, "SignatureMethod"))
            {
                signatureMethod = element;
            }
            else if (signatureMethod is not null && ManifestReferenceVerifier.IsDsig(element, "Reference"))
            {
                references.Add(element);
            }
            else
            {
                return false;
            }
        }

        return signatureMethod is not null && references.Count > 0;
    }

    private static SignedInfoReferenceResult VerifyReference(XmlElement element, int index, ReferenceGuard guard)
    {
        string? uri = element.GetAttributeNode(UriAttribute)?.Value;
        string? type = element.GetAttributeNode(TypeAttribute)?.Value;
        var result = new SignedInfoReferenceResult(index, uri, type, SignedInfoReferenceStatus.Malformed);
        CanonicalizationAlgorithm canonicalization = CanonicalizationAlgorithm.C14N10;
        if (!ManifestReferenceVerifier.TryReadChildren(element, out XmlElement? transforms, out XmlElement? digestMethod, out XmlElement? digestValue))
        {
            return result;
        }

        string? digestUri = digestMethod!.GetAttributeNode(AlgorithmAttribute)?.Value;
        result = result with { DigestMethod = digestUri };
        string? prefixList = null;
        if (transforms is not null)
        {
            if (!ManifestReferenceVerifier.TryReadTransformList(transforms, out List<XmlElement> elements, out List<string> algorithms))
            {
                return result with { Transforms = algorithms };
            }

            result = result with { Transforms = algorithms };
            if (ReferenceGuard.CheckTransforms(algorithms) == ReferenceGuardViolation.ForbiddenTransform)
            {
                return result with { Status = SignedInfoReferenceStatus.Rejected, GuardViolation = ReferenceGuardViolation.ForbiddenTransform };
            }

            foreach (string algorithm in algorithms)
            {
                if (CanonicalizationAlgorithm.FromUri(algorithm) is null)
                {
                    return result with { Status = SignedInfoReferenceStatus.UnsupportedTransform };
                }
            }

            if (elements.Count > 1)
            {
                return result with { Status = SignedInfoReferenceStatus.InvalidTransformChain };
            }

            canonicalization = CanonicalizationAlgorithm.FromUri(algorithms[0])!;
            if (!ManifestReferenceVerifier.TryReadCanonicalizationParameters(elements[0], canonicalization, out prefixList))
            {
                return result;
            }
        }

        if (digestUri is null)
        {
            return result;
        }

        if (!SignatureAlgorithms.TryGetDigest(digestUri, out DigestAlgorithm? digest))
        {
            return result with { Status = SignedInfoReferenceStatus.UnsupportedDigestMethod };
        }

        byte[]? expected = ManifestReferenceVerifier.ReadDigestValue(digestValue!, digest!.SizeInBytes);
        if (expected is null)
        {
            return result;
        }

        ReferenceGuardViolation violation = guard.ResolveSameDocument(uri, out XmlElement? target);
        if (violation != ReferenceGuardViolation.None)
        {
            return result with { Status = SignedInfoReferenceStatus.Rejected, GuardViolation = violation };
        }

        // A bare-name reference selects the element without comments, whatever the canonicalization that follows says (XML-DSig 4.4.3.3).
        using HashAlgorithm hash = digest.CreateHash();
        byte[] actual = canonicalization.LoadElement(target!, includeComments: false, prefixList).GetDigestedOutput(hash);
        bool equal = CryptographicOperations.FixedTimeEquals(actual, expected);
        return result with { Target = target, PrefixList = prefixList, Status = equal ? SignedInfoReferenceStatus.Valid : SignedInfoReferenceStatus.DigestMismatch };
    }
}
