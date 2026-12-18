// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// The structure of the digital signatures of a package: the signature origin part, the XML signature parts it refers to, the certificate parts
/// those refer to, and which parts each signature covers (ECMA-376-2:2021 clause 12, FR-PKG-207, SR-PKG-008, SR-PKG-009). It describes and
/// reports; it never signs or verifies, which is chapter 32's work.
/// </summary>
/// <remarks>
/// <para>
/// The structure follows the relationships: the package relationship of type <see cref="OriginRelationshipType"/> names the origin part, the
/// origin part's relationships of type <see cref="SignatureRelationshipType"/> name the signature parts, and each signature part's
/// relationships of type <see cref="CertificateRelationshipType"/> name its certificate parts. Only internal relationships to existing parts
/// count; the first origin relationship that does is the origin. A part that two relationships refer to is listed once. The content types
/// <see cref="OriginContentType"/>, <see cref="SignatureContentType"/> and <see cref="CertificateContentType"/> are the ones that a writer
/// declares; the reader goes by the relationships, as PowerPoint does, so that a signature with a wrong content type is still known and kept.
/// </para>
/// <para>
/// The parts a signature covers are the <c>Reference</c> elements of the <c>Manifest</c> in its package object, each a part name with an
/// optional <c>?ContentType=</c> query. References that are not part names (<c>#id</c> references to other objects of the signature) are not
/// in the list. All parts of the structure are ordinary parts to the package layer and are preserved with it unless a save removes them
/// (<see cref="SignatureChangeAction"/>).
/// </para>
/// </remarks>
public sealed class PackageSignatureInfo
{
    /// <summary>The relationship type of the package relationship to the origin part (SR-PKG-009).</summary>
    public const string OriginRelationshipType = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin";

    /// <summary>The relationship type of the origin part's relationships to signature parts (SR-PKG-009).</summary>
    public const string SignatureRelationshipType = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature";

    /// <summary>The relationship type of a signature part's relationships to certificate parts (SR-PKG-009).</summary>
    public const string CertificateRelationshipType = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/certificate";

    /// <summary>The content type of the origin part (SR-PKG-008).</summary>
    public const string OriginContentType = "application/vnd.openxmlformats-package.digital-signature-origin";

    /// <summary>The content type of an XML signature part (SR-PKG-008).</summary>
    public const string SignatureContentType = "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml";

    /// <summary>The content type of a signature certificate part (SR-PKG-008).</summary>
    public const string CertificateContentType = "application/vnd.openxmlformats-package.digital-signature-certificate";

    private const string XmlDsigNamespace = "http://www.w3.org/2000/09/xmldsig#";

    private static readonly PackageSignatureInfo s_none = new(null, [], [], [], []);

    private PackageSignatureInfo(
        PartName? originPart,
        IReadOnlyList<PackageSignature> signatures,
        IReadOnlyList<PartName> signedParts,
        IReadOnlyList<PartName> certificateParts,
        IReadOnlyList<PartName> structureParts)
    {
        OriginPart = originPart;
        Signatures = signatures;
        SignedParts = signedParts;
        CertificateParts = certificateParts;
        StructureParts = structureParts;
    }

    /// <summary>Gets the structure of a package without signatures.</summary>
    public static PackageSignatureInfo None => s_none;

    /// <summary>Gets the origin part, or <see langword="null"/> when the package has none. An origin part may exist without signature parts.</summary>
    public PartName? OriginPart { get; }

    /// <summary>Gets the signature parts, in the order of the origin part's relationships.</summary>
    public IReadOnlyList<PackageSignature> Signatures { get; }

    /// <summary>Gets a value indicating whether the package has at least one signature part.</summary>
    public bool HasSignatures => Signatures.Count > 0;

    /// <summary>Gets the distinct parts that the signatures cover, in the order of the signatures and their references.</summary>
    public IReadOnlyList<PartName> SignedParts { get; }

    /// <summary>Gets the distinct certificate parts of all signatures, in the order of the signatures.</summary>
    public IReadOnlyList<PartName> CertificateParts { get; }

    /// <summary>
    /// Gets the parts that make up the signature structure: the origin, the signature parts and the certificate parts, distinct and in that
    /// order. A save that removes the signatures removes these parts and their relationships.
    /// </summary>
    public IReadOnlyList<PartName> StructureParts { get; }

