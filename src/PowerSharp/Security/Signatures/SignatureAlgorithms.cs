// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Formats.Asn1;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>A digest algorithm of XML-DSig that the verifier computes (FR-SEC-113, SR-SEC-011).</summary>
internal sealed class DigestAlgorithm
{
    /// <summary>The XML-DSig identifier of SHA-1, accepted for verification only.</summary>
    internal const string Sha1Uri = "http://www.w3.org/2000/09/xmldsig#sha1";

    /// <summary>The XML Encryption identifier of SHA-256.</summary>
    internal const string Sha256Uri = "http://www.w3.org/2001/04/xmlenc#sha256";

    /// <summary>The RFC 9231 identifier of SHA-384.</summary>
    internal const string Sha384Uri = "http://www.w3.org/2001/04/xmldsig-more#sha384";

    /// <summary>The XML Encryption identifier of SHA-512.</summary>
    internal const string Sha512Uri = "http://www.w3.org/2001/04/xmlenc#sha512";

    private DigestAlgorithm(string uri, HashAlgorithmName name, int size)
    {
        Uri = uri;
        Name = name;
        SizeInBytes = size;
    }

    /// <summary>Gets SHA-1 (verify-only, PS3205).</summary>
    internal static DigestAlgorithm Sha1 { get; } = new(Sha1Uri, HashAlgorithmName.SHA1, 20);

    /// <summary>Gets SHA-256.</summary>
    internal static DigestAlgorithm Sha256 { get; } = new(Sha256Uri, HashAlgorithmName.SHA256, 32);

    /// <summary>Gets SHA-384.</summary>
    internal static DigestAlgorithm Sha384 { get; } = new(Sha384Uri, HashAlgorithmName.SHA384, 48);

    /// <summary>Gets SHA-512.</summary>
    internal static DigestAlgorithm Sha512 { get; } = new(Sha512Uri, HashAlgorithmName.SHA512, 64);

    /// <summary>Gets the identifier of the algorithm in a <c>DigestMethod</c>.</summary>
    internal string Uri { get; }

    /// <summary>Gets the name of the hash.</summary>
    internal HashAlgorithmName Name { get; }

    /// <summary>Gets the size of a digest in bytes.</summary>
    internal int SizeInBytes { get; }

    /// <summary>Gets a value indicating whether the algorithm is SHA-1, which is accepted for verification only (FR-SEC-113).</summary>
    internal bool IsSha1 => ReferenceEquals(this, Sha1);

    /// <summary>Creates an incremental hash of the algorithm.</summary>
    /// <returns>A new hash object; the caller disposes it.</returns>
    internal HashAlgorithm CreateHash()
    {
        if (IsSha1)
        {
#pragma warning disable CA5350 // XML-DSig allows SHA-1 digests; they are verified, never produced, and the caller's policy decides whether they are acceptable (FR-SEC-113).
            return System.Security.Cryptography.SHA1.Create();
#pragma warning restore CA5350
        }

        return SizeInBytes switch
        {
            32 => SHA256.Create(),
            48 => SHA384.Create(),
            _ => SHA512.Create(),
        };
    }

    /// <summary>Hashes bytes with the algorithm.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The digest.</returns>
    internal byte[] HashData(ReadOnlySpan<byte> data)
    {
        if (IsSha1)
        {
#pragma warning disable CA5350 // Verification of SHA-1 digests only (FR-SEC-113).
            return System.Security.Cryptography.SHA1.HashData(data);
#pragma warning restore CA5350
        }

        return SizeInBytes switch
        {
            32 => SHA256.HashData(data),
            48 => SHA384.HashData(data),
            _ => SHA512.HashData(data),
        };
    }
}

/// <summary>
/// A canonicalization algorithm of XML-DSig that the verifier applies: inclusive Canonical XML 1.0 or 1.1, or Exclusive Canonical XML 1.0, each with or
/// without comments (spec 32 section 6.3 step 2).
/// </summary>
internal sealed class CanonicalizationAlgorithm
{
    /// <summary>Inclusive Canonical XML 1.0.</summary>
    internal const string C14N10Uri = "http://www.w3.org/TR/2001/REC-xml-c14n-20010315";

    /// <summary>Inclusive Canonical XML 1.0 with comments.</summary>
    internal const string C14N10WithCommentsUri = "http://www.w3.org/TR/2001/REC-xml-c14n-20010315#WithComments";

    /// <summary>Canonical XML 1.1.</summary>
    internal const string C14N11Uri = "http://www.w3.org/2006/12/xml-c14n11";

    /// <summary>Canonical XML 1.1 with comments.</summary>
    internal const string C14N11WithCommentsUri = "http://www.w3.org/2006/12/xml-c14n11#WithComments";

    /// <summary>Exclusive Canonical XML 1.0.</summary>
    internal const string ExclusiveUri = "http://www.w3.org/2001/10/xml-exc-c14n#";

