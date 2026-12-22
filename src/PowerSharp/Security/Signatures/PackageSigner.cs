// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// Signs a finished package (FR-SEC-140, FR-SEC-164, SR-SEC-010): builds one XML signature for each request over the final bytes and adds them with
/// <see cref="SignaturePartWriter"/>. Everything is signed before the first byte of the output is written.
/// </summary>
internal sealed class PackageSigner : ISignatureSigner
{
    private const string ObjectType = "http://www.w3.org/2000/09/xmldsig#Object";

    private PackageSigner()
    {
    }

    /// <summary>Gets the signer.</summary>
    internal static PackageSigner Instance { get; } = new();

    /// <inheritdoc/>
    public void Sign(Stream package, IReadOnlyList<SignatureRequest> requests, ZipWriteOptions options, Stream output, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        SignaturePartWriter parts;
        using (var opened = OpcPackage.Open(package, new PackageReadOptions(), scope))
        {
            parts = new SignaturePartWriter(opened, scope);
            DateTimeOffset time = scope.TimeProvider.GetUtcNow();
            foreach (SignatureRequest request in requests)
            {
                parts.Add(Build(opened, parts.Structure, request, time, scope));
            }

            parts.Complete();
        }

        parts.Write(package, options, output, scope);
    }

    /// <summary>Builds the signature of one request.</summary>
    /// <param name="package">The finished package.</param>
    /// <param name="structure">The parts of its signature structure.</param>
    /// <param name="request">The request.</param>
    /// <param name="time">The signing time.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The bytes of the signature part.</returns>
    internal static byte[] Build(OpcPackage package, HashSet<PartName> structure, SignatureRequest request, DateTimeOffset time, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(scope);
        XmlSignatureMethod method = SignatureAlgorithmSelector.Select(request.Certificate, request.Algorithm, request.Hash);
        DigestAlgorithm digest = method.Digest;
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        XmlElement signature = SignatureXml.Dsig(document, "Signature");
        SignatureXml.Declare(signature);
        signature.SetAttribute("Id", SignatureXml.SignatureId);
        XmlElement signedInfo = SignatureXml.Dsig(signature, "SignedInfo");
        XmlElement signatureValue = SignatureXml.Dsig(signature, "SignatureValue");
        XmlElement data = SignatureXml.Dsig(SignatureXml.Dsig(signature, "KeyInfo"), "X509Data");
        SignatureXml.Dsig(data, "X509Certificate", Convert.ToBase64String(request.Certificate.RawData));
        XmlElement packageObject = PackageObjectBuilder.Append(signature, package, structure, digest, time, scope);
        XmlElement officeObject = OfficeObjectBuilder.Append(signature, request, digest);
        XmlElement signedProperties = XadesBuilder.Append(signature, request, time);

        SignatureXml.Algorithm(signedInfo, "CanonicalizationMethod", CanonicalizationAlgorithm.C14N10Uri);
        SignatureXml.Algorithm(signedInfo, "SignatureMethod", method.Uri);
        Reference(signedInfo, XadesBuilder.PackageReferenceId, ObjectType, ManifestReferenceVerifier.PackageObjectId, packageObject, digest);
        Reference(signedInfo, XadesBuilder.OfficeReferenceId, ObjectType, OfficeSignatureObject.OfficeObjectId, officeObject, digest);
        Reference(signedInfo, null, XadesVerifier.SignedPropertiesType, XadesBuilder.SignedPropertiesId, signedProperties, digest);

        byte[] hash = digest.HashData(Canonical(signedInfo));
        signatureValue.AppendChild(document.CreateTextNode(Convert.ToBase64String(SignatureAlgorithmSelector.Sign(request.Certificate, method, hash))));
        if (request.Level == XadesLevel.BaselineT)
        {
            TimestampStage.Append((XmlElement)signedProperties.ParentNode!, signatureValue, request, time, scope);
        }

        using var buffer = new MemoryStream();
        using (XmlWriter writer = SafeXml.CreateWriter(buffer, SafeXmlWriterOptions.Default))
        {
            signature.WriteTo(writer);
        }

        if (buffer.Length > SecurityLimits.MaxSignaturePartBytes)
        {
            scope.Diagnostics.ThrowLimitExceeded(new LimitId(SignatureReadLimits.MaxPartBytesName), SecurityLimits.MaxSignaturePartBytes, buffer.Length);
        }

        return buffer.ToArray();
    }

    private static void Reference(XmlElement signedInfo, string? id, string type, string target, XmlElement element, DigestAlgorithm digest)
    {
        XmlElement reference = SignatureXml.Dsig(signedInfo, "Reference");
        if (id is not null)
        {
            reference.SetAttribute("Id", id);
        }

        reference.SetAttribute("Type", type);
        reference.SetAttribute("URI", "#" + target);
        SignatureXml.Algorithm(SignatureXml.Dsig(reference, "Transforms"), "Transform", CanonicalizationAlgorithm.C14N10Uri);
        SignatureXml.Digest(reference, digest, digest.HashData(Canonical(element)));
    }

    private static byte[] Canonical(XmlElement element)
    {
        return CanonicalizationAlgorithm.C14N10.CanonicalizeElement(element, includeComments: false, prefixList: null);
    }
}