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

    /// <summary>Gets the <c>Algorithm</c> of the <c>DigestMethod</c>, or <see langword="null"/> when it was not read.</summary>
    internal string? DigestMethod { get; init; }

    /// <summary>Gets the <c>Algorithm</c> of each <c>Transform</c>, in order, as far as they were read.</summary>
    internal IReadOnlyList<string> Transforms { get; init; } = [];

    /// <summary>Gets the selection of the Relationships Transform, or <see langword="null"/> when the reference has none.</summary>
    internal RelationshipSelection? Selection { get; init; }

    /// <summary>Gets a value indicating whether the reference verified.</summary>
    internal bool IsValid => Status == ManifestReferenceStatus.Valid;
}

/// <summary>The outcome of the manifest references of one signature (FR-SEC-112).</summary>
/// <param name="Status">Whether the package object and its manifest were found.</param>
/// <param name="References">The references of the manifest, in document order; empty unless <paramref name="Status"/> is <see cref="ManifestStatus.Found"/>.</param>
internal sealed record ManifestVerification(ManifestStatus Status, IReadOnlyList<ManifestReferenceResult> References)
{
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
/// Digests are SHA-1, SHA-256, SHA-384 and SHA-512 and are compared in constant time (FR-SEC-232). Whether SHA-1 is acceptable is the policy of
/// the caller (FR-SEC-113): <see cref="ManifestReferenceResult.DigestMethod"/> tells which algorithm each reference uses. The number of references
/// was bounded when the signature was located (<see cref="SignatureReadLimits.MaxReferences"/>), the content of a part by the limits of the
/// operation, and the relationships of a relationships part by <see cref="ResourceLimits.MaxRelationshipsPerPart"/>.
/// </para>
/// </remarks>
internal static class ManifestReferenceVerifier
{
    /// <summary>The <c>Id</c> of the package object of an OPC signature (ECMA-376-2:2021 clause 13.2.4.3).</summary>
    internal const string PackageObjectId = "idPackageObject";

    /// <summary>Inclusive Canonical XML 1.0.</summary>
    internal const string C14N10 = "http://www.w3.org/TR/2001/REC-xml-c14n-20010315";

    /// <summary>Inclusive Canonical XML 1.0 with comments.</summary>
    internal const string C14N10WithComments = "http://www.w3.org/TR/2001/REC-xml-c14n-20010315#WithComments";

    /// <summary>Canonical XML 1.1.</summary>
    internal const string C14N11 = "http://www.w3.org/2006/12/xml-c14n11";

    /// <summary>Canonical XML 1.1 with comments.</summary>
    internal const string C14N11WithComments = "http://www.w3.org/2006/12/xml-c14n11#WithComments";

    /// <summary>Exclusive Canonical XML 1.0.</summary>
    internal const string ExclusiveC14N = "http://www.w3.org/2001/10/xml-exc-c14n#";

    /// <summary>Exclusive Canonical XML 1.0 with comments.</summary>
    internal const string ExclusiveC14NWithComments = "http://www.w3.org/2001/10/xml-exc-c14n#WithComments";

    private const string DsigNamespace = "http://www.w3.org/2000/09/xmldsig#";
    private const string ObjectName = "Object";
    private const string ManifestName = "Manifest";
    private const string ReferenceName = "Reference";
    private const string TransformsName = "Transforms";
    private const string TransformName = "Transform";
    private const string DigestMethodName = "DigestMethod";
    private const string DigestValueName = "DigestValue";
    private const string IdAttribute = "Id";
    private const string UriAttribute = "URI";
    private const string AlgorithmAttribute = "Algorithm";
    private const string InclusiveNamespacesName = "InclusiveNamespaces";
    private const string PrefixListAttribute = "PrefixList";

    private const string Sha1 = "http://www.w3.org/2000/09/xmldsig#sha1";
    private const string Sha256 = "http://www.w3.org/2001/04/xmlenc#sha256";
    private const string Sha384 = "http://www.w3.org/2001/04/xmldsig-more#sha384";
    private const string Sha512 = "http://www.w3.org/2001/04/xmlenc#sha512";