    /// <summary>Exclusive Canonical XML 1.0 with comments.</summary>
    internal const string ExclusiveWithCommentsUri = "http://www.w3.org/2001/10/xml-exc-c14n#WithComments";

    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    private CanonicalizationAlgorithm(string uri, bool exclusive, bool withComments, bool version11)
    {
        Uri = uri;
        IsExclusive = exclusive;
        WithComments = withComments;
        IsVersion11 = version11;
    }

    /// <summary>Gets inclusive Canonical XML 1.0, the default of XML-DSig for turning a node-set into octets.</summary>
    internal static CanonicalizationAlgorithm C14N10 { get; } = new(C14N10Uri, exclusive: false, withComments: false, version11: false);

    /// <summary>Gets Exclusive XML Canonicalization 1.0 without comments.</summary>
    internal static CanonicalizationAlgorithm Exclusive { get; } = new(ExclusiveUri, exclusive: true, withComments: false, version11: false);

    /// <summary>Gets the identifier of the algorithm.</summary>
    internal string Uri { get; }

    /// <summary>Gets a value indicating whether the algorithm is Exclusive Canonical XML.</summary>
    internal bool IsExclusive { get; }

    /// <summary>Gets a value indicating whether comments are kept.</summary>
    internal bool WithComments { get; }

    /// <summary>Gets a value indicating whether the algorithm is Canonical XML 1.1.</summary>
    internal bool IsVersion11 { get; }

    /// <summary>Maps an identifier to its algorithm.</summary>
    /// <param name="uri">The <c>Algorithm</c> of a <c>Transform</c> or <c>CanonicalizationMethod</c>.</param>
    /// <returns>The algorithm, or <see langword="null"/> when the identifier is not a canonicalization that the verifier applies.</returns>
    internal static CanonicalizationAlgorithm? FromUri(string? uri)
    {
        return uri switch
        {
            C14N10Uri => C14N10,
            C14N10WithCommentsUri => new CanonicalizationAlgorithm(uri, exclusive: false, withComments: true, version11: false),
            C14N11Uri => new CanonicalizationAlgorithm(uri, exclusive: false, withComments: false, version11: true),
            C14N11WithCommentsUri => new CanonicalizationAlgorithm(uri, exclusive: false, withComments: true, version11: true),
            ExclusiveUri => Exclusive,
            ExclusiveWithCommentsUri => new CanonicalizationAlgorithm(uri, exclusive: true, withComments: true, version11: false),
            _ => null,
        };
    }

    /// <summary>
    /// Canonicalizes a whole document. For a whole document Canonical XML 1.1 and 1.0 give the same octets (they differ only for document subsets), so
    /// both are computed with the C14N 1.0 transform of <c>System.Security.Cryptography.Xml</c>.
    /// </summary>
    /// <param name="document">The document, read without a DTD and with white space preserved.</param>
    /// <param name="prefixList">The <c>InclusiveNamespaces</c> prefix list of exclusive canonicalization, or <see langword="null"/>.</param>
    /// <returns>The transform, loaded with the document.</returns>
    internal Transform Load(XmlDocument document, string? prefixList)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Load(document, WithComments, prefixList);
    }

    /// <summary>
    /// Canonicalizes an element and its descendants as the document subset that a same-document reference or <c>SignedInfo</c> denotes: the in-scope
    /// namespace declarations of the ancestors are carried to the element, and for inclusive Canonical XML 1.0 the <c>xml:</c> attributes of the
    /// ancestors too (for 1.1 only <c>xml:lang</c> and <c>xml:space</c>), as the specifications of the canonicalizations require of an apex element.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="includeComments">Whether comments are kept; a bare-name reference (<c>#id</c>) removes them whatever the algorithm says.</param>
    /// <param name="prefixList">The <c>InclusiveNamespaces</c> prefix list of exclusive canonicalization, or <see langword="null"/>.</param>
    /// <returns>The transform, loaded with a copy of the element in a document of its own.</returns>
    internal Transform LoadElement(XmlElement element, bool includeComments, string? prefixList)
    {
        ArgumentNullException.ThrowIfNull(element);
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        var copy = (XmlElement)document.ImportNode(element, deep: true);
        document.AppendChild(copy);
        CarryInheritedContext(element, copy);
        return Load(document, includeComments, prefixList);
    }

    /// <summary>Canonicalizes an element (<see cref="LoadElement"/>) and returns the octets.</summary>
    /// <param name="element">The element.</param>
    /// <param name="includeComments">Whether comments are kept.</param>
    /// <param name="prefixList">The prefix list of exclusive canonicalization, or <see langword="null"/>.</param>
    /// <returns>The canonical octets.</returns>
    internal byte[] CanonicalizeElement(XmlElement element, bool includeComments, string? prefixList)
    {
        Transform transform = LoadElement(element, includeComments, prefixList);
        using var output = (Stream)transform.GetOutput(typeof(Stream));
        using var buffer = new MemoryStream();
        output.CopyTo(buffer);
        return buffer.ToArray();
    }

    private Transform Load(XmlDocument document, bool includeComments, string? prefixList)
    {
        Transform transform = IsExclusive ? new XmlDsigExcC14NTransform(includeComments, prefixList) : new XmlDsigC14NTransform(includeComments);
        transform.LoadInput(document);
        return transform;
    }

    private void CarryInheritedContext(XmlElement original, XmlElement copy)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (XmlAttribute attribute in original.Attributes)
        {
            seen.Add(attribute.Name);
        }

        for (XmlNode? ancestor = original.ParentNode; ancestor is XmlElement element; ancestor = element.ParentNode)
        {
            foreach (XmlAttribute attribute in element.Attributes)
            {
                bool carried = string.Equals(attribute.NamespaceURI, XmlnsNamespace, StringComparison.Ordinal)
                    || (!IsExclusive
                        && string.Equals(attribute.NamespaceURI, XmlNamespace, StringComparison.Ordinal)
                        && (!IsVersion11 || attribute.LocalName is "lang" or "space"));
                if (carried && seen.Add(attribute.Name))
                {
                    XmlAttribute added = copy.OwnerDocument.CreateAttribute(attribute.Name, attribute.NamespaceURI);
                    added.Value = attribute.Value;
                    copy.Attributes.Append(added);
                }
            }
        }
    }
}

