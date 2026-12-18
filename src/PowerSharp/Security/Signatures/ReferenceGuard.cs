// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Security.Signatures;

/// <summary>A rule of <see cref="ReferenceGuard"/> that a signature or one of its references breaks (FR-SEC-234, TR-SEC-005).</summary>
internal enum ReferenceGuardViolation
{
    /// <summary>No rule is broken.</summary>
    None = 0,

    /// <summary>The signature document has a document type declaration or an entity reference.</summary>
    DocumentTypeDeclaration,

    /// <summary>More than one element of the signature carries the identifier that the reference names (a wrapping attack).</summary>
    DuplicateId,

    /// <summary>The reference is not a same-document reference: it has a scheme, an authority or a path, so it points outside the signature.</summary>
    ExternalReference,

    /// <summary>The reference is the empty URI, which denotes the whole document that holds the signature (the enveloped form).</summary>
    WholeDocumentReference,

    /// <summary>The reference is an XPointer (<c>#xpointer(...)</c>) or a fragment that is not an XML name.</summary>
    XPointerReference,

    /// <summary>No element of the signature carries the identifier that the reference names.</summary>
    TargetMissing,

    /// <summary>
    /// The element that the reference names is not where a signed object can be: it is the <c>Signature</c>, the <c>SignedInfo</c> or something inside
    /// it, the <c>SignatureValue</c>, or an element that is neither the <c>KeyInfo</c> nor an <c>Object</c> child of the <c>Signature</c> nor inside one.
    /// </summary>
    TargetMisplaced,

    /// <summary>An earlier reference of the same kind already resolved to the same element or part; it is not resolved a second time.</summary>
    RepeatedResolution,

    /// <summary>The reference has an XSLT, XPath, XPath Filter 2.0 or enveloped-signature transform.</summary>
    ForbiddenTransform,
}

/// <summary>How many elements of a signature carry an identifier.</summary>
internal enum IdLookup
{
    /// <summary>Exactly one element.</summary>
    Unique,

    /// <summary>No element.</summary>
    Missing,

    /// <summary>More than one element.</summary>
    Duplicated,
}

/// <summary>
/// The signature-wrapping defences of OPC signature verification (spec 32 section 6.3 step 1, FR-SEC-234, TR-SEC-005): duplicate identifiers,
/// references outside the signature or the package, forbidden transforms, DTDs and repeated resolution.
/// </summary>
/// <remarks>
/// <para>
/// One guard serves one signature. <see cref="Create"/> indexes every identifier of the signature document once: the unqualified attributes <c>Id</c>,
/// <c>ID</c> and <c>id</c> (the names that XML-DSig, XAdES and the signature library look up) and <c>xml:id</c>. A value that two elements carry is a
/// duplicate, and a signature with a duplicate identifier is rejected as a whole (<see cref="RejectsDocument"/>), whichever element a reference names:
/// the defence against moving a signed element and putting a forged one with the same identifier in its place. A document type declaration or an
/// entity reference in the signature document rejects it too; the locator already reads signature parts without DTDs (<c>SafeXml</c>), so this is the
/// check for a document that reached the verifier another way.
/// </para>
/// <para>
/// A reference of <c>SignedInfo</c> must be a bare-name same-document reference (<c>#id</c>, an XML name) to an element that is the <c>KeyInfo</c> or an
/// <c>Object</c> child of the <c>Signature</c>, or inside such an <c>Object</c> (<see cref="ResolveSameDocument"/>). A reference of a manifest must name
/// a part of the package; <see cref="PackagePartResolver"/> checks that, and <see cref="ClassifyPartReference"/> tells an external reference from a
/// malformed one. Each target, element or part, is resolved at most once (<see cref="ClaimElement"/>, <see cref="ClaimPart"/>). XSLT, XPath, XPath
/// Filter 2.0 and enveloped-signature transforms are rejected without being run (<see cref="CheckTransforms"/>).
/// </para>
/// </remarks>
internal sealed class ReferenceGuard
{
    /// <summary>XSLT.</summary>
    internal const string XsltTransform = "http://www.w3.org/TR/1999/REC-xslt-19991116";

    /// <summary>XPath filtering.</summary>
    internal const string XPathTransform = "http://www.w3.org/TR/1999/REC-xpath-19991116";

    /// <summary>XPath Filter 2.0.</summary>
    internal const string XPathFilter2Transform = "http://www.w3.org/2002/06/xmldsig-filter2";

    /// <summary>The enveloped-signature transform.</summary>
    internal const string EnvelopedSignatureTransform = "http://www.w3.org/2000/09/xmldsig#enveloped-signature";

    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private const string DsigNamespace = "http://www.w3.org/2000/09/xmldsig#";

    // FR-SEC-234: transforms that can run code, select arbitrary content or move the signature are never applied.
    private static readonly HashSet<string> s_forbiddenTransforms = new(StringComparer.Ordinal)
    {
        XsltTransform,
        XPathTransform,
        XPathFilter2Transform,
        EnvelopedSignatureTransform,
    };

    private readonly XmlElement _signature;
    private readonly Dictionary<string, XmlElement> _ids;
    private readonly List<string> _duplicateIds;
    private readonly HashSet<XmlElement> _claimedElements = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<PartName> _claimedParts = [];