    /// <summary>Reads the signature structure of a package (FR-PKG-207).</summary>
    /// <param name="packageRelationships">The package relationships.</param>
    /// <param name="source">The package around the signature parts.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <returns>The structure; <see cref="None"/> when the package has no origin part.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A signature part exceeds an XML limit, or lists more parts than <c>MaxPackageEntries</c>.</exception>
    public static PackageSignatureInfo Read(RelationshipCollection packageRelationships, PackageSignatureSource source, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(packageRelationships);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);

        PartName? origin = FirstExisting(packageRelationships, OriginRelationshipType, source);
        if (origin is not { } originPart)
        {
            return s_none;
        }

        var signatures = new List<PackageSignature>();
        var signedParts = new List<PartName>();
        var signedSeen = new HashSet<PartName>();
        var certificates = new List<PartName>();
        var certificatesSeen = new HashSet<PartName>();
        var signaturesSeen = new HashSet<PartName>();
        var structure = new List<PartName> { originPart };
        var structureSeen = new HashSet<PartName> { originPart };
        if (source.GetRelationships(originPart) is { } originRelationships)
        {
            foreach (Relationship relationship in originRelationships.GetByType(SignatureRelationshipType))
            {
                if (!TryExisting(relationship, source, out PartName signaturePart) || !signaturesSeen.Add(signaturePart))
                {
                    continue;
                }

                scope.Cancellation.ThrowIfCancellationRequested();
                PackageSignature signature = ReadSignature(signaturePart, source, scope);
                signatures.Add(signature);
                if (structureSeen.Add(signaturePart))
                {
                    structure.Add(signaturePart);
                }

                foreach (PartName part in signature.SignedParts)
                {
                    if (signedSeen.Add(part))
                    {
                        signedParts.Add(part);
                    }
                }

                foreach (PartName certificate in signature.CertificateParts)
                {
                    if (certificatesSeen.Add(certificate))
                    {
                        certificates.Add(certificate);
                    }
                }
            }
        }

        // The certificates come after all signature parts in the structure order.
        foreach (PartName certificate in certificates)
        {
            if (structureSeen.Add(certificate))
            {
                structure.Add(certificate);
            }
        }