/// <summary>The kind of key and padding of a signature method.</summary>
internal enum SignatureKeyKind
{
    /// <summary>RSA with PKCS #1 v1.5 padding (RFC 8017 RSASSA-PKCS1-v1_5).</summary>
    RsaPkcs1,

    /// <summary>RSA with PSS padding and MGF1 with the digest of the method, salt as long as the digest and trailer field 1 (RFC 8017 RSASSA-PSS).</summary>
    RsaPss,

    /// <summary>ECDSA on P-256, P-384 or P-521, the value being <c>r</c> and <c>s</c> as fixed-length octet strings (FIPS 186-5, RFC 9231).</summary>
    Ecdsa,
}

/// <summary>A signature method that the verifier applies (FR-SEC-114, SR-SEC-011).</summary>
/// <param name="Uri">The <c>Algorithm</c> of the <c>SignatureMethod</c>.</param>
/// <param name="Kind">The key and padding.</param>
/// <param name="Digest">The digest of the method.</param>
internal sealed record XmlSignatureMethod(string Uri, SignatureKeyKind Kind, DigestAlgorithm Digest);

/// <summary>Whether a <c>SignatureMethod</c> is one the verifier applies.</summary>
internal enum SignatureMethodStatus
{
    /// <summary>The method is supported.</summary>
    Supported,

    /// <summary>The method is not supported (HMAC, DSA, another digest, PSS parameters .NET cannot apply): validity <c>Unsupported</c> with PS3204.</summary>
    Unsupported,

    /// <summary>The element has no <c>Algorithm</c>, or content that the method does not define.</summary>
    Malformed,
}

/// <summary>The outcome of checking a signature value against a public key.</summary>
internal enum SignatureValueStatus
{
    /// <summary>The value is a signature of the canonical <c>SignedInfo</c> with the key.</summary>
    Valid,

    /// <summary>The value is not a signature of the canonical <c>SignedInfo</c> with the key.</summary>
    Invalid,

    /// <summary>The value was not checked, because no certificate was given.</summary>
    NotChecked,

    /// <summary>The key of the certificate is not of the kind the method needs (an RSA method with an EC key, or the other way round).</summary>
    KeyMismatch,

    /// <summary>The key is of the right kind but not one the verifier supports (an EC curve other than P-256, P-384 and P-521).</summary>
    UnsupportedKey,

    /// <summary>The signature method is not supported or is malformed, or the <c>SignedInfo</c> has a canonicalization the verifier does not apply.</summary>
    UnsupportedAlgorithm,

    /// <summary>The <c>SignatureValue</c> is not Base64 text, or is longer than any supported key can produce.</summary>
    Malformed,
}

/// <summary>One algorithm that a signature uses, as the SHA-1 and unsupported-algorithm policy sees it (FR-SEC-113, FR-SEC-114).</summary>
/// <param name="Uri">The identifier as written.</param>
/// <param name="IsSupported">Whether the verifier applies the algorithm.</param>
/// <param name="IsSha1">Whether the algorithm is or uses SHA-1.</param>
internal readonly record struct AlgorithmUse(string Uri, bool IsSupported, bool IsSha1);

/// <summary>What the policy decided for the algorithms of one signature.</summary>
internal enum AlgorithmPolicyVerdict
{
    /// <summary>Every algorithm is supported and none uses SHA-1.</summary>
    Accepted,