    private ReferenceGuard(XmlElement signature, Dictionary<string, XmlElement> ids, List<string> duplicateIds, bool hasDocumentType)
    {
        _signature = signature;
        _ids = ids;
        _duplicateIds = duplicateIds;
        HasDocumentType = hasDocumentType;
    }

    /// <summary>Gets the identifiers that more than one element carries, each once, in document order of their second occurrence.</summary>
    internal IReadOnlyList<string> DuplicateIds => _duplicateIds;

    /// <summary>Gets a value indicating whether the signature document has a document type declaration or an entity reference.</summary>
    internal bool HasDocumentType { get; }

    /// <summary>Gets a value indicating whether the signature is rejected as a whole: a duplicate identifier or a DTD.</summary>
    internal bool RejectsDocument => _duplicateIds.Count > 0 || HasDocumentType;

    /// <summary>Gets the first rule that the signature document breaks, or <see cref="ReferenceGuardViolation.None"/>.</summary>
    internal ReferenceGuardViolation DocumentViolation =>
        HasDocumentType ? ReferenceGuardViolation.DocumentTypeDeclaration : _duplicateIds.Count > 0 ? ReferenceGuardViolation.DuplicateId : ReferenceGuardViolation.None;

    /// <summary>Gets the <c>Signature</c> element that the guard serves.</summary>
    internal XmlElement Signature => _signature;

    /// <summary>Indexes the identifiers of a signature.</summary>
    /// <param name="signature">The signature, as <see cref="OpcSignatureLocator"/> loaded it.</param>
    /// <returns>The guard.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="signature"/> is <see langword="null"/>.</exception>
    internal static ReferenceGuard Create(LocatedSignature signature)
    {
        ArgumentNullException.ThrowIfNull(signature);
        XmlDocument document = signature.Document;
        bool hasDocumentType = document.DocumentType is not null;
        var ids = new Dictionary<string, XmlElement>(StringComparer.Ordinal);
        var duplicates = new List<string>();
        var duplicateSet = new HashSet<string>(StringComparer.Ordinal);
        XmlElement root = signature.Element;
        for (XmlNode? node = root; node is not null; node = NextInDocumentOrder(node, root))
        {
            if (node.NodeType == XmlNodeType.EntityReference)
            {
                hasDocumentType = true;
            }

            if (node is not XmlElement element)
            {
                continue;
            }

            // Id="x" and ID="x" on one element name the same element, so a value counts once per element.
            foreach (XmlAttribute attribute in element.Attributes)
            {
                if (IsIdAttribute(attribute)
                    && !ids.TryAdd(attribute.Value, element)
                    && !ReferenceEquals(ids[attribute.Value], element)
                    && duplicateSet.Add(attribute.Value))
                {
                    duplicates.Add(attribute.Value);
                }
            }
        }

        return new ReferenceGuard(root, ids, duplicates, hasDocumentType);
    }

    /// <summary>Tells whether a transform is one that FR-SEC-234 forbids.</summary>
    /// <param name="algorithm">The <c>Algorithm</c> of a <c>Transform</c>.</param>
    /// <returns><see langword="true"/> for XSLT, XPath, XPath Filter 2.0 and the enveloped-signature transform.</returns>
    internal static bool IsForbiddenTransform(string algorithm)
    {
        ArgumentNullException.ThrowIfNull(algorithm);
        return s_forbiddenTransforms.Contains(algorithm);
    }

    /// <summary>Checks the transforms of a reference before anything is resolved (FR-SEC-234).</summary>
    /// <param name="algorithms">The <c>Algorithm</c> of each <c>Transform</c>, in order.</param>
    /// <returns><see cref="ReferenceGuardViolation.ForbiddenTransform"/> when any is forbidden, wherever it is in the chain.</returns>
    internal static ReferenceGuardViolation CheckTransforms(IEnumerable<string> algorithms)
    {
        ArgumentNullException.ThrowIfNull(algorithms);
        foreach (string algorithm in algorithms)
        {
            if (IsForbiddenTransform(algorithm))
            {
                return ReferenceGuardViolation.ForbiddenTransform;
            }
        }

        return ReferenceGuardViolation.None;
    }

    /// <summary>
    /// Tells why the <c>URI</c> of a manifest reference that <see cref="PackagePartResolver.TryParse"/> rejected is not a part name: an absolute URI or a
    /// network path points outside the package, a same-document reference is not a part, the rest is malformed.
    /// </summary>
    /// <param name="uri">The <c>URI</c> attribute.</param>
    /// <returns><see cref="ReferenceGuardViolation.ExternalReference"/> for a URI with a scheme or an authority, <see cref="ReferenceGuardViolation.None"/> otherwise.</returns>
    internal static ReferenceGuardViolation ClassifyPartReference(string? uri)
    {
        return uri is not null && (uri.StartsWith("//", StringComparison.Ordinal) || HasScheme(uri)) ? ReferenceGuardViolation.ExternalReference : ReferenceGuardViolation.None;
    }

