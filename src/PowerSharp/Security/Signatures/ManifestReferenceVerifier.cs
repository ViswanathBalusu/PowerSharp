// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.Xml;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>Whether the package object of a signature was found (FR-SEC-112).</summary>
internal enum ManifestStatus
{
    /// <summary>The signature has exactly one element with <c>Id="idPackageObject"</c>, an <c>Object</c> child of the <c>Signature</c> element, and it holds at least one <c>Manifest</c>.</summary>
    Found,

    /// <summary>No element of the signature has <c>Id="idPackageObject"</c>.</summary>
    PackageObjectMissing,

    /// <summary>More than one element of the signature has <c>Id="idPackageObject"</c>; none is verified, because which one a reference to it denotes is ambiguous (FR-SEC-234).</summary>
    PackageObjectDuplicated,

    /// <summary>The element with <c>Id="idPackageObject"</c> is not an XML-DSig <c>Object</c> child of the <c>Signature</c> element.</summary>
    PackageObjectMisplaced,

    /// <summary>The package object has no XML-DSig <c>Manifest</c> child.</summary>
    ManifestMissing,

    /// <summary>
    /// The package object is in place, but <see cref="ReferenceGuard"/> rejects the signature document: another identifier is carried by more than one
    /// element, or the document has a DTD (FR-SEC-234). No reference is resolved.
    /// </summary>
    SignatureRejected,
}

/// <summary>The outcome of one manifest reference (FR-SEC-112, FR-SEC-119, FR-SEC-234).</summary>
internal enum ManifestReferenceStatus
{
    /// <summary>The reference resolves to a part, and the digest of its transformed content is the digest of the signature.</summary>
    Valid,

    /// <summary>The digest of the content differs from the digest of the signature: the part changed after signing.</summary>
    DigestMismatch,

    /// <summary>The reference does not name a part that the package can serve; <see cref="ManifestReferenceResult.ResolveError"/> says why. Nothing was opened.</summary>
    Unresolved,

    /// <summary>An earlier reference of the package object names the same part; the part is not resolved a second time (FR-SEC-234).</summary>
    DuplicateReference,

    /// <summary>
    /// The reference is not in the form of XML-DSig: no <c>URI</c>, no <c>DigestMethod</c> algorithm or <c>DigestValue</c>, elements in another order,
    /// a digest value that is not Base64 of the length of the algorithm, or a transform with parameters it does not have.
    /// </summary>
    Malformed,

    /// <summary>A transform is one that the verifier does not apply and that FR-SEC-234 does not forbid (Base64 decoding, decryption, an unknown URI).</summary>
    UnsupportedTransform,

    /// <summary>A transform is an XSLT, XPath, XPath Filter 2.0 or enveloped-signature transform (FR-SEC-234).</summary>
    ForbiddenTransform,

    /// <summary>
    /// The transforms are allowed but not in an order that ECMA-376-2 gives them: more than one canonicalization, a Relationships Transform that is
    /// not first or that is repeated, or a Relationships Transform over a part that is not a relationships part.
    /// </summary>
    InvalidTransformChain,

    /// <summary>
    /// The reference names a relationships part without the Relationships Transform. The package keeps the relationships of a part and not the bytes
    /// of its relationships part, so only the transformed form can be verified.
    /// </summary>
    RelationshipsTransformRequired,

    /// <summary>The <c>DigestMethod</c> is not SHA-1, SHA-256, SHA-384 or SHA-512 (FR-SEC-113).</summary>
    UnsupportedDigestMethod,

    /// <summary>A canonicalization or the Relationships Transform applies to content that is not well-formed XML, or not a relationships document.</summary>
    ContentNotWellFormed,
}

/// <summary>The outcome of one <c>Reference</c> of the manifest of the package object.</summary>
/// <param name="Index">The position of the reference among the references of the package object, from 0.</param>
/// <param name="Uri">The <c>URI</c> attribute as written, or <see langword="null"/> when it is absent. It comes from the file: sanitize it before it goes into a message.</param>
/// <param name="Status">The outcome.</param>
internal sealed record ManifestReferenceResult(int Index, string? Uri, ManifestReferenceStatus Status)
{
    /// <summary>Gets the part that the reference names, or <see langword="null"/> when it was not resolved.</summary>
    internal PackageReference? Reference { get; init; }