    /// <summary>Every algorithm is supported; at least one uses SHA-1, which the caller allows (reported as PS3205, a weak-algorithm problem).</summary>
    AcceptedWithSha1,

    /// <summary>Every algorithm is supported; at least one uses SHA-1, which the caller does not allow: the signature fails.</summary>
    RejectedSha1,

    /// <summary>At least one algorithm is not supported: validity <c>Unsupported</c> with PS3204.</summary>
    Unsupported,
}

/// <summary>The outcome of the algorithm policy for one signature.</summary>
/// <param name="Verdict">The decision.</param>
/// <param name="Sha1Algorithms">The SHA-1 identifiers that the signature uses, each once, in the order met.</param>
/// <param name="UnsupportedAlgorithms">The unsupported identifiers, each once, in the order met.</param>
internal sealed record AlgorithmPolicyResult(AlgorithmPolicyVerdict Verdict, IReadOnlyList<string> Sha1Algorithms, IReadOnlyList<string> UnsupportedAlgorithms);

/// <summary>
/// The algorithms of OPC signatures: digest, canonicalization and signature-method identifiers mapped to the hashes, canonicalizations and verifiers
/// of .NET, and the SHA-1 policy (spec 32 section 4.7, FR-SEC-113, FR-SEC-114, SR-SEC-011; XML-DSig 1.1; RFC 9231).
/// </summary>
/// <remarks>
/// <para>
/// Digests: SHA-256 and SHA-512 by their XML Encryption identifiers, SHA-384 by its RFC 9231 identifier, and SHA-1 by its XML-DSig identifier for
/// verification only. Signature methods: RSA PKCS #1 v1.5 (<c>rsa-sha1</c> of XML-DSig, <c>rsa-sha256</c>, <c>rsa-sha384</c> and <c>rsa-sha512</c> of
/// RFC 9231), RSA-PSS (the <c>sha*-rsa-MGF1</c> identifiers of RFC 9231, and <c>rsa-pss</c> with <c>RSAPSSParams</c> when the parameters are the ones
/// .NET applies: MGF1 with the digest of the method, a salt as long as the digest, trailer field 1), and ECDSA (<c>ecdsa-sha*</c> of RFC 9231) on
/// P-256, P-384 and P-521 with the value as <c>r</c> followed by <c>s</c>. SHA-1 variants of each are accepted on read only (SR-SEC-011). Every other
/// identifier is unsupported. Nothing is created by name through <c>CryptoConfig</c>: the mapping is a fixed table, so it is trimming and NativeAOT safe
/// (NFR-SEC-005).
/// </para>
/// <para>
/// <see cref="ApplyPolicy"/> decides for all the algorithms of a signature at once: an unsupported algorithm makes the validity <c>Unsupported</c> and
/// reports PS3204; SHA-1 reports PS3205 (info) and is accepted as a weak algorithm when <c>AllowSha1</c> is set, and fails otherwise.
/// </para>
/// </remarks>
internal static class SignatureAlgorithms
{
    /// <summary>RSA PKCS #1 v1.5 with SHA-1 (XML-DSig; verify-only).</summary>
    internal const string RsaSha1 = "http://www.w3.org/2000/09/xmldsig#rsa-sha1";

    /// <summary>RSA PKCS #1 v1.5 with SHA-256 (RFC 9231).</summary>
    internal const string RsaSha256 = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256";

    /// <summary>RSA PKCS #1 v1.5 with SHA-384 (RFC 9231).</summary>
    internal const string RsaSha384 = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha384";

    /// <summary>RSA PKCS #1 v1.5 with SHA-512 (RFC 9231).</summary>
    internal const string RsaSha512 = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha512";

    /// <summary>ECDSA with SHA-1 (RFC 9231; verify-only).</summary>
    internal const string EcdsaSha1 = "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha1";

    /// <summary>ECDSA with SHA-256 (RFC 9231).</summary>
    internal const string EcdsaSha256 = "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256";

    /// <summary>ECDSA with SHA-384 (RFC 9231).</summary>
    internal const string EcdsaSha384 = "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha384";

    /// <summary>ECDSA with SHA-512 (RFC 9231).</summary>
    internal const string EcdsaSha512 = "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha512";

    /// <summary>RSA-PSS with SHA-1 and MGF1 (RFC 9231; verify-only).</summary>
    internal const string Sha1RsaMgf1 = "http://www.w3.org/2007/05/xmldsig-more#sha1-rsa-MGF1";

    /// <summary>RSA-PSS with SHA-256 and MGF1 (RFC 9231).</summary>
    internal const string Sha256RsaMgf1 = "http://www.w3.org/2007/05/xmldsig-more#sha256-rsa-MGF1";