    /// <summary>Looks up the element that carries an identifier.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="element">The element when exactly one carries it, otherwise <see langword="null"/>.</param>
    /// <returns>Whether no, one or more elements carry it.</returns>
    internal IdLookup Find(string id, out XmlElement? element)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (_duplicateIds.Contains(id))
        {
            element = null;
            return IdLookup.Duplicated;
        }

        return _ids.TryGetValue(id, out element) ? IdLookup.Unique : IdLookup.Missing;
    }

    /// <summary>
    /// Resolves the <c>URI</c> of a <c>SignedInfo</c> reference to the element of the signature that it names, and claims the element so that a second
    /// reference to it is <see cref="ReferenceGuardViolation.RepeatedResolution"/>.
    /// </summary>
    /// <param name="uri">The <c>URI</c> attribute, or <see langword="null"/> when it is absent (which XML-DSig leaves to the application; here it is external).</param>
    /// <param name="target">The element, or <see langword="null"/> when a rule is broken.</param>
    /// <returns>The rule that is broken, or <see cref="ReferenceGuardViolation.None"/>.</returns>
    internal ReferenceGuardViolation ResolveSameDocument(string? uri, out XmlElement? target)
    {
        target = null;
        if (uri is null)
        {
            return ReferenceGuardViolation.ExternalReference;
        }

        if (uri.Length == 0)
        {
            return ReferenceGuardViolation.WholeDocumentReference;
        }

        if (uri[0] != '#')
        {
            return ReferenceGuardViolation.ExternalReference;
        }

        string id = uri[1..];
        if (id.StartsWith("xpointer(", StringComparison.Ordinal) || !IsName(id))
        {
            return ReferenceGuardViolation.XPointerReference;
        }

        switch (Find(id, out XmlElement? element))
        {
            case IdLookup.Missing:
                return ReferenceGuardViolation.TargetMissing;
            case IdLookup.Duplicated:
                return ReferenceGuardViolation.DuplicateId;
            default:
                break;
        }

        if (!IsSignableTarget(element!))
        {
            return ReferenceGuardViolation.TargetMisplaced;
        }

        if (!ClaimElement(element!))
        {
            return ReferenceGuardViolation.RepeatedResolution;
        }

        target = element;
        return ReferenceGuardViolation.None;
    }

    /// <summary>Claims an element of the signature for one resolution.</summary>
    /// <param name="element">The element.</param>
    /// <returns><see langword="false"/> when it was claimed before.</returns>
    internal bool ClaimElement(XmlElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return _claimedElements.Add(element);
    }

    /// <summary>Claims a part of the package for one resolution.</summary>
    /// <param name="part">The part, compared as part names compare (ASCII case-insensitively).</param>
    /// <returns><see langword="false"/> when it was claimed before.</returns>
    internal bool ClaimPart(PartName part)
    {
        return _claimedParts.Add(part);
    }

    /// <summary>Tells whether an element is an XML-DSig <c>Object</c> child of the <c>Signature</c>.</summary>
    /// <param name="element">The element.</param>
    /// <returns><see langword="true"/> for such an object.</returns>
    internal bool IsSignatureObject(XmlElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return IsDsig(element, "Object") && ReferenceEquals(element.ParentNode, _signature);
    }

    // A signed object is the KeyInfo or an Object child of the Signature, or anything inside such an Object; never the Signature itself, the SignedInfo
    // or the SignatureValue, and nothing inside the SignedInfo or the KeyInfo.
    private bool IsSignableTarget(XmlElement element)
    {
        if (IsDsig(element, "KeyInfo") && ReferenceEquals(element.ParentNode, _signature))
        {
            return true;
        }

        for (XmlNode? node = element; node is XmlElement current; node = current.ParentNode)
        {
            if (IsSignatureObject(current))
            {
                return true;
            }

            if (ReferenceEquals(current, _signature))
            {
                return false;
            }
        }

        return false;
    }

    private static bool IsIdAttribute(XmlAttribute attribute)
    {
        return attribute.NamespaceURI.Length == 0
            ? attribute.LocalName is "Id" or "ID" or "id"
            : string.Equals(attribute.NamespaceURI, XmlNamespace, StringComparison.Ordinal) && string.Equals(attribute.LocalName, "id", StringComparison.Ordinal);
    }

    private static bool IsName(string id)
    {
        if (id.Length == 0)
        {
            return false;
        }

        try
        {
            XmlConvert.VerifyNCName(id);
            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    // RFC 3986: scheme = ALPHA *( ALPHA / DIGIT / "+" / "-" / "." ) ":"
    private static bool HasScheme(string uri)
    {
        int colon = uri.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || !char.IsAsciiLetter(uri[0]))
        {
            return false;
        }

        for (int i = 1; i < colon; i++)
        {
            char c = uri[i];
            if (!char.IsAsciiLetterOrDigit(c) && c is not '+' and not '-' and not '.')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDsig(XmlNode node, string localName)
    {
        return node.NodeType == XmlNodeType.Element
            && string.Equals(node.LocalName, localName, StringComparison.Ordinal)
            && string.Equals(node.NamespaceURI, DsigNamespace, StringComparison.Ordinal);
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
}