    // Base64 of a SHA-512 digest is 88 characters; the rest is room for the white space that XML-DSig allows in base64Binary.
    private const int MaxDigestValueChars = 1024;
    private const int MaxDigestBytes = 64;
    private const int CopyBufferBytes = 81_920;

    // FR-SEC-234: transforms that can run code, select arbitrary content or move the signature are never applied.
    private static readonly HashSet<string> s_forbiddenTransforms = new(StringComparer.Ordinal)
    {
        "http://www.w3.org/TR/1999/REC-xslt-19991116",
        "http://www.w3.org/TR/1999/REC-xpath-19991116",
        "http://www.w3.org/2002/06/xmldsig-filter2",
        "http://www.w3.org/2000/09/xmldsig#enveloped-signature",
    };

    private static readonly SafeXmlReaderOptions s_readerOptions = new(RecoverInvalidCharacters: false);

    private enum Digest
    {
        Sha1,
        Sha256,
        Sha384,
        Sha512,
    }

    private enum Canonicalization
    {
        Inclusive,
        InclusiveWithComments,
        Exclusive,
        ExclusiveWithComments,
    }

    /// <summary>Verifies the manifest references of a signature (FR-SEC-112).</summary>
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
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(scope);
        scope.Cancellation.ThrowIfCancellationRequested();

        ManifestStatus status = FindPackageObject(signature.Element, out XmlElement? packageObject);
        if (status != ManifestStatus.Found)
        {
            return new ManifestVerification(status, []);
        }