    /// <summary>RSA-PSS with SHA-384 and MGF1 (RFC 9231).</summary>
    internal const string Sha384RsaMgf1 = "http://www.w3.org/2007/05/xmldsig-more#sha384-rsa-MGF1";

    /// <summary>RSA-PSS with SHA-512 and MGF1 (RFC 9231).</summary>
    internal const string Sha512RsaMgf1 = "http://www.w3.org/2007/05/xmldsig-more#sha512-rsa-MGF1";

    /// <summary>RSA-PSS with explicit parameters (RFC 9231).</summary>
    internal const string RsaPss = "http://www.w3.org/2007/05/xmldsig-more#rsa-pss";

    /// <summary>The namespace of <c>RSAPSSParams</c> (RFC 9231).</summary>
    internal const string PssNamespace = "http://www.w3.org/2007/05/xmldsig-more#";

    /// <summary>The MGF1 mask generation function (RFC 9231).</summary>
    internal const string Mgf1 = "http://www.w3.org/2007/05/xmldsig-more#MGF1";

    /// <summary>The XML-DSig namespace.</summary>
    internal const string DsigNamespace = "http://www.w3.org/2000/09/xmldsig#";

    // RSA 16,384-bit signatures are 2,048 bytes and 2,732 Base64 characters; the rest is room for the white space that base64Binary allows.
    private const int MaxSignatureValueChars = 16 * 1024;
    private const int MaxSignatureValueBytes = 2048;
    private const int MaxPssParameterChars = 16;

    /// <summary>The object identifier of an RSA key (RFC 8017).</summary>
    internal const string RsaOid = "1.2.840.113549.1.1.1";
    /// <summary>The object identifier of a key that is restricted to RSASSA-PSS (RFC 8017).</summary>
    internal const string RsaPssOid = "1.2.840.113549.1.1.10";
    /// <summary>The object identifier of an elliptic-curve key (RFC 5480).</summary>
    internal const string EcPublicKeyOid = "1.2.840.10045.2.1";
    private const string P256Oid = "1.2.840.10045.3.1.7";
    private const string P384Oid = "1.3.132.0.34";
    private const string P521Oid = "1.3.132.0.35";

    /// <summary>Maps a <c>DigestMethod</c> identifier to its algorithm (FR-SEC-113).</summary>
    /// <param name="uri">The identifier.</param>
    /// <param name="digest">The algorithm, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for SHA-1, SHA-256, SHA-384 and SHA-512.</returns>
    internal static bool TryGetDigest(string? uri, out DigestAlgorithm? digest)
    {
        digest = uri switch
        {
            DigestAlgorithm.Sha1Uri => DigestAlgorithm.Sha1,
            DigestAlgorithm.Sha256Uri => DigestAlgorithm.Sha256,
            DigestAlgorithm.Sha384Uri => DigestAlgorithm.Sha384,
            DigestAlgorithm.Sha512Uri => DigestAlgorithm.Sha512,
            _ => null,
        };
        return digest is not null;
    }

    /// <summary>Reads a <c>SignatureMethod</c> element (FR-SEC-114).</summary>
    /// <param name="signatureMethod">The element.</param>
    /// <param name="method">The method, or <see langword="null"/> unless the result is <see cref="SignatureMethodStatus.Supported"/>.</param>
    /// <returns>Whether the method is supported.</returns>
    internal static SignatureMethodStatus ReadSignatureMethod(XmlElement signatureMethod, out XmlSignatureMethod? method)
    {
        ArgumentNullException.ThrowIfNull(signatureMethod);
        method = null;
        if (signatureMethod.GetAttributeNode("Algorithm") is not { } algorithm)
        {
            return SignatureMethodStatus.Malformed;
        }

        string uri = algorithm.Value;
        if (string.Equals(uri, RsaPss, StringComparison.Ordinal))
        {
            return ReadPssParameters(signatureMethod, out method);
        }

        if (!HasNoContent(signatureMethod))
        {
            return IsKnownFixedMethod(uri) ? SignatureMethodStatus.Malformed : SignatureMethodStatus.Unsupported;
        }

        method = uri switch
        {
            RsaSha1 => new XmlSignatureMethod(uri, SignatureKeyKind.RsaPkcs1, DigestAlgorithm.Sha1),
            RsaSha256 => new XmlSignatureMethod(uri, SignatureKeyKind.RsaPkcs1, DigestAlgorithm.Sha256),
            RsaSha384 => new XmlSignatureMethod(uri, SignatureKeyKind.RsaPkcs1, DigestAlgorithm.Sha384),
            RsaSha512 => new XmlSignatureMethod(uri, SignatureKeyKind.RsaPkcs1, DigestAlgorithm.Sha512),
            EcdsaSha1 => new XmlSignatureMethod(uri, SignatureKeyKind.Ecdsa, DigestAlgorithm.Sha1),
            EcdsaSha256 => new XmlSignatureMethod(uri, SignatureKeyKind.Ecdsa, DigestAlgorithm.Sha256),
            EcdsaSha384 => new XmlSignatureMethod(uri, SignatureKeyKind.Ecdsa, DigestAlgorithm.Sha384),
            EcdsaSha512 => new XmlSignatureMethod(uri, SignatureKeyKind.Ecdsa, DigestAlgorithm.Sha512),
            Sha1RsaMgf1 => new XmlSignatureMethod(uri, SignatureKeyKind.RsaPss, DigestAlgorithm.Sha1),
            Sha256RsaMgf1 => new XmlSignatureMethod(uri, SignatureKeyKind.RsaPss, DigestAlgorithm.Sha256),
            Sha384RsaMgf1 => new XmlSignatureMethod(uri, SignatureKeyKind.RsaPss, DigestAlgorithm.Sha384),
            Sha512RsaMgf1 => new XmlSignatureMethod(uri, SignatureKeyKind.RsaPss, DigestAlgorithm.Sha512),
            _ => null,
        };
        return method is null ? SignatureMethodStatus.Unsupported : SignatureMethodStatus.Supported;
    }

