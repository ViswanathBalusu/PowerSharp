// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml;

namespace PowerSharp.Security.Signatures;

/// <summary>The XAdES property that names the signing certificate in a new signature.</summary>
internal enum SigningCertificateForm
{
    /// <summary>
    /// <c>SigningCertificate</c> (ETSI TS 101 903), which [MS-OFFCRYPTO] uses and PowerPoint needs: with <c>SigningCertificateV2</c> alone it reports an
    /// intact presentation as modified.
    /// </summary>
    PowerPoint,

    /// <summary><c>SigningCertificateV2</c>, as the baseline signatures of ETSI EN 319 132-1 require (clause 6.3).</summary>
    Baseline,
}

/// <summary>
/// Builds the XAdES qualifying properties of a new signature (T32.06.04, FR-SEC-144, SR-SEC-010; ETSI EN 319 132-1 clauses 5.2 and 6.3, TS 101 903
/// clause 7.2.2): the signing time, the digest of the signing certificate, the claimed role, the format of the two signed objects and the commitment.
/// </summary>
internal static class XadesBuilder
{
    /// <summary>The value of the <c>Id</c> of the signed properties.</summary>
    internal const string SignedPropertiesId = "idSignedProperties";

    /// <summary>The value of the <c>Id</c> of the reference to the package object.</summary>
    internal const string PackageReferenceId = "idPackageObjectReference";

    /// <summary>The value of the <c>Id</c> of the reference to the Office object.</summary>
    internal const string OfficeReferenceId = "idOfficeObjectReference";

    /// <summary>The form that new signatures have (D-162). This is the one place to switch it.</summary>
    internal const SigningCertificateForm CertificateForm = SigningCertificateForm.PowerPoint;

    private const string OidUrn = "urn:oid:";

    /// <summary>Checks that the role and the commitment of a request can be written.</summary>
    /// <param name="request">The request.</param>
    /// <exception cref="ArgumentException">A text holds a character that XML forbids, or the commitment is not an absolute URI.</exception>
    internal static void Validate(SignatureRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.SignerRole is { } role && !SignatureXml.IsWritable(role))
        {
            throw SignatureAlgorithmSelector.Refused(request.Certificate, "is to sign with a role that holds a character XML does not allow");
        }

