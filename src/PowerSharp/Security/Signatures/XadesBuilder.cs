// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using System.Xml;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// Builds the qualifying properties of a XAdES baseline B-B signature (T32.06.04, FR-SEC-144, SR-SEC-010; ETSI EN 319 132-1 clauses 5.2 and 6.3): the
/// signing time, the digest of the signing certificate, the claimed role, the format of the two signed objects and the commitment.
/// </summary>
internal static class XadesBuilder
{
    /// <summary>The value of the <c>Id</c> of the signed properties.</summary>
    internal const string SignedPropertiesId = "idSignedProperties";

    /// <summary>The value of the <c>Id</c> of the reference to the package object.</summary>
    internal const string PackageReferenceId = "idPackageObjectReference";

    /// <summary>The value of the <c>Id</c> of the reference to the Office object.</summary>
    internal const string OfficeReferenceId = "idOfficeObjectReference";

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
    /// <returns>The <c>SignedProperties</c> element, which the signature references.</returns>
    internal static XmlElement Append(XmlElement signature, SignatureRequest request, DateTimeOffset time)
    {
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(request);
        XmlElement qualifying = Xades(SignatureXml.Dsig(signature, "Object"), "QualifyingProperties");
        SignatureXml.Declare(qualifying);
        qualifying.SetAttribute("Target", SignatureXml.SignatureTarget);
        XmlElement signed = Xades(qualifying, "SignedProperties");
        signed.SetAttribute("Id", SignedPropertiesId);

        XmlElement properties = Xades(signed, "SignedSignatureProperties");
        Xades(properties, "SigningTime", SignatureXml.Time(time));
        XmlElement digest = Xades(Xades(Xades(properties, "SigningCertificateV2"), "Cert"), "CertDigest");
        SignatureXml.Digest(digest, DigestAlgorithm.Sha256, SHA256.HashData(request.Certificate.RawData));

        // EN 319 132-1 clause 5.2.6: an empty SignerRoleV2 is not generated.
        if (!string.IsNullOrWhiteSpace(request.SignerRole))
        {
            Xades(Xades(Xades(properties, "SignerRoleV2"), "ClaimedRoles"), "ClaimedRole", SignatureXml.LineFeeds(request.SignerRole));
        }

        // Clause 6.3 requirement k: one DataObjectFormat with a MimeType for each signed object except the signed properties.
        XmlElement objects = Xades(signed, "SignedDataObjectProperties");
        Format(objects, PackageReferenceId);
        Format(objects, OfficeReferenceId);
        if (!string.IsNullOrEmpty(request.CommitmentType))
        {
            XmlElement commitment = Xades(objects, "CommitmentTypeIndication");
            XmlElement identifier = Xades(Xades(commitment, "CommitmentTypeId"), "Identifier", request.CommitmentType);
            if (request.CommitmentType.StartsWith(OidUrn, StringComparison.OrdinalIgnoreCase))
            {
                identifier.SetAttribute("Qualifier", "OIDAsURN");
            }

            Xades(commitment, "AllSignedDataObjects");
        }

        return signed;
    }

    private static void Format(XmlElement objects, string reference)
    {
        XmlElement format = Xades(objects, "DataObjectFormat");
        format.SetAttribute("ObjectReference", "#" + reference);
        Xades(format, "MimeType", "text/xml");
    }

    private static XmlElement Xades(XmlNode parent, string name, string? text = null)
    {
        return SignatureXml.Append(parent, "xd", name, XadesVerifier.Xades132Namespace, text);
    }
}