        var results = new List<ManifestReferenceResult>();
        var named = new HashSet<PartName>();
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
                    results.Add(VerifyReference((XmlElement)reference, results.Count, resolver, scope, named));
                }
            }
        }

        return hasManifest ? new ManifestVerification(ManifestStatus.Found, results) : new ManifestVerification(ManifestStatus.ManifestMissing, []);
    }

    // The package object is the one element of the signature with Id="idPackageObject"; it is looked for in the whole signature, so that a second
    // element with the same Id elsewhere (a wrapping attack) makes the object ambiguous instead of being overlooked.
    private static ManifestStatus FindPackageObject(XmlElement signature, out XmlElement? packageObject)
    {
        packageObject = null;
        int count = 0;
        XmlNode? node = signature;
        while (node is not null)
        {
            if (node is XmlElement element && element.GetAttributeNode(IdAttribute) is { } id && string.Equals(id.Value, PackageObjectId, StringComparison.Ordinal))
            {
                count++;
                packageObject = element;
            }

            node = NextInDocumentOrder(node, signature);
        }

        if (count == 0)
        {
            return ManifestStatus.PackageObjectMissing;
        }

        if (count > 1)
        {
            packageObject = null;
            return ManifestStatus.PackageObjectDuplicated;
        }

        if (!IsDsig(packageObject!, ObjectName) || !ReferenceEquals(packageObject!.ParentNode, signature))
        {
            packageObject = null;
            return ManifestStatus.PackageObjectMisplaced;
        }

        return ManifestStatus.Found;
    }

    private static XmlNode? NextInDocumentOrder(XmlNode node, XmlNode root)
    {
        if (node.FirstChild is { } child)
        {
            return child;
        }

        XmlNode? current = node;
        while (current is not null && !ReferenceEquals(current, root))
        {
            if (current.NextSibling is { } sibling)
            {
                return sibling;
            }

            current = current.ParentNode;
        }

        return null;
    }

    private static ManifestReferenceResult VerifyReference(XmlElement element, int index, PackagePartResolver resolver, OperationScope scope, HashSet<PartName> named)
    {
        string? uri = element.GetAttributeNode(UriAttribute)?.Value;
        var result = new ManifestReferenceResult(index, uri, ManifestReferenceStatus.Malformed);
        if (uri is null || !TryReadChildren(element, out XmlElement? transforms, out XmlElement? digestMethod, out XmlElement? digestValue))
        {
            return result;
        }

        string? digestUri = digestMethod!.GetAttributeNode(AlgorithmAttribute)?.Value;
        ManifestReferenceStatus chain = ReadTransforms(transforms, out List<string> algorithms, out RelationshipSelection? selection, out Canonicalization? canonicalization, out string? prefixList);
        result = result with { DigestMethod = digestUri, Transforms = algorithms, Selection = selection };
        if (chain != ManifestReferenceStatus.Valid)
        {
            return result with { Status = chain };
        }

        if (digestUri is null)
        {
            return result;
        }

        if (!TryGetDigest(digestUri, out Digest digest))
        {
            return result with { Status = ManifestReferenceStatus.UnsupportedDigestMethod };
        }

        byte[]? expected = ReadDigestValue(digestValue!, SizeOf(digest));
        if (expected is null)
        {
            return result;
        }

        PackageReferenceError error = resolver.TryResolve(uri, out PackageReference resolved);
        if (error != PackageReferenceError.None)
        {
            return result with { Status = ManifestReferenceStatus.Unresolved, ResolveError = error };
        }

        result = result with { Reference = resolved };
        if (!named.Add(resolved.Part))
        {
            return result with { Status = ManifestReferenceStatus.DuplicateReference };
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
            canonicalization = Canonicalization.Inclusive;
        }

        byte[]? actual = ComputeDigest(resolver, resolved, digest, selection, canonicalization, prefixList, scope);
        if (actual is null)
        {
            return result with { Status = ManifestReferenceStatus.ContentNotWellFormed };
        }

        bool equal = CryptographicOperations.FixedTimeEquals(actual, expected);
        return result with { Status = equal ? ManifestReferenceStatus.Valid : ManifestReferenceStatus.DigestMismatch };
    }

    // The children of a Reference in the order of XML-DSig: Transforms (optional), DigestMethod, DigestValue; white space and comments between them.
    private static bool TryReadChildren(XmlElement reference, out XmlElement? transforms, out XmlElement? digestMethod, out XmlElement? digestValue)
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

    // Reads the transforms and checks that they form a chain this verifier applies: [], [C], [R] or [R, C], where R is the Relationships Transform
    // and C one canonicalization. Forbidden transforms are reported before unsupported ones, and both before the shape of the chain.
    private static ManifestReferenceStatus ReadTransforms(
        XmlElement? transforms,
        out List<string> algorithms,
        out RelationshipSelection? selection,
        out Canonicalization? canonicalization,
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

        var elements = new List<XmlElement>();
        for (XmlNode? child = transforms.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
            {
                if (!string.IsNullOrWhiteSpace(child.Value))
                {
                    return ManifestReferenceStatus.Malformed;
                }
            }
            else if (child.NodeType == XmlNodeType.Element)
            {
                if (!IsDsig(child, TransformName) || ((XmlElement)child).GetAttributeNode(AlgorithmAttribute) is not { } algorithm)
                {
                    return ManifestReferenceStatus.Malformed;
                }

                elements.Add((XmlElement)child);
                algorithms.Add(algorithm.Value);
            }
        }

        if (elements.Count == 0)
        {
            return ManifestReferenceStatus.Malformed;
        }

        foreach (string algorithm in algorithms)
        {
            if (s_forbiddenTransforms.Contains(algorithm))
            {
                return ManifestReferenceStatus.ForbiddenTransform;
            }
        }

        foreach (string algorithm in algorithms)
        {
            if (!string.Equals(algorithm, RelationshipTransform.Algorithm, StringComparison.Ordinal) && CanonicalizationOf(algorithm) is null)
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
            canonicalization = CanonicalizationOf(algorithms[next]);
            if (canonicalization is null || next + 1 != elements.Count)
            {
                return ManifestReferenceStatus.InvalidTransformChain;
            }

            if (!TryReadCanonicalizationParameters(elements[next], canonicalization.Value, out prefixList))
            {
                return ManifestReferenceStatus.Malformed;
            }
        }

        return ManifestReferenceStatus.Valid;
    }

    private static Canonicalization? CanonicalizationOf(string algorithm)
    {
        return algorithm switch
        {
            C14N10 or C14N11 => Canonicalization.Inclusive,
            C14N10WithComments or C14N11WithComments => Canonicalization.InclusiveWithComments,
            ExclusiveC14N => Canonicalization.Exclusive,
            ExclusiveC14NWithComments => Canonicalization.ExclusiveWithComments,
            _ => null,
        };
    }

    // Inclusive C14N has no parameters; exclusive C14N has at most one InclusiveNamespaces element with a PrefixList.
    private static bool TryReadCanonicalizationParameters(XmlElement transform, Canonicalization canonicalization, out string? prefixList)
    {
        prefixList = null;
        bool exclusive = canonicalization is Canonicalization.Exclusive or Canonicalization.ExclusiveWithComments;
        for (XmlNode? child = transform.FirstChild; child is not null; child = child.NextSibling)
        {
            switch (child.NodeType)
            {
                case XmlNodeType.Element:
                    if (!exclusive
                        || prefixList is not null
                        || !string.Equals(child.LocalName, InclusiveNamespacesName, StringComparison.Ordinal)
                        || !string.Equals(child.NamespaceURI, ExclusiveC14N, StringComparison.Ordinal)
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

    private static bool TryGetDigest(string algorithm, out Digest digest)
    {
        switch (algorithm)
        {
            case Sha1:
                digest = Digest.Sha1;
                return true;
            case Sha256:
                digest = Digest.Sha256;
                return true;
            case Sha384:
                digest = Digest.Sha384;
                return true;
            case Sha512:
                digest = Digest.Sha512;
                return true;
            default:
                digest = default;
                return false;
        }
    }

    private static int SizeOf(Digest digest)
    {
        return digest switch
        {
            Digest.Sha1 => 20,
            Digest.Sha256 => 32,
            Digest.Sha384 => 48,
            _ => 64,
        };
    }

    // The DigestValue is base64Binary: Base64 with white space allowed, decoding to exactly the size of the digest.
    private static byte[]? ReadDigestValue(XmlElement digestValue, int size)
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

    // Opens the part once and hashes its content: the bytes as they are, or the canonical form of the document (after the Relationships Transform
    // for a relationships part). Returns null when the content is not the XML that a canonicalization needs.
    private static byte[]? ComputeDigest(
        PackagePartResolver resolver,
        PackageReference reference,
        Digest digest,
        RelationshipSelection? selection,
        Canonicalization? canonicalization,
        string? prefixList,
        OperationScope scope)
    {
        using HashAlgorithm hash = CreateHash(digest);
        using Stream content = resolver.Open(reference);
        if (canonicalization is not { } kind)
        {
            return HashBytes(content, hash, scope);
        }

        XmlDocument? document;
        try
        {
            document = selection is not null
                ? RelationshipTransform.Apply(content, selection, scope, reference.Part)
                : Load(content, scope, reference.Part);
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
        Transform transform = kind switch
        {
            Canonicalization.Inclusive => new XmlDsigC14NTransform(includeComments: false),
            Canonicalization.InclusiveWithComments => new XmlDsigC14NTransform(includeComments: true),
            Canonicalization.Exclusive => new XmlDsigExcC14NTransform(includeComments: false, prefixList),
            _ => new XmlDsigExcC14NTransform(includeComments: true, prefixList),
        };
        transform.LoadInput(document);
        return transform.GetDigestedOutput(hash);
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
        document.Load(reader);
        return document;
    }

    private static HashAlgorithm CreateHash(Digest digest)
    {
        switch (digest)
        {
            case Digest.Sha1:
#pragma warning disable CA5350 // XML-DSig allows SHA-1 digests; they are verified, never produced, and the caller's policy decides whether they are acceptable (FR-SEC-113).
                return SHA1.Create();
#pragma warning restore CA5350
            case Digest.Sha256:
                return SHA256.Create();
            case Digest.Sha384:
                return SHA384.Create();
            default:
                return SHA512.Create();
        }
    }

    private static bool IsDsig(XmlNode node, string localName)
    {
        return node.NodeType == XmlNodeType.Element
            && string.Equals(node.LocalName, localName, StringComparison.Ordinal)
            && string.Equals(node.NamespaceURI, DsigNamespace, StringComparison.Ordinal);
    }
}
