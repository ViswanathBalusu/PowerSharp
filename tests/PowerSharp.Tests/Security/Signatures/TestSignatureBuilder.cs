// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// The test signer of the signature tests (T32.05.03, T32.05.04, T32.05.07): keys and certificates generated in the tests, and OPC signatures in the
/// shape PowerPoint writes (SR-SEC-010) built as text. Every element that a reference of <c>SignedInfo</c> names, and <c>SignedInfo</c> itself, is
/// written in its inclusive canonical form (Canonical XML 1.0: every in-scope namespace declared on it, namespace declarations then attributes in
/// order, start and end tags, no comments), so that the digest and the signature are computed over the text as written, independently of the
/// canonicalization of the code under test. <see cref="SignatureAlgorithmsTests"/> checks this with <c>SignedXml</c> as an oracle.
/// </summary>
internal sealed class TestSignatureBuilder
{
    internal const string Dsig = "http://www.w3.org/2000/09/xmldsig#";
    internal const string Xades = "http://uri.etsi.org/01903/v1.3.2#";
    internal const string Xades141 = "http://uri.etsi.org/01903/v1.4.1#";
    internal const string Mdssi = "http://schemas.openxmlformats.org/package/2006/digital-signature";
    internal const string Digsig = "http://schemas.microsoft.com/office/2006/digsig";
    internal const string C14N = "http://www.w3.org/TR/2001/REC-xml-c14n-20010315";
    internal const string ExcC14N = "http://www.w3.org/2001/10/xml-exc-c14n#";
    internal const string Sha1 = "http://www.w3.org/2000/09/xmldsig#sha1";
    internal const string Sha256 = "http://www.w3.org/2001/04/xmlenc#sha256";
    internal const string Sha384 = "http://www.w3.org/2001/04/xmldsig-more#sha384";
    internal const string Sha512 = "http://www.w3.org/2001/04/xmlenc#sha512";
    internal const string RsaSha256 = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256";
    internal const string SignedPropertiesType = "http://uri.etsi.org/01903#SignedProperties";
    internal const string ObjectType = "http://www.w3.org/2000/09/xmldsig#Object";

    internal const string PresentationXml = "<p:presentation xmlns:p=\"urn:p\"/>";
    internal const string PresentationReferenceUri = "/ppt/presentation.xml?ContentType=application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";