    /// <summary>Gets why the reference was not resolved, when <see cref="Status"/> is <see cref="ManifestReferenceStatus.Unresolved"/>.</summary>
    internal PackageReferenceError ResolveError { get; init; }

    /// <summary>Gets the name of the entry that the reference names in a container without part names (ODF), as problems report it, or <see langword="null"/>.</summary>
    internal string? EntryName { get; init; }

    /// <summary>Gets the <c>Algorithm</c> of the <c>DigestMethod</c>, or <see langword="null"/> when it was not read.</summary>
    internal string? DigestMethod { get; init; }

    /// <summary>Gets the <c>Algorithm</c> of each <c>Transform</c>, in order, as far as they were read.</summary>
    internal IReadOnlyList<string> Transforms { get; init; } = [];

    /// <summary>Gets the selection of the Relationships Transform, or <see langword="null"/> when the reference has none.</summary>
    internal RelationshipSelection? Selection { get; init; }

    /// <summary>
    /// Gets the signature-wrapping rule that the reference breaks (<see cref="ReferenceGuard"/>): <see cref="ReferenceGuardViolation.ExternalReference"/>
    /// for an unresolved reference with a scheme or an authority, <see cref="ReferenceGuardViolation.ForbiddenTransform"/>,
    /// <see cref="ReferenceGuardViolation.RepeatedResolution"/> for a <see cref="ManifestReferenceStatus.DuplicateReference"/>, and
    /// <see cref="ReferenceGuardViolation.None"/> otherwise.
    /// </summary>
    internal ReferenceGuardViolation GuardViolation { get; init; }

    /// <summary>Gets a value indicating whether the reference verified.</summary>
    internal bool IsValid => Status == ManifestReferenceStatus.Valid;
}

/// <summary>The outcome of the manifest references of one signature (FR-SEC-112).</summary>
/// <param name="Status">Whether the package object and its manifest were found.</param>
/// <param name="References">The references of the manifest, in document order; empty unless <paramref name="Status"/> is <see cref="ManifestStatus.Found"/>.</param>
internal sealed record ManifestVerification(ManifestStatus Status, IReadOnlyList<ManifestReferenceResult> References)
{
    /// <summary>
    /// Gets the package object when it was found in place (also when the guard rejected the document), so that a verifier can check that a reference of
    /// <c>SignedInfo</c> covers it; otherwise <see langword="null"/>.
    /// </summary>
    internal XmlElement? PackageObject { get; init; }