        if (!string.IsNullOrEmpty(request.CommitmentType)
            && !(SignatureXml.IsWritable(request.CommitmentType) && Uri.IsWellFormedUriString(request.CommitmentType, UriKind.Absolute)))
        {
            throw SignatureAlgorithmSelector.Refused(request.Certificate, "is to sign with a commitment type that is not an absolute URI");
        }
    }

    /// <summary>Appends the object with the qualifying properties to a signature.</summary>
    /// <param name="signature">The <c>Signature</c> element.</param>
    /// <param name="request">The request.</param>
    /// <param name="time">The signing time.</param>
    /// <param name="form">The property that names the certificate.</param>
    /// <returns>The <c>SignedProperties</c> element, which the signature references.</returns>
    internal static XmlElement Append(XmlElement signature, SignatureRequest request, DateTimeOffset time, SigningCertificateForm form = CertificateForm)
    {
        // Clause 6.3 requirement k: one DataObjectFormat with a MimeType for each signed object except the signed properties.
        return Append(
            signature,
            request,
            time,
            SignatureXml.SignatureId,
            SignedPropertiesId,
            [new KeyValuePair<string, string>(PackageReferenceId, "text/xml"), new KeyValuePair<string, string>(OfficeReferenceId, "text/xml")],
            form);
    }

    /// <summary>Appends the object with the qualifying properties to a signature that has its own identifiers, such as one of several in a file.</summary>
    /// <param name="signature">The <c>Signature</c> element.</param>
    /// <param name="request">The request.</param>
    /// <param name="time">The signing time.</param>
    /// <param name="signatureId">The <c>Id</c> of the signature.</param>
    /// <param name="signedPropertiesId">The <c>Id</c> that the signed properties get.</param>
    /// <param name="formats">The media types of the signed objects, by the <c>Id</c> of the reference to each.</param>
    /// <param name="form">The property that names the certificate.</param>
    /// <returns>The <c>SignedProperties</c> element, which the signature references.</returns>
    internal static XmlElement Append(
        XmlElement signature,
        SignatureRequest request,
        DateTimeOffset time,
        string signatureId,
        string signedPropertiesId,
        IReadOnlyList<KeyValuePair<string, string>> formats,
        SigningCertificateForm form)
    {
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(formats);
        XmlElement qualifying = Xades(SignatureXml.Dsig(signature, "Object"), "QualifyingProperties");
        SignatureXml.Declare(qualifying);
        qualifying.SetAttribute("Target", "#" + signatureId);
        XmlElement signed = Xades(qualifying, "SignedProperties");
        signed.SetAttribute("Id", signedPropertiesId);

        XmlElement properties = Xades(signed, "SignedSignatureProperties");
        Xades(properties, "SigningTime", SignatureXml.Time(time));
        SigningCertificate(properties, request.Certificate, form);

        // EN 319 132-1 clause 5.2.6: an empty SignerRoleV2 is not generated.
        if (!string.IsNullOrWhiteSpace(request.SignerRole))
        {
            Xades(Xades(Xades(properties, "SignerRoleV2"), "ClaimedRoles"), "ClaimedRole", SignatureXml.LineFeeds(request.SignerRole));
        }

        XmlElement objects = Xades(signed, "SignedDataObjectProperties");
        foreach ((string reference, string mediaType) in formats)
        {
            Format(objects, reference, mediaType);
        }

        if (!string.IsNullOrEmpty(request.CommitmentType))
        {
            XmlElement commitment = Xades(objects, "CommitmentTypeIndication");
            XmlElement type = Xades(commitment, "CommitmentTypeId");
            XmlElement identifier = Xades(type, "Identifier", request.CommitmentType);
            if (request.CommitmentType.StartsWith(OidUrn, StringComparison.OrdinalIgnoreCase))
            {
                identifier.SetAttribute("Qualifier", "OIDAsURN");
            }

            // PowerPoint reports a commitment without a description as a modification (PowerPoint 16.0 build 20625). The identifier describes itself: any
            // text satisfies it, and the request has none.
            Xades(type, "Description", request.CommitmentType);
            Xades(commitment, "AllSignedDataObjects");
        }

        return signed;
    }

    private static void SigningCertificate(XmlElement properties, X509Certificate2 certificate, SigningCertificateForm form)
    {
        bool baseline = form == SigningCertificateForm.Baseline;
        XmlElement cert = Xades(Xades(properties, baseline ? "SigningCertificateV2" : "SigningCertificate"), "Cert");
        SignatureXml.Digest(Xades(cert, "CertDigest"), DigestAlgorithm.Sha256, SHA256.HashData(certificate.RawData));

        // EN 319 132-1 makes IssuerSerialV2 an optional hint; the CertIDType of TS 101 903 requires IssuerSerial.
        if (!baseline)
        {
            XmlElement serial = Xades(cert, "IssuerSerial");
            SignatureXml.Dsig(serial, "X509IssuerName", DistinguishedNameText.Format(certificate.IssuerName));
            SignatureXml.Dsig(serial, "X509SerialNumber", new BigInteger(certificate.SerialNumberBytes.Span, isBigEndian: true).ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void Format(XmlElement objects, string reference, string mediaType)
    {
        XmlElement format = Xades(objects, "DataObjectFormat");
        format.SetAttribute("ObjectReference", "#" + reference);
        Xades(format, "MimeType", mediaType);
    }

    private static XmlElement Xades(XmlNode parent, string name, string? text = null)
    {
        return SignatureXml.Append(parent, "xd", name, XadesVerifier.Xades132Namespace, text);
    }
}