    private static readonly Lazy<RSA> s_rsa = new(static () => RSA.Create(2048));
    private static readonly Lazy<X509Certificate2> s_rsaCertificate = new(static () => SelfSigned(new CertificateRequest("CN=PowerSharp Test RSA", s_rsa.Value, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)));
    private static readonly Lazy<X509Certificate2> s_otherRsaCertificate = new(static () =>
    {
        using var rsa = RSA.Create(2048);
        return SelfSigned(new CertificateRequest("CN=PowerSharp Test Other", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    });

    private static readonly Lazy<X509Certificate2> s_tsaCertificate = new(static () =>
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=PowerSharp Test TSA", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.8")], critical: true));
        return SelfSigned(request);
    });

    private static readonly Dictionary<string, (ECDsa Key, X509Certificate2 Certificate)> s_ec = [];

    /// <summary>Gets the signature method; <see cref="SignatureMethodContent"/> goes inside it.</summary>
    public string SignatureMethod { get; set; } = RsaSha256;

    /// <summary>Gets the content of the <c>SignatureMethod</c> element (RSA-PSS parameters), written as is.</summary>
    public string SignatureMethodContent { get; set; } = string.Empty;

    /// <summary>Gets the canonicalization of <c>SignedInfo</c>.</summary>
    public string Canonicalization { get; set; } = C14N;

    /// <summary>Gets the digest of the references of <c>SignedInfo</c>.</summary>
    public string ReferenceDigest { get; set; } = Sha256;

    /// <summary>Gets a value indicating whether <c>SignedInfo</c> declares the XML-DSig namespace itself; when not, it inherits it from <c>Signature</c>.</summary>
    public bool SignedInfoDeclaresNamespace { get; set; } = true;

    /// <summary>Gets the manifest references, as written.</summary>
    public List<string> ManifestReferences { get; } = [];

    /// <summary>Gets the package <c>SignatureTime</c> (format, value), or <see langword="null"/> for none.</summary>
    public (string Format, string Value)? SignatureTime { get; set; } = ("YYYY-MM-DDThh:mm:ssTZD", "2026-12-01T10:00:00Z");

    /// <summary>Gets the content of <c>SignatureInfoV1</c>, or <see langword="null"/> for no Office object.</summary>
    public string? OfficeInfo { get; set; } = "<SetupID></SetupID><SignatureText></SignatureText><SignatureComments>Approved</SignatureComments><SignatureType>1</SignatureType>";

    /// <summary>Gets a value indicating whether XAdES qualifying properties are written.</summary>
    public bool Xades132 { get; set; } = true;

    /// <summary>Gets the XAdES <c>SigningTime</c> text, or <see langword="null"/> for none.</summary>
    public string? SigningTime { get; set; } = "2026-12-02T09:30:00Z";

    /// <summary>Gets the certificate whose digest the signing-certificate property carries; the signing certificate when <see langword="null"/>.</summary>
    public X509Certificate2? CertificateForDigest { get; set; }

    /// <summary>Gets the digest of the signing-certificate property.</summary>
    public string CertificateDigest { get; set; } = Sha256;

    /// <summary>Gets a value indicating whether <c>SigningCertificateV2</c> is written instead of <c>SigningCertificate</c>.</summary>
    public bool SigningCertificateV2 { get; set; } = true;

    /// <summary>Gets the certificate of a <c>SigningCertificate</c> written beside <c>SigningCertificateV2</c>, or <see langword="null"/> for none.</summary>
    public X509Certificate2? SecondSigningCertificate { get; set; }

    /// <summary>Gets a value indicating whether a <c>SignatureTimeStamp</c> is written.</summary>
    public bool Timestamp { get; set; }

    /// <summary>Gets a value indicating whether the time-stamp token carries the certificate of the time-stamping authority.</summary>
    public bool TimestampIncludesCertificate { get; set; } = true;

    /// <summary>Gets a value indicating whether the time-stamp token is for other bytes than the canonical <c>SignatureValue</c>.</summary>
    public bool TimestampOverOtherData { get; set; }

    /// <summary>Gets extra unsigned signature properties, written as is after the time-stamp.</summary>
    public string ExtraUnsignedProperties { get; set; } = string.Empty;

    /// <summary>Gets extra <c>SignedInfo</c> references, written as is after the generated ones (they are signed).</summary>
    public string ExtraSignedInfoReferences { get; set; } = string.Empty;

    /// <summary>Gets extra content written before the end of the <c>Signature</c> (not signed).</summary>
    public string ExtraSignatureContent { get; set; } = string.Empty;

    /// <summary>Gets the RSA test certificate.</summary>
    public static X509Certificate2 RsaCertificate => s_rsaCertificate.Value;

    /// <summary>Gets another RSA certificate, with another key.</summary>
    public static X509Certificate2 OtherRsaCertificate => s_otherRsaCertificate.Value;

    /// <summary>Gets the time-stamping authority certificate (with the critical time-stamping EKU).</summary>
    public static X509Certificate2 TsaCertificate => s_tsaCertificate.Value;

    /// <summary>Gets the ECDSA certificate of a curve.</summary>
    /// <param name="curve">The curve.</param>
    /// <returns>The certificate.</returns>
    public static X509Certificate2 EcCertificate(ECCurve curve)
    {
        return EcKey(curve).Certificate;
    }

    /// <summary>Signs with the RSA key, PKCS #1 v1.5.</summary>
    /// <param name="hash">The hash.</param>
    /// <returns>The signer.</returns>
    public static Func<byte[], byte[]> RsaPkcs1(HashAlgorithmName hash)
    {
        return data => s_rsa.Value.SignData(data, hash, RSASignaturePadding.Pkcs1);
    }

    /// <summary>Signs with the RSA key, PSS.</summary>
    /// <param name="hash">The hash.</param>
    /// <returns>The signer.</returns>
    public static Func<byte[], byte[]> RsaPss(HashAlgorithmName hash)
    {
        return data => s_rsa.Value.SignData(data, hash, RSASignaturePadding.Pss);
    }

    /// <summary>Signs with the ECDSA key of a curve, r and s as fixed-length octet strings.</summary>
    /// <param name="curve">The curve.</param>
    /// <param name="hash">The hash.</param>
    /// <returns>The signer.</returns>
    public static Func<byte[], byte[]> Ecdsa(ECCurve curve, HashAlgorithmName hash)
    {
        ECDsa key = EcKey(curve).Key;
        return data => key.SignData(data, hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }

    /// <summary>The digest of the presentation part, for a manifest reference.</summary>
    /// <returns>A manifest reference to the presentation part.</returns>
    public static string PresentationReference()
    {
        return "<Reference URI=\"" + PresentationReferenceUri + "\"><DigestMethod Algorithm=\"" + Sha256 + "\"></DigestMethod><DigestValue>"
            + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(PresentationXml))) + "</DigestValue></Reference>";
    }

    /// <summary>Builds the signature with the RSA key and PKCS #1 v1.5 SHA-256.</summary>
    /// <returns>The signature XML.</returns>
    public string Build()
    {
        return Build(RsaPkcs1(HashAlgorithmName.SHA256), RsaCertificate);
    }

    /// <summary>Builds the signature.</summary>
    /// <param name="sign">Signs the canonical <c>SignedInfo</c>.</param>
    /// <param name="certificate">The certificate written in <c>KeyInfo</c> and, unless <see cref="CertificateForDigest"/> is set, digested in the signed properties.</param>
    /// <returns>The signature XML.</returns>
    public string Build(Func<byte[], byte[]> sign, X509Certificate2 certificate)
    {
        string packageObject = "<Object xmlns=\"" + Dsig + "\" Id=\"idPackageObject\"><Manifest>" + string.Concat(ManifestReferences) + "</Manifest>"
            + (SignatureTime is { } time
                ? "<SignatureProperties><SignatureProperty Id=\"idSignatureTime\" Target=\"#idPackageSignature\">"
                    + "<mdssi:SignatureTime xmlns:mdssi=\"" + Mdssi + "\"><mdssi:Format>" + time.Format + "</mdssi:Format><mdssi:Value>" + time.Value
                    + "</mdssi:Value></mdssi:SignatureTime></SignatureProperty></SignatureProperties>"
                : string.Empty)
            + "</Object>";
        string? officeObject = OfficeInfo is null
            ? null
            : "<Object xmlns=\"" + Dsig + "\" Id=\"idOfficeObject\"><SignatureProperties><SignatureProperty Id=\"idOfficeV1Details\" Target=\"#idPackageSignature\">"
                + "<SignatureInfoV1 xmlns=\"" + Digsig + "\">" + OfficeInfo + "</SignatureInfoV1></SignatureProperty></SignatureProperties></Object>";

        string? signedProperties = null;
        if (Xades132)
        {
            X509Certificate2 digested = CertificateForDigest ?? certificate;
            string certificateElement = SigningCertificateV2 ? "SigningCertificateV2" : "SigningCertificate";
            signedProperties = "<xd:SignedProperties xmlns=\"" + Dsig + "\" xmlns:xd=\"" + Xades + "\" Id=\"idSignedProperties\"><xd:SignedSignatureProperties>"
                + (SigningTime is null ? string.Empty : "<xd:SigningTime>" + SigningTime + "</xd:SigningTime>")
                + (SecondSigningCertificate is null ? string.Empty : "<xd:SigningCertificate><xd:Cert><xd:CertDigest><DigestMethod Algorithm=\"" + CertificateDigest + "\"></DigestMethod><DigestValue>"
                    + Convert.ToBase64String(Hash(CertificateDigest, SecondSigningCertificate.RawData)) + "</DigestValue></xd:CertDigest></xd:Cert></xd:SigningCertificate>")
                + "<xd:" + certificateElement + "><xd:Cert><xd:CertDigest><DigestMethod Algorithm=\"" + CertificateDigest + "\"></DigestMethod><DigestValue>"
                + Convert.ToBase64String(Hash(CertificateDigest, digested.RawData)) + "</DigestValue></xd:CertDigest></xd:Cert></xd:" + certificateElement + ">"
                + "</xd:SignedSignatureProperties></xd:SignedProperties>";
        }

        string references = SignedInfoReference("#idPackageObject", ObjectType, packageObject, transform: false)
            + (officeObject is null ? string.Empty : SignedInfoReference("#idOfficeObject", ObjectType, officeObject, transform: false))
            + (signedProperties is null ? string.Empty : SignedInfoReference("#idSignedProperties", SignedPropertiesType, signedProperties, transform: true))
            + ExtraSignedInfoReferences;
        string signedInfoContent = "<CanonicalizationMethod Algorithm=\"" + Canonicalization + "\"></CanonicalizationMethod>"
            + "<SignatureMethod Algorithm=\"" + SignatureMethod + "\">" + SignatureMethodContent + "</SignatureMethod>" + references + "</SignedInfo>";
        string canonicalSignedInfo = "<SignedInfo xmlns=\"" + Dsig + "\">" + signedInfoContent;
        string writtenSignedInfo = SignedInfoDeclaresNamespace ? canonicalSignedInfo : "<SignedInfo>" + signedInfoContent;
        string signatureValue = Convert.ToBase64String(sign(Encoding.UTF8.GetBytes(canonicalSignedInfo)));

        string? xadesObject = null;
        if (signedProperties is not null)
        {
            string unsigned = string.Empty;
            if (Timestamp || ExtraUnsignedProperties.Length > 0)
            {
                string canonicalValue = "<SignatureValue xmlns=\"" + Dsig + "\">" + signatureValue + "</SignatureValue>";
                string token = Timestamp
                    ? "<xd:SignatureTimeStamp><CanonicalizationMethod Algorithm=\"" + C14N + "\"></CanonicalizationMethod><xd:EncapsulatedTimeStamp>"
                        + Convert.ToBase64String(CreateTimestampToken(Encoding.UTF8.GetBytes(TimestampOverOtherData ? canonicalValue + " " : canonicalValue), TimestampIncludesCertificate))
                        + "</xd:EncapsulatedTimeStamp></xd:SignatureTimeStamp>"
                    : string.Empty;
                unsigned = "<xd:UnsignedProperties><xd:UnsignedSignatureProperties>" + token + ExtraUnsignedProperties
                    + "</xd:UnsignedSignatureProperties></xd:UnsignedProperties>";
            }

            xadesObject = "<Object><xd:QualifyingProperties xmlns:xd=\"" + Xades + "\" Target=\"#idPackageSignature\">" + signedProperties + unsigned
                + "</xd:QualifyingProperties></Object>";
        }

        return "<Signature xmlns=\"" + Dsig + "\" Id=\"idPackageSignature\">" + writtenSignedInfo
            + "<SignatureValue>" + signatureValue + "</SignatureValue>"
            + "<KeyInfo><X509Data><X509Certificate>" + Convert.ToBase64String(certificate.RawData) + "</X509Certificate></X509Data></KeyInfo>"
            + packageObject + officeObject + xadesObject + ExtraSignatureContent + "</Signature>";
    }

    /// <summary>Creates an RFC 3161 token over data, signed by the test time-stamping authority, which it carries.</summary>
    /// <param name="data">The data whose SHA-256 digest is the message imprint.</param>
    /// <param name="includeCertificate">Whether the token carries the certificate of the authority.</param>
    /// <returns>The DER token.</returns>
    public static byte[] CreateTimestampToken(byte[] data, bool includeCertificate = true)
    {
        X509Certificate2 tsa = TsaCertificate;
        var info = new Rfc3161TimestampTokenInfo(
            new Oid("1.3.6.1.4.1.311.97.1.0"),
            new Oid("2.16.840.1.101.3.4.2.1"),
            SHA256.HashData(data),
            new byte[] { 0x01, 0x23 },
            new DateTimeOffset(2026, 12, 2, 9, 31, 0, TimeSpan.Zero));
        var cms = new SignedCms(new ContentInfo(new Oid("1.2.840.113549.1.9.16.1.4"), info.Encode()), detached: false);
        var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, tsa)
        {
            IncludeOption = includeCertificate ? X509IncludeOption.EndCertOnly : X509IncludeOption.None,
            DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"),
        };

        // ESS signingCertificateV2 (RFC 5035): SEQUENCE { SEQUENCE OF ESSCertIDv2 { certHash } }, the hash algorithm being the default SHA-256.
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                using (writer.PushSequence())
                {
                    writer.WriteOctetString(SHA256.HashData(tsa.RawData));
                }
            }
        }

        signer.SignedAttributes.Add(new AsnEncodedData("1.2.840.113549.1.9.16.2.47", writer.Encode()));
        cms.ComputeSignature(signer);
        return cms.Encode();
    }

    /// <summary>Loads signature XML as the locator would and wraps it.</summary>
    /// <param name="xml">The signature XML.</param>
    /// <returns>The signature.</returns>
    public static LocatedSignature Load(string xml)
    {
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        document.LoadXml(xml);
        return new LocatedSignature(PartName.Parse("/_xmlsignatures/sig1.xml"), document, []);
    }

    /// <summary>Creates an operation scope whose diagnostics are collected.</summary>
    /// <param name="sink">The sink.</param>
    /// <returns>The scope.</returns>
    public static OperationScope Scope(out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    /// <summary>Hashes with the digest of a URI.</summary>
    /// <param name="digestUri">The digest URI.</param>
    /// <param name="data">The data.</param>
    /// <returns>The digest.</returns>
    public static byte[] Hash(string digestUri, byte[] data)
    {
#pragma warning disable CA5350 // The expected value of SHA-1 digests that are verified.
        return digestUri switch
        {
            Sha1 => SHA1.HashData(data),
            Sha384 => SHA384.HashData(data),
            Sha512 => SHA512.HashData(data),
            _ => SHA256.HashData(data),
        };
#pragma warning restore CA5350
    }

    private string SignedInfoReference(string uri, string type, string canonicalTarget, bool transform)
    {
        return "<Reference Type=\"" + type + "\" URI=\"" + uri + "\">"
            + (transform ? "<Transforms><Transform Algorithm=\"" + C14N + "\"></Transform></Transforms>" : string.Empty)
            + "<DigestMethod Algorithm=\"" + ReferenceDigest + "\"></DigestMethod><DigestValue>"
            + Convert.ToBase64String(Hash(ReferenceDigest, Encoding.UTF8.GetBytes(canonicalTarget))) + "</DigestValue></Reference>";
    }

    private static (ECDsa Key, X509Certificate2 Certificate) EcKey(ECCurve curve)
    {
        string name = curve.Oid.FriendlyName ?? curve.Oid.Value!;
        lock (s_ec)
        {
            if (!s_ec.TryGetValue(name, out (ECDsa Key, X509Certificate2 Certificate) entry))
            {
                var key = ECDsa.Create(curve);
                entry = (key, SelfSigned(new CertificateRequest("CN=PowerSharp Test EC " + name, key, HashAlgorithmName.SHA256)));
                s_ec[name] = entry;
            }

            return entry;
        }
    }

    private static X509Certificate2 SelfSigned(CertificateRequest request)
    {
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        return request.CreateSelfSigned(start, start.AddYears(5));
    }
}