        return new PackageSignatureInfo(originPart, signatures, signedParts, certificates, structure);
    }

    /// <summary>Gets the signatures that cover at least one of the given parts, or whose covered parts are unknown (FR-PKG-208).</summary>
    /// <param name="changedParts">The parts whose content, content type or relationships changed; the name of a relationships part stands for a change to those relationships.</param>
    /// <returns>The affected signatures, in signature order; empty when there are none or no part changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="changedParts"/> is <see langword="null"/>.</exception>
    public IReadOnlyList<PackageSignature> FindAffectedSignatures(IEnumerable<PartName> changedParts)
    {
        ArgumentNullException.ThrowIfNull(changedParts);
        return Affected(changedParts, out _);
    }

    /// <summary>
    /// Reports signed content that changed to the policy of chapter 32 (FR-PKG-208). When no signature is affected the hook is not called.
    /// </summary>
    /// <param name="changedParts">The parts whose content, content type or relationships changed since the package was loaded.</param>
    /// <param name="hook">The policy, or <see langword="null"/> for the default of chapter 32 (<see cref="SignatureChangeAction.Remove"/>).</param>
    /// <returns>What the save does with the affected signatures, or <see langword="null"/> when no signature is affected.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="changedParts"/> is <see langword="null"/>.</exception>
    public SignatureChangeAction? ReportSignedContentChange(IEnumerable<PartName> changedParts, ISignedContentChangeHook? hook = null)
    {
        ArgumentNullException.ThrowIfNull(changedParts);
        List<PackageSignature> affected = Affected(changedParts, out List<PartName> changed);
        if (affected.Count == 0)
        {
            return null;
        }

        if (hook is null)
        {
            return SignatureChangeAction.Remove;
        }

        SignatureChangeAction action = hook.OnSignedContentChanged(new SignedContentChange(this, changed, affected));
        return action == SignatureChangeAction.KeepInvalid ? SignatureChangeAction.KeepInvalid : SignatureChangeAction.Remove;
    }

    private List<PackageSignature> Affected(IEnumerable<PartName> changedParts, out List<PartName> changedSigned)
    {
        var changedSet = new HashSet<PartName>();
        foreach (PartName part in changedParts)
        {
            changedSet.Add(part);
        }

        // The order of the changed parts is the order of the signed parts, so that it does not depend on the order the caller used.
        changedSigned = [];
        foreach (PartName signed in SignedParts)
        {
            if (changedSet.Contains(signed))
            {
                changedSigned.Add(signed);
            }
        }

        var affected = new List<PackageSignature>();
        foreach (PackageSignature signature in Signatures)
        {
            bool hit = false;
            if (!signature.SignedPartsKnown)
            {
                hit = changedSet.Count > 0;
            }
            else
            {
                foreach (PartName signed in signature.SignedParts)
                {
                    if (changedSet.Contains(signed))
                    {
                        hit = true;
                        break;
                    }
                }
            }

            if (hit)
            {
                affected.Add(signature);
            }
        }

        return affected;
    }

    private static PartName? FirstExisting(RelationshipCollection relationships, string type, PackageSignatureSource source)
    {
        foreach (Relationship relationship in relationships.GetByType(type))
        {
            if (TryExisting(relationship, source, out PartName part))
            {
                return part;
            }
        }

        return null;
    }

    private static bool TryExisting(Relationship relationship, PackageSignatureSource source, out PartName part)
    {
        if (relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } resolved } && source.PartExists(resolved))
        {
            part = resolved;
            return true;
        }

        part = default;
        return false;
    }

    private static PackageSignature ReadSignature(PartName signaturePart, PackageSignatureSource source, OperationScope scope)
    {
        var certificates = new List<PartName>();
        if (source.GetRelationships(signaturePart) is { } relationships)
        {
            var seen = new HashSet<PartName>();
            foreach (Relationship relationship in relationships.GetByType(CertificateRelationshipType))
            {
                if (TryExisting(relationship, source, out PartName certificate) && seen.Add(certificate))
                {
                    certificates.Add(certificate);
                }
            }
        }

        var signed = new List<PartName>();
        bool known = false;
        using (Stream? input = source.OpenPart(signaturePart))
        {
            if (input is not null)
            {
                known = TryReadSignedParts(input, signaturePart, scope, signed);
                if (!known)
                {
                    signed.Clear();
                }
            }
        }

        return new PackageSignature(signaturePart, signed, certificates, known);
    }

    // The references of the Manifest elements of the signature. A reference that is not an absolute part name is not a part of the package.
    private static bool TryReadSignedParts(Stream input, PartName signaturePart, OperationScope scope, List<PartName> signed)
    {
        long maxParts = scope.Limits.MaxPackageEntries;
        var seen = new HashSet<PartName>();
        try
        {
            using XmlReader reader = SafeXml.CreateReader(input, SafeXmlReaderOptions.Default, scope, MessageText.Sanitize(signaturePart.Value));
            if (reader.MoveToContent() != XmlNodeType.Element || !IsDsig(reader, "Signature"))
            {
                return false;
            }

            int manifestDepth = -1;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (manifestDepth < 0)
                    {
                        if (IsDsig(reader, "Manifest") && !reader.IsEmptyElement)
                        {
                            manifestDepth = reader.Depth;
                        }
                    }
                    else if (IsDsig(reader, "Reference")
                        && TryGetPartName(reader.GetAttribute("URI"), out PartName part)
                        && seen.Add(part))
                    {
                        if (seen.Count > maxParts)
                        {
                            scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxPackageEntries, maxParts, seen.Count, new DiagnosticLocation(PartName: MessageText.Sanitize(signaturePart.Value)));
                        }

                        signed.Add(part);
                    }
                }
                else if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == manifestDepth && IsDsig(reader, "Manifest"))
                {
                    manifestDepth = -1;
                }
            }

            return true;
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException)
        {
            // Not well-formed, a forbidden construct, or a character that XML 1.0 forbids (which the part reader reports as a corrupt part when it cannot
            // read the part again): the signature stays in the structure, and its coverage is unknown. Opening the structure of a package never fails
            // for one damaged signature part.
            return false;
        }
    }

    private static bool IsDsig(XmlReader reader, string localName)
    {
        return string.Equals(reader.LocalName, localName, StringComparison.Ordinal)
            && string.Equals(reader.NamespaceURI, XmlDsigNamespace, StringComparison.Ordinal);
    }

    // "/ppt/slides/slide1.xml?ContentType=..." is the part "/ppt/slides/slide1.xml"; a reference without a leading slash is not a part name.
    private static bool TryGetPartName(string? uri, out PartName part)
    {
        part = default;
        if (string.IsNullOrEmpty(uri) || uri[0] != '/')
        {
            return false;
        }

        int query = uri.IndexOf('?', StringComparison.Ordinal);
        ReadOnlySpan<char> path = query < 0 ? uri : uri.AsSpan(0, query);
        return PartName.TryParse(path, out part, out _);
    }
}