    /// <summary>
    /// Reads the Base64 text of a <c>SignatureValue</c> (base64Binary: white space allowed), at most the length of a signature of a 16,384-bit key.
    /// </summary>
    /// <param name="signatureValue">The element.</param>
    /// <returns>The bytes, or <see langword="null"/> when the element has child elements, is too long or is not Base64.</returns>
    internal static byte[]? ReadSignatureValue(XmlElement signatureValue)
    {
        ArgumentNullException.ThrowIfNull(signatureValue);
        for (XmlNode? child = signatureValue.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child.NodeType == XmlNodeType.Element)
            {
                return null;
            }
        }

        string text = signatureValue.InnerText;
        if (text.Length > MaxSignatureValueChars)
        {
            return null;
        }

        byte[] buffer = new byte[MaxSignatureValueBytes];
        return Convert.TryFromBase64String(text, buffer, out int written) && written > 0 ? buffer.AsSpan(0, written).ToArray() : null;
    }

    /// <summary>Checks a signature value over the digest of the canonical <c>SignedInfo</c> with the public key of a certificate (FR-SEC-114).</summary>
    /// <param name="method">The signature method.</param>
    /// <param name="certificate">The signing certificate; only its public key is used.</param>
    /// <param name="hash">The digest of the canonical <c>SignedInfo</c> with <see cref="XmlSignatureMethod.Digest"/>.</param>
    /// <param name="signature">The signature value.</param>
    /// <returns><see cref="SignatureValueStatus.Valid"/>, <see cref="SignatureValueStatus.Invalid"/>, <see cref="SignatureValueStatus.KeyMismatch"/> or <see cref="SignatureValueStatus.UnsupportedKey"/>.</returns>
    internal static SignatureValueStatus VerifySignatureValue(XmlSignatureMethod method, X509Certificate2 certificate, ReadOnlySpan<byte> hash, ReadOnlySpan<byte> signature)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(certificate);
        string keyOid = certificate.PublicKey.Oid.Value ?? string.Empty;
        try
        {
            if (method.Kind == SignatureKeyKind.Ecdsa)
            {
                if (!string.Equals(keyOid, EcPublicKeyOid, StringComparison.Ordinal))
                {
                    return SignatureValueStatus.KeyMismatch;
                }

                if (certificate.PublicKey.EncodedParameters?.RawData is not { } curve || !IsSupportedCurve(curve))
                {
                    return SignatureValueStatus.UnsupportedKey;
                }

                using ECDsa? ecdsa = certificate.GetECDsaPublicKey();
                if (ecdsa is null)
                {
                    return SignatureValueStatus.UnsupportedKey;
                }

                return ecdsa.VerifyHash(hash, signature, DSASignatureFormat.IeeeP1363FixedFieldConcatenation) ? SignatureValueStatus.Valid : SignatureValueStatus.Invalid;
            }

            if (!string.Equals(keyOid, RsaOid, StringComparison.Ordinal) && !string.Equals(keyOid, RsaPssOid, StringComparison.Ordinal))
            {
                return SignatureValueStatus.KeyMismatch;
            }

            using RSA? rsa = certificate.GetRSAPublicKey();
            if (rsa is null)
            {
                return SignatureValueStatus.UnsupportedKey;
            }

            RSASignaturePadding padding = method.Kind == SignatureKeyKind.RsaPss ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1;
            return rsa.VerifyHash(hash, signature, method.Digest.Name, padding) ? SignatureValueStatus.Valid : SignatureValueStatus.Invalid;
        }
        catch (CryptographicException)
        {
            // A key that the platform cannot import, or a value of a length that the key cannot have: either way not a signature of this key.
            return SignatureValueStatus.Invalid;
        }
    }

    /// <summary>Gets the policy view of a <c>DigestMethod</c> identifier.</summary>
    /// <param name="uri">The identifier.</param>
    /// <returns>The use.</returns>
    internal static AlgorithmUse DigestUse(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        return TryGetDigest(uri, out DigestAlgorithm? digest) ? new AlgorithmUse(uri, true, digest!.IsSha1) : new AlgorithmUse(uri, false, false);
    }

    /// <summary>Gets the policy view of a signature method that was read.</summary>
    /// <param name="uri">The identifier.</param>
    /// <param name="status">What <see cref="ReadSignatureMethod"/> returned.</param>
    /// <param name="method">The method, when supported.</param>
    /// <returns>The use.</returns>
    internal static AlgorithmUse SignatureMethodUse(string uri, SignatureMethodStatus status, XmlSignatureMethod? method)
    {
        ArgumentNullException.ThrowIfNull(uri);
        return status == SignatureMethodStatus.Supported && method is not null
            ? new AlgorithmUse(uri, true, method.Digest.IsSha1)
            : new AlgorithmUse(uri, false, false);
    }

    /// <summary>
    /// Applies the SHA-1 and unsupported-algorithm policy to the algorithms of one signature (FR-SEC-113, FR-SEC-114): PS3204 (warning) once when an
    /// algorithm is unsupported, PS3205 (info) once when SHA-1 is used, whether or not it is allowed.
    /// </summary>
    /// <param name="uses">The algorithms of the signature: digest and signature methods, certificate digests, timestamp hashes.</param>
    /// <param name="allowSha1">The <c>AllowSha1</c> option of the caller.</param>
    /// <param name="scope">The operation, whose diagnostics receive the reports.</param>
    /// <param name="signaturePart">The signature part, the location of the reports.</param>
    /// <returns>The decision and the algorithms that led to it.</returns>
    internal static AlgorithmPolicyResult ApplyPolicy(IEnumerable<AlgorithmUse> uses, bool allowSha1, OperationScope scope, PartName signaturePart)
    {
        ArgumentNullException.ThrowIfNull(uses);
        ArgumentNullException.ThrowIfNull(scope);
        var sha1 = new List<string>();
        var unsupported = new List<string>();
        foreach (AlgorithmUse use in uses)
        {
            List<string>? list = !use.IsSupported ? unsupported : use.IsSha1 ? sha1 : null;
            if (list is not null && !list.Contains(use.Uri))
            {
                list.Add(use.Uri);
            }
        }

        var location = new DiagnosticLocation(PartName: MessageText.Sanitize(signaturePart.Value));
        if (unsupported.Count > 0)
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.SignatureUsesUnsupportedAlgorithm, location, deduplicationKey: signaturePart.Value);
        }

        if (sha1.Count > 0)
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.SignatureUsesSHA1, location, deduplicationKey: signaturePart.Value);
        }

        AlgorithmPolicyVerdict verdict = unsupported.Count > 0
            ? AlgorithmPolicyVerdict.Unsupported
            : sha1.Count == 0 ? AlgorithmPolicyVerdict.Accepted : allowSha1 ? AlgorithmPolicyVerdict.AcceptedWithSha1 : AlgorithmPolicyVerdict.RejectedSha1;
        return new AlgorithmPolicyResult(verdict, sha1, unsupported);
    }

    // RSAPSSParams (RFC 9231): DigestMethod (default SHA-256), MaskGenerationFunction (default MGF1, its DigestMethod defaulting to the digest of the
    // method), SaltLength (default the size of the digest), TrailerField (default 1), each optional and in that order. .NET verifies PSS with MGF1 over
    // the same digest, a salt as long as the digest and trailer field 1, so any other parameter is unsupported.
    private static SignatureMethodStatus ReadPssParameters(XmlElement signatureMethod, out XmlSignatureMethod? method)
    {
        method = null;
        List<XmlElement> children = ChildElements(signatureMethod, out bool text);
        if (text || children.Count > 1 || (children.Count == 1 && !Is(children[0], PssNamespace, "RSAPSSParams")))
        {
            return SignatureMethodStatus.Malformed;
        }

        XmlElement? parameters = children.Count == 1 ? children[0] : null;

        DigestAlgorithm digest = DigestAlgorithm.Sha256;
        DigestAlgorithm? mgfDigest = null;
        int? saltLength = null;
        int trailer = 1;
        if (parameters is not null)
        {
            int position = 0;
            List<XmlElement> parameterElements = ChildElements(parameters, out bool parameterText);
            if (parameterText)
            {
                return SignatureMethodStatus.Malformed;
            }

            foreach (XmlElement child in parameterElements)
            {
                if (position == 0 && Is(child, DsigNamespace, "DigestMethod"))
                {
                    if (!TryGetDigest(child.GetAttribute("Algorithm"), out DigestAlgorithm? named))
                    {
                        return child.HasAttribute("Algorithm") ? SignatureMethodStatus.Unsupported : SignatureMethodStatus.Malformed;
                    }

                    digest = named!;
                    position = 1;
                }
                else if (position <= 1 && Is(child, PssNamespace, "MaskGenerationFunction"))
                {
                    SignatureMethodStatus mgf = ReadMaskGeneration(child, out mgfDigest);
                    if (mgf != SignatureMethodStatus.Supported)
                    {
                        return mgf;
                    }

                    position = 2;
                }
                else if (position <= 2 && Is(child, PssNamespace, "SaltLength"))
                {
                    if (!TryReadInteger(child, out int value))
                    {
                        return SignatureMethodStatus.Malformed;
                    }

                    saltLength = value;
                    position = 3;
                }
                else if (position <= 3 && Is(child, PssNamespace, "TrailerField"))
                {
                    if (!TryReadInteger(child, out trailer))
                    {
                        return SignatureMethodStatus.Malformed;
                    }

                    position = 4;
                }
                else
                {
                    return SignatureMethodStatus.Malformed;
                }
            }
        }

        if ((mgfDigest is not null && !ReferenceEquals(mgfDigest, digest)) || (saltLength is { } salt && salt != digest.SizeInBytes) || trailer != 1)
        {
            return SignatureMethodStatus.Unsupported;
        }

        method = new XmlSignatureMethod(RsaPss, SignatureKeyKind.RsaPss, digest);
        return SignatureMethodStatus.Supported;
    }

    private static SignatureMethodStatus ReadMaskGeneration(XmlElement element, out DigestAlgorithm? digest)
    {
        digest = null;
        if (element.GetAttributeNode("Algorithm") is { } algorithm && !string.Equals(algorithm.Value, Mgf1, StringComparison.Ordinal))
        {
            return SignatureMethodStatus.Unsupported;
        }

        bool seen = false;
        List<XmlElement> children = ChildElements(element, out bool text);
        if (text)
        {
            return SignatureMethodStatus.Malformed;
        }

        foreach (XmlElement child in children)
        {
            if (seen || !Is(child, DsigNamespace, "DigestMethod"))
            {
                return SignatureMethodStatus.Malformed;
            }

            if (!TryGetDigest(child.GetAttribute("Algorithm"), out digest))
            {
                return child.HasAttribute("Algorithm") ? SignatureMethodStatus.Unsupported : SignatureMethodStatus.Malformed;
            }

            seen = true;
        }

        return SignatureMethodStatus.Supported;
    }

    private static bool TryReadInteger(XmlElement element, out int value)
    {
        value = 0;
        if (ChildElements(element, out _).Count > 0)
        {
            return false;
        }

        string text = element.InnerText.Trim();
        return text.Length is > 0 and <= MaxPssParameterChars && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static bool IsKnownFixedMethod(string uri)
    {
        return uri is RsaSha1 or RsaSha256 or RsaSha384 or RsaSha512 or EcdsaSha1 or EcdsaSha256 or EcdsaSha384 or EcdsaSha512
            or Sha1RsaMgf1 or Sha256RsaMgf1 or Sha384RsaMgf1 or Sha512RsaMgf1;
    }

    /// <summary>
    /// Tells whether the parameters of an elliptic-curve key, the object identifier of a named curve (RFC 5480), name P-256, P-384 or P-521, the
    /// curves that are supported (FR-SEC-114).
    /// </summary>
    /// <param name="parameters">The DER parameters.</param>
    /// <returns><see langword="true"/> for a supported curve.</returns>
    internal static bool IsSupportedCurve(byte[] parameters)
    {
        try
        {
            string curve = AsnDecoder.ReadObjectIdentifier(parameters, AsnEncodingRules.DER, out int consumed);
            return consumed == parameters.Length && curve is P256Oid or P384Oid or P521Oid;
        }
        catch (AsnContentException)
        {
            return false;
        }
    }

    private static bool HasNoContent(XmlElement element)
    {
        return ChildElements(element, out bool text).Count == 0 && !text;
    }

    // The child elements; text tells whether there is text other than white space among the children.
    private static List<XmlElement> ChildElements(XmlElement element, out bool text)
    {
        var elements = new List<XmlElement>();
        text = false;
        for (XmlNode? child = element.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is XmlElement childElement)
            {
                elements.Add(childElement);
            }
            else if (child.NodeType is XmlNodeType.Text or XmlNodeType.CDATA && !string.IsNullOrWhiteSpace(child.Value))
            {
                text = true;
            }
        }

        return elements;
    }

    private static bool Is(XmlNode node, string namespaceUri, string localName)
    {
        return node.NodeType == XmlNodeType.Element
            && string.Equals(node.LocalName, localName, StringComparison.Ordinal)
            && string.Equals(node.NamespaceURI, namespaceUri, StringComparison.Ordinal);
    }
}
