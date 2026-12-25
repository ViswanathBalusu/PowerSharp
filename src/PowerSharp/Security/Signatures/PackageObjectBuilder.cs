// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// Builds the package object of a new signature (T32.06.03, FR-SEC-142, SR-SEC-010; ECMA-376-2:2021 clause 10): a manifest with a reference to every
/// part and relationships part that <see cref="OfficeSigningProfile"/> covers, and the signature time.
/// </summary>
/// <remarks>
/// A part is digested as its bytes. A relationships part is digested after the Relationships Transform, which lists each relationship by its
/// <c>SourceId</c>, and Canonical XML 1.0. The relationships to the signature origin and the core properties are not listed, so that adding a signature
/// leaves the earlier ones valid.
/// </remarks>
internal static class PackageObjectBuilder
{
    /// <summary>The <c>Format</c> of the signature time.</summary>
    internal const string TimeFormat = "YYYY-MM-DDThh:mm:ssTZD";

    private const string RelationshipsContentType = "application/vnd.openxmlformats-package.relationships+xml";

    /// <summary>Appends the package object to a signature.</summary>
    /// <param name="signature">The <c>Signature</c> element.</param>
    /// <param name="package">The finished package.</param>
    /// <param name="structure">The parts of the signature structure that the package already has.</param>
    /// <param name="digest">The digest algorithm.</param>
    /// <param name="time">The signing time.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The <c>Object</c> element.</returns>
    /// <exception cref="ResourceLimitExceededException">The package needs more references than a signature may have (FR-SEC-230).</exception>
    internal static XmlElement Append(XmlElement signature, OpcPackage package, HashSet<PartName> structure, DigestAlgorithm digest, DateTimeOffset time, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(structure);
        ArgumentNullException.ThrowIfNull(digest);
        ArgumentNullException.ThrowIfNull(scope);
        XmlElement packageObject = SignatureXml.Dsig(signature, "Object");
        packageObject.SetAttribute("Id", ManifestReferenceVerifier.PackageObjectId);
        var manifest = new ManifestWriter(SignatureXml.Dsig(packageObject, "Manifest"), new PackagePartResolver(package), digest, scope);
        HashSet<PartName> excluded = OfficeSigningProfile.ExcludedParts(package, structure);
        manifest.AddRelationships(PartName.PackageRelationships, package.Relationships, excluded, RelationshipsType(package, PartName.PackageRelationships));
        foreach (OpcPart part in package.Parts)
        {
            // A relationships part without a source part belongs to nothing; it is not content of the document.
            if (excluded.Contains(part.Name) || part.Name.IsRelationshipsPart)
            {
                continue;
            }

            manifest.AddPart(part);
            if (part.Relationships.Count > 0)
            {
                PartName relationships = part.Name.GetRelationshipsPartName();
                manifest.AddRelationships(relationships, part.Relationships, excluded, RelationshipsType(package, relationships));
            }
        }

        AppendTime(packageObject, time);
        return packageObject;
    }

    /// <summary>Appends the property with the signing time to a package object, behind its manifest.</summary>
    /// <param name="packageObject">The <c>Object</c> element.</param>
    /// <param name="time">The signing time.</param>
    internal static void AppendTime(XmlElement packageObject, DateTimeOffset time)
    {
        ArgumentNullException.ThrowIfNull(packageObject);
        XmlElement property = SignatureXml.Dsig(SignatureXml.Dsig(packageObject, "SignatureProperties"), "SignatureProperty");
        property.SetAttribute("Id", "idSignatureTime");
        property.SetAttribute("Target", SignatureXml.SignatureTarget);
        XmlElement signatureTime = Mdssi(property, "SignatureTime");
        SignatureXml.Declare(signatureTime);
        Mdssi(signatureTime, "Format", TimeFormat);
        Mdssi(signatureTime, "Value", SignatureXml.Time(time));
    }

    private static string RelationshipsType(OpcPackage package, PartName part)
    {
        return package.ContentTypes.GetContentType(part) ?? RelationshipsContentType;
    }

    private static XmlElement Mdssi(XmlNode parent, string name, string? text = null)
    {
        return SignatureXml.Append(parent, "mdssi", name, OfficeSignatureObject.PackageSignatureNamespace, text);
    }

    private sealed class ManifestWriter(XmlElement manifest, PackagePartResolver resolver, DigestAlgorithm digest, OperationScope scope)
    {
        private int _count;

        internal void AddPart(OpcPart part)
        {
            Add(part.Name, part.ContentType, null);
        }

        internal void AddRelationships(PartName name, RelationshipCollection relationships, HashSet<PartName> excluded, string contentType)
        {
            var ids = new List<string>();
            foreach (Relationship relationship in relationships)
            {
                if (OfficeSigningProfile.MustCover(relationship, excluded))
                {
                    ids.Add(relationship.Id);
                }
            }

            // The transform has at least one selector (ECMA-376-2:2021 clause 10.6).
            if (ids.Count > 0)
            {
                Add(name, contentType, new RelationshipSelection(ids, []));
            }
        }

        private void Add(PartName name, string contentType, RelationshipSelection? selection)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            if (++_count > SecurityLimits.MaxReferencesPerSignature)
            {
                scope.Diagnostics.ThrowLimitExceeded(new LimitId(SignatureReadLimits.MaxReferencesName), SecurityLimits.MaxReferencesPerSignature, _count);
            }

            XmlElement reference = SignatureXml.Dsig(manifest, "Reference");
            reference.SetAttribute("URI", name.Value + "?ContentType=" + EscapeQuery(contentType));
            CanonicalizationAlgorithm? canonicalization = null;
            if (selection is not null)
            {
                canonicalization = CanonicalizationAlgorithm.C14N10;
                XmlElement transforms = SignatureXml.Dsig(reference, "Transforms");
                XmlElement transform = SignatureXml.Algorithm(transforms, "Transform", RelationshipTransform.Algorithm);
                foreach (string id in selection.SourceIds)
                {
                    XmlElement selector = Mdssi(transform, "RelationshipReference");
                    SignatureXml.Declare(selector);
                    selector.SetAttribute("SourceId", id);
                }

                SignatureXml.Algorithm(transforms, "Transform", canonicalization.Uri);
            }

            byte[]? value = ManifestReferenceVerifier.ComputeDigest(resolver, new PackageReference(name, contentType), digest, selection, canonicalization, null, scope);
            SignatureXml.Digest(reference, digest, value ?? throw new InvalidOperationException("The relationships of the package cannot be read back."));
        }

        // The characters of a media type that a URI query may not hold are percent-encoded (RFC 3986 section 3.4); the usual types stay as they are.
        private static string EscapeQuery(string contentType)
        {
            var text = new StringBuilder(contentType.Length);
            foreach (byte b in Encoding.UTF8.GetBytes(contentType))
            {
                char c = (char)b;
                if (char.IsAsciiLetterOrDigit(c) || "-._~!$&'()*+,;=:@/?".Contains(c, StringComparison.Ordinal))
                {
                    text.Append(c);
                }
                else
                {
                    text.Append('%').Append(Convert.ToHexString([b]));
                }
            }

            return text.ToString();
        }
    }
}