    /// <summary>Gets a value indicating whether the manifest was found, has at least one reference, and every reference verified.</summary>
    internal bool IsValid
    {
        get
        {
            if (Status != ManifestStatus.Found || References.Count == 0)
            {
                return false;
            }

            foreach (ManifestReferenceResult reference in References)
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
    /// Gets the parts whose references verified, in the order of the references. A relationships part is listed when its selected relationships
    /// verified; which relationships those are is in <see cref="ManifestReferenceResult.Selection"/>.
    /// </summary>
    internal IReadOnlyList<PartName> VerifiedParts
    {
        get
        {
            var parts = new List<PartName>();
            foreach (ManifestReferenceResult reference in References)
            {
                if (reference is { IsValid: true, Reference: { } resolved })
                {
                    parts.Add(resolved.Part);
                }
            }

            return parts;
        }
    }
}

/// <summary>
/// Verifies the references of the manifest of the package object of an OPC signature: resolves each to a part of the package, applies its
/// transforms, hashes the result and compares the digest (spec 32 sections 4.7 and 6.3 step 2, FR-SEC-112, FR-SEC-234, ECMA-376-2:2021 clause 13).
/// </summary>
/// <remarks>
/// <para>
/// <c>SignedXml</c> does not call its resolver for the references of a <c>Manifest</c>, so this class does the work itself, and does it once per
/// reference: <see cref="PackagePartResolver.TryResolve"/> checks the reference against the package without opening anything, and only a reference
/// that is well-formed, uses allowed algorithms, resolves, and names a part that no earlier reference named is opened, exactly once, with
/// <see cref="PackagePartResolver.Open"/>.
/// </para>
/// <para>
/// The transforms that are applied are the ones of ECMA-376-2 and spec 32 section 6.3: none (the digest is over the bytes of the part); a
/// canonicalization (C14N 1.0 or 1.1, with or without comments, or exclusive C14N with its <c>InclusiveNamespaces</c> prefix list); or the
/// Relationships Transform (<see cref="RelationshipTransform"/>) over a relationships part, followed by a canonicalization (inclusive C14N 1.0
/// when none follows, the conversion of XML-DSig from a node-set to octets). The content always is a whole document, for which C14N 1.1 and C14N
/// 1.0 give the same octets (they differ only for document subsets), so C14N 1.1 is computed with the C14N 1.0 transform of
/// <c>System.Security.Cryptography.Xml</c>. The canonicalizations receive a document read with <see cref="SafeXml"/>, never a stream, so no DTD
/// is processed and nothing is fetched. XSLT, XPath, XPath Filter 2.0 and enveloped-signature transforms are reported as forbidden and never
/// run (FR-SEC-234); any other transform is reported as unsupported.
/// </para>
/// <para>
/// The signature-wrapping defences are the ones of <see cref="ReferenceGuard"/>: the package object is looked up by its identifier among every
/// identifier of the signature, so that a second element with it (a moved or duplicated <c>Id</c>) makes it ambiguous instead of being overlooked; a
/// signature with any other duplicate identifier or a DTD is rejected before a reference is resolved; forbidden transforms are rejected before the
/// part is opened; and each part is claimed once, so a second reference to it is not resolved again (FR-SEC-234).
/// </para>
/// <para>
/// Digests are the ones of <see cref="SignatureAlgorithms"/> (SHA-1, SHA-256, SHA-384 and SHA-512) and are compared in constant time (FR-SEC-232).
/// Whether SHA-1 is acceptable is the policy of the caller (FR-SEC-113, <see cref="SignatureAlgorithms.ApplyPolicy"/>):
/// <see cref="ManifestReferenceResult.DigestMethod"/> tells which algorithm each reference uses. The number of references was bounded when the
/// signature was located (<see cref="SignatureReadLimits.MaxReferences"/>), the content of a part by the limits of the operation, and the
/// relationships of a relationships part by <see cref="ResourceLimits.MaxRelationshipsPerPart"/>.
/// </para>
/// </remarks>
internal static class ManifestReferenceVerifier
{
    /// <summary>The <c>Id</c> of the package object of an OPC signature (ECMA-376-2:2021 clause 13.2.4.3).</summary>
    internal const string PackageObjectId = "idPackageObject";

    private const string DsigNamespace = "http://www.w3.org/2000/09/xmldsig#";
    private const string ManifestName = "Manifest";
    private const string ReferenceName = "Reference";
    private const string TransformsName = "Transforms";
    private const string TransformName = "Transform";
    private const string DigestMethodName = "DigestMethod";
    private const string DigestValueName = "DigestValue";
    private const string UriAttribute = "URI";
    private const string AlgorithmAttribute = "Algorithm";
    private const string InclusiveNamespacesName = "InclusiveNamespaces";
    private const string PrefixListAttribute = "PrefixList";

    // Base64 of a SHA-512 digest is 88 characters; the rest is room for the white space that XML-DSig allows in base64Binary.
    private const int MaxDigestValueChars = 1024;
    private const int MaxDigestBytes = 64;
    private const int CopyBufferBytes = 81_920;

    private static readonly SafeXmlReaderOptions s_readerOptions = new(RecoverInvalidCharacters: false);

    /// <summary>Verifies the manifest references of a signature with a guard of its own (FR-SEC-112).</summary>
    /// <param name="signature">The signature, as <see cref="OpcSignatureLocator"/> loaded it.</param>
    /// <param name="resolver">The resolver of the package that holds the signature; every part that is opened is recorded in its <see cref="PackagePartResolver.Served"/>.</param>
    /// <param name="scope">The operation: limits, diagnostics, cancellation.</param>
    /// <returns>The outcome of the package object and of each of its references.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the operation is exceeded while a part is read.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    /// <exception cref="ObjectDisposedException">The package was disposed or its operation has ended.</exception>
    internal static ManifestVerification Verify(LocatedSignature signature, PackagePartResolver resolver, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(signature);
        return Verify(signature, ReferenceGuard.Create(signature), resolver, scope);
    }

    /// <summary>Verifies the manifest references of a signature (FR-SEC-112) under the guard of the whole verification of the signature.</summary>
    /// <param name="signature">The signature, as <see cref="OpcSignatureLocator"/> loaded it.</param>
    /// <param name="guard">The guard of the signature (<see cref="ReferenceGuard.Create"/>); the parts are claimed in it.</param>
    /// <param name="resolver">The resolver of the package that holds the signature.</param>
    /// <param name="scope">The operation: limits, diagnostics, cancellation.</param>
    /// <returns>The outcome of the package object and of each of its references.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the operation is exceeded while a part is read.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    /// <exception cref="ObjectDisposedException">The package was disposed or its operation has ended.</exception>
    internal static ManifestVerification Verify(LocatedSignature signature, ReferenceGuard guard, PackagePartResolver resolver, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(scope);
        scope.Cancellation.ThrowIfCancellationRequested();

        ManifestStatus status = FindPackageObject(guard, out XmlElement? packageObject);
        if (status != ManifestStatus.Found)
        {
            return new ManifestVerification(status, []);
        }

        if (guard.RejectsDocument)
        {
            return new ManifestVerification(ManifestStatus.SignatureRejected, []) { PackageObject = packageObject };
        }

        var results = new List<ManifestReferenceResult>();
        bool hasManifest = false;
        for (XmlNode? manifest = packageObject!.FirstChild; manifest is not null; manifest = manifest.NextSibling)
        {
            if (!IsDsig(manifest, ManifestName))
            {
                continue;
            }

            hasManifest = true;
            for (XmlNode? reference = manifest.FirstChild; reference is not null; reference = reference.NextSibling)
            {
                if (IsDsig(reference, ReferenceName))
                {
                    scope.Cancellation.ThrowIfCancellationRequested();
                    results.Add(VerifyReference((XmlElement)reference, results.Count, guard, resolver, scope));
                }
            }
        }

        return hasManifest
            ? new ManifestVerification(ManifestStatus.Found, results) { PackageObject = packageObject }
            : new ManifestVerification(ManifestStatus.ManifestMissing, []) { PackageObject = packageObject };
    }

    /// <summary>
    /// Reads the children of a <c>Reference</c> in the order of XML-DSig: <c>Transforms</c> (optional), <c>DigestMethod</c>, <c>DigestValue</c>; white
    /// space and comments between them.
    /// </summary>
    /// <param name="reference">The <c>Reference</c> element.</param>
    /// <param name="transforms">The <c>Transforms</c> element, or <see langword="null"/>.</param>
    /// <param name="digestMethod">The <c>DigestMethod</c> element.</param>
    /// <param name="digestValue">The <c>DigestValue</c> element.</param>
    /// <returns><see langword="false"/> when the children are not in that form.</returns>
    internal static bool TryReadChildren(XmlElement reference, out XmlElement? transforms, out XmlElement? digestMethod, out XmlElement? digestValue)
    {
        transforms = null;
        digestMethod = null;
        digestValue = null;
        int position = 0;
        for (XmlNode? child = reference.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
            {
                if (!string.IsNullOrWhiteSpace(child.Value))
                {
                    return false;
                }

                continue;
            }

            if (child.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            var element = (XmlElement)child;
            if (position == 0 && IsDsig(element, TransformsName))
            {
                transforms = element;
                position = 1;
            }
            else if (position <= 1 && IsDsig(element, DigestMethodName))
            {
                digestMethod = element;
                position = 2;
            }
            else if (position == 2 && IsDsig(element, DigestValueName))
            {
                digestValue = element;
                position = 3;
            }
            else
            {
                return false;
            }
        }

        return position == 3;
    }

    /// <summary>Reads the <c>Transform</c> children of a <c>Transforms</c> element: each must be a <c>Transform</c> with an <c>Algorithm</c>.</summary>
    /// <param name="transforms">The <c>Transforms</c> element.</param>
    /// <param name="elements">The <c>Transform</c> elements.</param>
    /// <param name="algorithms">Their algorithms, as far as they were read.</param>
    /// <returns><see langword="false"/> when the element has text, another child, a <c>Transform</c> without <c>Algorithm</c>, or no <c>Transform</c>.</returns>
    internal static bool TryReadTransformList(XmlElement transforms, out List<XmlElement> elements, out List<string> algorithms)
    {
        elements = [];
        algorithms = [];
        for (XmlNode? child = transforms.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
            {
                if (!string.IsNullOrWhiteSpace(child.Value))
                {
                    return false;
                }
            }
            else if (child.NodeType == XmlNodeType.Element)
            {
                if (!IsDsig(child, TransformName) || ((XmlElement)child).GetAttributeNode(AlgorithmAttribute) is not { } algorithm)
                {
                    return false;
                }

                elements.Add((XmlElement)child);
                algorithms.Add(algorithm.Value);
            }
        }

        return elements.Count > 0;
    }

    /// <summary>Reads the parameters of a canonicalization transform: none for inclusive C14N, at most one <c>InclusiveNamespaces</c> for exclusive C14N.</summary>
    /// <param name="transform">The <c>Transform</c> element.</param>
    /// <param name="canonicalization">Its algorithm.</param>
    /// <param name="prefixList">The prefix list, or <see langword="null"/>.</param>
    /// <returns><see langword="false"/> when the parameters are not the ones of the algorithm.</returns>
    internal static bool TryReadCanonicalizationParameters(XmlElement transform, CanonicalizationAlgorithm canonicalization, out string? prefixList)
    {
        prefixList = null;
        for (XmlNode? child = transform.FirstChild; child is not null; child = child.NextSibling)
        {
            switch (child.NodeType)
            {
                case XmlNodeType.Element:
                    if (!canonicalization.IsExclusive
                        || prefixList is not null
                        || !string.Equals(child.LocalName, InclusiveNamespacesName, StringComparison.Ordinal)
                        || !string.Equals(child.NamespaceURI, CanonicalizationAlgorithm.ExclusiveUri, StringComparison.Ordinal)
                        || ((XmlElement)child).GetAttributeNode(PrefixListAttribute) is not { } list)
                    {
                        return false;
                    }

                    prefixList = list.Value;
                    break;
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                    if (!string.IsNullOrWhiteSpace(child.Value))
                    {
                        return false;
                    }

                    break;
                default:
                    break;
            }
        }

        return true;
    }

    /// <summary>Reads a <c>DigestValue</c>: base64Binary (Base64 with white space allowed) that decodes to exactly the size of the digest.</summary>
    /// <param name="digestValue">The element.</param>
    /// <param name="size">The size of the digest in bytes.</param>
    /// <returns>The digest, or <see langword="null"/> when the element is not in that form.</returns>
    internal static byte[]? ReadDigestValue(XmlElement digestValue, int size)
    {
        for (XmlNode? child = digestValue.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child.NodeType == XmlNodeType.Element)
            {
                return null;
            }
        }

        string text = digestValue.InnerText;
        if (text.Length > MaxDigestValueChars)
        {
            return null;
        }

        Span<byte> buffer = stackalloc byte[MaxDigestBytes];
        return Convert.TryFromBase64String(text, buffer, out int written) && written == size ? buffer[..written].ToArray() : null;
    }

    /// <summary>Tells whether a node is an element of XML-DSig with a local name.</summary>
    /// <param name="node">The node.</param>
    /// <param name="localName">The local name.</param>
    /// <returns><see langword="true"/> for such an element.</returns>
    internal static bool IsDsig(XmlNode node, string localName)
    {
        return node.NodeType == XmlNodeType.Element
            && string.Equals(node.LocalName, localName, StringComparison.Ordinal)
            && string.Equals(node.NamespaceURI, DsigNamespace, StringComparison.Ordinal);
    }

    // The package object is the one element of the signature with the identifier idPackageObject, among every identifier the guard indexed, so that a
    // second element with the same identifier elsewhere (a wrapping attack) makes the object ambiguous instead of being overlooked.
    internal static ManifestStatus FindPackageObject(ReferenceGuard guard, out XmlElement? packageObject)
    {
        switch (guard.Find(PackageObjectId, out packageObject))
        {
            case IdLookup.Missing:
                return ManifestStatus.PackageObjectMissing;
            case IdLookup.Duplicated:
                return ManifestStatus.PackageObjectDuplicated;
            default:
                break;
        }

        if (!guard.IsSignatureObject(packageObject!))
        {
            packageObject = null;
            return ManifestStatus.PackageObjectMisplaced;
        }

        return ManifestStatus.Found;
    }

    private static ManifestReferenceResult VerifyReference(XmlElement element, int index, ReferenceGuard guard, PackagePartResolver resolver, OperationScope scope)
    {
        string? uri = element.GetAttributeNode(UriAttribute)?.Value;
        var result = new ManifestReferenceResult(index, uri, ManifestReferenceStatus.Malformed);
        if (uri is null || !TryReadChildren(element, out XmlElement? transforms, out XmlElement? digestMethod, out XmlElement? digestValue))
        {
            return result;
        }

        string? digestUri = digestMethod!.GetAttributeNode(AlgorithmAttribute)?.Value;
        ManifestReferenceStatus chain = ReadTransforms(
            transforms,
            out List<string> algorithms,
            out RelationshipSelection? selection,
            out CanonicalizationAlgorithm? canonicalization,
            out string? prefixList);
        result = result with { DigestMethod = digestUri, Transforms = algorithms, Selection = selection };
        if (chain != ManifestReferenceStatus.Valid)
        {
            return chain == ManifestReferenceStatus.ForbiddenTransform
                ? result with { Status = chain, GuardViolation = ReferenceGuardViolation.ForbiddenTransform }
                : result with { Status = chain };
        }

        if (digestUri is null)
        {
            return result;
        }

        if (!SignatureAlgorithms.TryGetDigest(digestUri, out DigestAlgorithm? digest))
        {
            return result with { Status = ManifestReferenceStatus.UnsupportedDigestMethod };
        }

        byte[]? expected = ReadDigestValue(digestValue!, digest!.SizeInBytes);
        if (expected is null)
        {
            return result;
        }

        PackageReferenceError error = resolver.TryResolve(uri, out PackageReference resolved);
        if (error != PackageReferenceError.None)
        {
            return result with
            {
                Status = ManifestReferenceStatus.Unresolved,
                ResolveError = error,
                GuardViolation = error == PackageReferenceError.NotAPartName ? ReferenceGuard.ClassifyPartReference(uri) : ReferenceGuardViolation.None,
            };
        }

        result = result with { Reference = resolved };
        if (!guard.ClaimPart(resolved.Part))
        {
            return result with { Status = ManifestReferenceStatus.DuplicateReference, GuardViolation = ReferenceGuardViolation.RepeatedResolution };
        }

        bool relationshipsPart = resolved.Part.IsRelationshipsPart;
        if (selection is not null && !relationshipsPart)
        {
            return result with { Status = ManifestReferenceStatus.InvalidTransformChain };
        }

        if (selection is null && relationshipsPart)
        {
            return result with { Status = ManifestReferenceStatus.RelationshipsTransformRequired };
        }

        // The Relationships Transform produces a document; XML-DSig turns a document into octets with inclusive C14N when no transform follows.
        if (selection is not null && canonicalization is null)
        {
            canonicalization = CanonicalizationAlgorithm.C14N10;
        }

        byte[]? actual = ComputeDigest(resolver, resolved, digest, selection, canonicalization, prefixList, scope);
        if (actual is null)
        {
            return result with { Status = ManifestReferenceStatus.ContentNotWellFormed };
        }

        bool equal = CryptographicOperations.FixedTimeEquals(actual, expected);
        return result with { Status = equal ? ManifestReferenceStatus.Valid : ManifestReferenceStatus.DigestMismatch };
    }

    // Reads the transforms and checks that they form a chain this verifier applies: [], [C], [R] or [R, C], where R is the Relationships Transform
    // and C one canonicalization. Forbidden transforms are reported before unsupported ones, and both before the shape of the chain.
    internal static ManifestReferenceStatus ReadTransforms(
        XmlElement? transforms,
        out List<string> algorithms,
        out RelationshipSelection? selection,
        out CanonicalizationAlgorithm? canonicalization,
        out string? prefixList)
    {
        algorithms = [];
        selection = null;
        canonicalization = null;
        prefixList = null;
        if (transforms is null)
        {
            return ManifestReferenceStatus.Valid;
        }

        if (!TryReadTransformList(transforms, out List<XmlElement> elements, out algorithms))
        {
            return ManifestReferenceStatus.Malformed;
        }

        if (ReferenceGuard.CheckTransforms(algorithms) == ReferenceGuardViolation.ForbiddenTransform)
        {
            return ManifestReferenceStatus.ForbiddenTransform;
        }

        foreach (string algorithm in algorithms)
        {
            if (!string.Equals(algorithm, RelationshipTransform.Algorithm, StringComparison.Ordinal) && CanonicalizationAlgorithm.FromUri(algorithm) is null)
            {
                return ManifestReferenceStatus.UnsupportedTransform;
            }
        }

        int next = 0;
        if (string.Equals(algorithms[0], RelationshipTransform.Algorithm, StringComparison.Ordinal))
        {
            if (!RelationshipTransform.TryReadSelection(elements[0], out selection))
            {
                return ManifestReferenceStatus.Malformed;
            }

            next = 1;
        }

        if (next < elements.Count)
        {
            canonicalization = CanonicalizationAlgorithm.FromUri(algorithms[next]);
            if (canonicalization is null || next + 1 != elements.Count)
            {
                return ManifestReferenceStatus.InvalidTransformChain;
            }

            if (!TryReadCanonicalizationParameters(elements[next], canonicalization, out prefixList))
            {
                return ManifestReferenceStatus.Malformed;
            }
        }

        return ManifestReferenceStatus.Valid;
    }

    /// <summary>
    /// Opens the part once and hashes its content: the bytes as they are, or the canonical form of the document (after the Relationships Transform
    /// for a relationships part). <see cref="PackageObjectBuilder"/> computes the digests of new signatures with it.
    /// </summary>
    /// <param name="resolver">The resolver of the package.</param>
    /// <param name="reference">The part.</param>
    /// <param name="digest">The digest algorithm.</param>
    /// <param name="selection">The selection of the Relationships Transform, or <see langword="null"/> without one.</param>
    /// <param name="canonicalization">The canonicalization, or <see langword="null"/> for the bytes of the part.</param>
    /// <param name="prefixList">The prefix list of exclusive canonicalization, or <see langword="null"/>.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The digest, or <see langword="null"/> when the content is not the XML that a canonicalization needs.</returns>
    internal static byte[]? ComputeDigest(
        PackagePartResolver resolver,
        PackageReference reference,
        DigestAlgorithm digest,
        RelationshipSelection? selection,
        CanonicalizationAlgorithm? canonicalization,
        string? prefixList,
        OperationScope scope)
    {
        using Stream content = resolver.Open(reference);
        return ComputeDigest(content, digest, selection, canonicalization, prefixList, scope, reference.Part);
    }

    /// <summary>Hashes a content: the bytes as they are, or the canonical form of the document.</summary>
    /// <param name="content">The content.</param>
    /// <param name="digest">The digest algorithm.</param>
    /// <param name="selection">The selection of the Relationships Transform, or <see langword="null"/> without one.</param>
    /// <param name="canonicalization">The canonicalization, or <see langword="null"/> for the bytes.</param>
    /// <param name="prefixList">The prefix list of exclusive canonicalization, or <see langword="null"/>.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="part">The part that messages name.</param>
    /// <returns>The digest, or <see langword="null"/> when the content is not the XML that a canonicalization needs.</returns>
    internal static byte[]? ComputeDigest(
        Stream content,
        DigestAlgorithm digest,
        RelationshipSelection? selection,
        CanonicalizationAlgorithm? canonicalization,
        string? prefixList,
        OperationScope scope,
        PartName part)
    {
        using HashAlgorithm hash = digest.CreateHash();
        if (canonicalization is null)
        {
            return HashBytes(content, hash, scope);
        }

        XmlDocument? document;
        try
        {
            document = selection is not null
                ? RelationshipTransform.Apply(content, selection, scope, part)
                : Load(content, scope, part);
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException)
        {
            return null;
        }

        if (document is null)
        {
            return null;
        }

        scope.Cancellation.ThrowIfCancellationRequested();
        return canonicalization.Load(document, prefixList).GetDigestedOutput(hash);
    }

    private static byte[] HashBytes(Stream content, HashAlgorithm hash, OperationScope scope)
    {
        byte[] chunk = new byte[CopyBufferBytes];
        int read;
        while ((read = content.Read(chunk, 0, chunk.Length)) > 0)
        {
            hash.TransformBlock(chunk, 0, read, null, 0);
            scope.Cancellation.ThrowIfCancellationRequested();
        }

        hash.TransformFinalBlock(chunk, 0, 0);
        return hash.Hash!;
    }

    // The document as written: white space preserved, because it is part of the canonical form; no resolver, no DTD (SafeXml).
    private static XmlDocument Load(Stream content, OperationScope scope, PartName part)
    {
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        using XmlReader reader = SafeXml.CreateReader(content, s_readerOptions, scope, MessageText.Sanitize(part.Value));
        try
        {
            document.Load(reader);
        }
        catch (ArgumentException exception)
        {
            // XmlDocument refuses with ArgumentException what the reader accepts, such as a wrong version in the XML declaration.
            throw new XmlException(exception.Message, exception);
        }

        return document;
    }
}
