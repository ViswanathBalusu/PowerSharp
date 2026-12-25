// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Formats.Odf.Signatures;

/// <summary>
/// Signs a finished ODF package (FR-ODP-363; OASIS ODF 1.4 Part 2, digital signatures): one XML signature for each request in
/// <c>META-INF/documentsignatures.xml</c>, made with the primitives of spec 32.
/// </summary>
/// <remarks>
/// <para>
/// A signature refers to every file of the package, <c>mimetype</c> and the manifest included, except the signature files below <c>META-INF/</c>. The digest is
/// that of the bytes of the file as they are when it is taken out of the archive, without a transform, so nothing in a file is left out of the signature, not even
/// a comment. The signing time and the comment are written twice: as the <c>dc:date</c> and <c>dc:description</c> of a signature property, where the consumers of
/// the format look, and the time also in the XAdES properties (ETSI EN 319 132-1), which name the certificate and the media type of each file.
/// </para>
/// <para>
/// The signatures that the package has stay as they are, because no signature covers the signature file. The new ones have identifiers that the file does not have.
/// </para>
/// </remarks>
internal static class OdfSigner
{
    private const string SignaturesNamespace = "urn:oasis:names:tc:opendocument:xmlns:digitalsignature:1.0";
    private const string DublinCoreNamespace = "http://purl.org/dc/elements/1.1/";
    private const string MetaInfPrefix = "META-INF/";
    private const string DefaultMediaType = "application/octet-stream";
    private const int CopyBufferBytes = 81_920;

    /// <summary>Refuses, before anything is written, requests that cannot be carried out.</summary>
    /// <param name="requests">The requests.</param>
    /// <param name="format">The format of the save.</param>
    /// <param name="isEncrypted">Whether the presentation has a password.</param>
    /// <param name="reporter">Receives the refusal.</param>
    /// <exception cref="ArgumentException">A certificate cannot sign, or a text of a request cannot be written.</exception>
    /// <exception cref="FeatureNotSupportedException">The document is flat or encrypted, or the level is above B-T.</exception>
    internal static void RequireSignable(IReadOnlyList<SignatureRequest> requests, DocumentFormat format, bool isEncrypted, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(reporter);
        if (requests.Count == 0)
        {
            return;
        }

        if (format == DocumentFormat.Fodp)
        {
            Refuse(reporter, "A flat OpenDocument presentation (.fodp) cannot be signed. Nothing was written. Save as .odp.");
        }

        if (isEncrypted)
        {
            // FR-ODP-360: which bytes of an encrypted entry a signature covers is not known from a producer.
            Refuse(reporter, "Signing an encrypted OpenDocument presentation is not supported. Nothing was written. Call Security.RemovePassword, or save it without a signature.");
        }

        foreach (SignatureRequest request in requests)
        {
            if (request.Level > XadesLevel.BaselineT)
            {
                Refuse(reporter, "Signing an OpenDocument presentation above the XAdES level B-T is not implemented. Nothing was written.");
            }
        }

        SignatureStage.RequireSignable(requests);
    }

    /// <summary>Writes the package, signs it and writes the signed package. Nothing reaches the output before every signature is made.</summary>
    /// <param name="writePackage">Writes the complete unsigned package.</param>
    /// <param name="requests">The requests, checked by <see cref="RequireSignable"/>.</param>
    /// <param name="blobs">The store whose policy says where the unsigned package may wait.</param>
    /// <param name="output">The output of the save.</param>
    /// <param name="scope">The operation.</param>
    internal static void Run(Action<Stream> writePackage, IReadOnlyList<SignatureRequest> requests, BlobStore blobs, Stream output, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(writePackage);
        using var spool = new PackageSpool(blobs);
        writePackage(spool);
        using Stream complete = spool.OpenRead();
        Sign(complete, requests, output, scope);
    }

    /// <summary>Signs a package.</summary>
    /// <param name="package">The package, readable and seekable.</param>
    /// <param name="requests">The requests, checked by <see cref="RequireSignable"/>.</param>
    /// <param name="output">Receives the signed package.</param>
    /// <param name="scope">The operation.</param>
    /// <exception cref="ResourceLimitExceededException">The package would have more signatures or files than are read back.</exception>
    /// <exception cref="CorruptDocumentException">The package has a signature file that is not one.</exception>
    internal static void Sign(Stream package, IReadOnlyList<SignatureRequest> requests, Stream output, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        package.Position = 0;
        byte[] signatures;
        using (var opened = OdfPackage.Open(package, scope))
        {
            XmlElement root = OdfSignatureReader.LoadSignatures(opened, scope) ?? CreateRoot(opened.GetManifest());
            Require(scope, SignatureReadLimits.MaxSignaturesName, SecurityLimits.MaxSignaturesPerPackage, CountSignatures(root) + requests.Count);
            var files = new SignedFiles(opened, scope);
            HashSet<string> identifiers = Identifiers(root);
            DateTimeOffset time = scope.TimeProvider.GetUtcNow();
            foreach (SignatureRequest request in requests)
            {
                scope.Cancellation.ThrowIfCancellationRequested();
                Append(root, request, files, FreeIdentifier(identifiers), time, scope);
            }

            signatures = Serialize(root);
            Require(scope, SignatureReadLimits.MaxPartBytesName, SecurityLimits.MaxSignaturePartBytes, signatures.Length);
        }

        // The save already reported its writing phase; the copy has a silent one.
        using ProgressScope silent = new ProgressReporter(null, scope.TimeProvider).BeginPhase(ProgressPhase.Writing, 1, null, ProgressUnit.Bytes);
        ZipPatcher.Rewrite(
            package,
            output,
            new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal) { [OdfSignatureReader.SignaturePath] = signatures },
            [new KeyValuePair<string, ReadOnlyMemory<byte>>(OdfSignatureReader.SignaturePath, signatures)],
            MetaInfPrefix,
            ZipWriteOptions.Default,
            silent,
            scope);
    }

    // LibreOffice verifies a signature outside the document that holds it, so the inclusive form, which has the namespace declarations of the elements around the signature, gives it
    // another digest when the root has a prefix (measured with 26.8). The exclusive form does not depend on them.
    private static void Append(XmlElement root, SignatureRequest request, SignedFiles files, string id, DateTimeOffset time, OperationScope scope)
    {
        XmlSignatureMethod method = SignatureAlgorithmSelector.Select(request.Certificate, request.Algorithm, request.Hash);
        DigestAlgorithm digest = method.Digest;
        XmlElement signature = SignatureXml.Dsig(root, "Signature");
        SignatureXml.Declare(signature);
        signature.SetAttribute("Id", id);
        XmlElement signedInfo = SignatureXml.Dsig(signature, "SignedInfo");
        XmlElement signatureValue = SignatureXml.Dsig(signature, "SignatureValue");
        XmlElement data = SignatureXml.Dsig(SignatureXml.Dsig(signature, "KeyInfo"), "X509Data");
        SignatureXml.Dsig(data, "X509Certificate", Convert.ToBase64String(request.Certificate.RawData));

        SignatureXml.Algorithm(signedInfo, "CanonicalizationMethod", CanonicalizationAlgorithm.ExclusiveUri);
        SignatureXml.Algorithm(signedInfo, "SignatureMethod", method.Uri);
        var formats = new List<KeyValuePair<string, string>>(files.Items.Count);
        byte[][] digests = files.Digests(digest);
        for (int i = 0; i < digests.Length; i++)
        {
            (string path, string mediaType) = files.Items[i];
            string referenceId = id + "_file" + (i + 1).ToString(CultureInfo.InvariantCulture);
            XmlElement reference = SignatureXml.Dsig(signedInfo, "Reference");
            reference.SetAttribute("Id", referenceId);
            reference.SetAttribute("URI", ToUri(path));
            SignatureXml.Digest(reference, digest, digests[i]);
            formats.Add(new KeyValuePair<string, string>(referenceId, mediaType));
        }

        string propertiesId = id + "_properties";
        XmlElement properties = AppendProperties(signature, request, id, propertiesId, time);
        string signedPropertiesId = XadesBuilder.SignedPropertiesId + "_" + id;
        XmlElement signedProperties = XadesBuilder.Append(signature, request, time, id, signedPropertiesId, formats, SigningCertificateForm.Baseline);
        PackageSigner.Reference(signedInfo, null, PackageSigner.ObjectType, propertiesId, properties, digest, CanonicalizationAlgorithm.Exclusive);
        PackageSigner.Reference(signedInfo, null, XadesVerifier.SignedPropertiesType, signedPropertiesId, signedProperties, digest, CanonicalizationAlgorithm.Exclusive);
        PackageSigner.Complete(signedInfo, signatureValue, signedProperties, request, method, time, scope, CanonicalizationAlgorithm.Exclusive);
    }

    // LibreOffice reads the time and the comment from here.
    private static XmlElement AppendProperties(XmlElement signature, SignatureRequest request, string id, string propertiesId, DateTimeOffset time)
    {
        XmlElement owner = SignatureXml.Dsig(signature, "Object");
        owner.SetAttribute("Id", propertiesId);
        XmlElement properties = SignatureXml.Dsig(owner, "SignatureProperties");
        AppendProperty(properties, id, "date", SignatureXml.Time(time));
        if (!string.IsNullOrEmpty(request.Comments))
        {
            AppendProperty(properties, id, "description", SignatureXml.LineFeeds(request.Comments)!);
        }

        return owner;
    }

    private static void AppendProperty(XmlElement properties, string id, string name, string text)
    {
        XmlElement property = SignatureXml.Dsig(properties, "SignatureProperty");
        property.SetAttribute("Id", id + "_" + name);
        property.SetAttribute("Target", "#" + id);
        SignatureXml.Declare(SignatureXml.Append(property, "dc", name, DublinCoreNamespace, text));
    }

    private static XmlElement CreateRoot(OdfManifest manifest)
    {
        XmlElement root = SignatureXml.CreateRoot("dsig", "document-signatures", SignaturesNamespace);

        // The schemas of ODF 1.2, 1.3 and 1.4 require the attribute with the edition of the package.
        XmlAttribute version = root.OwnerDocument.CreateAttribute("dsig", "version", SignaturesNamespace);
        version.Value = manifest.Version ?? manifest.Root.Version ?? "1.2";
        root.Attributes.Append(version);
        return root;
    }

    private static int CountSignatures(XmlElement root)
    {
        int count = 0;
        for (XmlNode? child = root.FirstChild; child is not null; child = child.NextSibling)
        {
            count += child is XmlElement ? 1 : 0;
        }

        return count;
    }

    private static HashSet<string> Identifiers(XmlElement root)
    {
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (XmlNode node in root.GetElementsByTagName("*"))
        {
            foreach (XmlAttribute attribute in node.Attributes!)
            {
                if (string.Equals(attribute.LocalName, "id", StringComparison.OrdinalIgnoreCase))
                {
                    _ = identifiers.Add(attribute.Value);
                }
            }
        }

        return identifiers;
    }

    private static string FreeIdentifier(HashSet<string> identifiers)
    {
        for (int n = 1; ; n++)
        {
            string id = "ID_" + n.ToString(CultureInfo.InvariantCulture);
            if (identifiers.Add(id))
            {
                return id;
            }
        }
    }

    // The path relative to the root of the package, percent-encoded by segment, so that a colon in the first one is not taken for a scheme.
    private static string ToUri(string path)
    {
        var uri = new StringBuilder(path.Length + 16);
        foreach (string segment in path.Split('/'))
        {
            _ = (uri.Length == 0 ? uri : uri.Append('/')).Append(Uri.EscapeDataString(segment));
        }

        return uri.ToString();
    }

    private static byte[] Serialize(XmlElement root)
    {
        using var buffer = new MemoryStream();
        using (XmlWriter writer = SafeXml.CreateWriter(buffer, SafeXmlWriterOptions.Default))
        {
            root.WriteTo(writer);
        }

        return buffer.ToArray();
    }

    private static void Require(OperationScope scope, string limit, long configured, long observed)
    {
        if (observed > configured)
        {
            scope.Diagnostics.ThrowLimitExceeded(new LimitId(limit), configured, observed, new DiagnosticLocation(PartName: OdfSignatureReader.SignaturePath));
        }
    }

    private static void Refuse(DiagnosticsReporter reporter, string message)
    {
        reporter.ReportAndThrow(
            new Diagnostic
            {
                Code = FormatErrorCodes.Write,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.Compatibility,
                Message = message,
            },
            new FeatureNotSupportedException(FormatErrorCodes.Write, message));
    }

    /// <summary>The files that a signature refers to. The digests are kept, because several signers mostly use one algorithm.</summary>
    private sealed class SignedFiles
    {
        private readonly OdfPackage _package;
        private readonly OperationScope _scope;
        private readonly List<ZipPackageEntry> _entries = [];
        private readonly List<(string Path, string MediaType)> _items = [];
        private readonly Dictionary<DigestAlgorithm, byte[][]> _digests = [];

        internal SignedFiles(OdfPackage package, OperationScope scope)
        {
            _package = package;
            _scope = scope;
            OdfManifest manifest = package.GetManifest();
            foreach (ZipPackageEntry entry in package.Zip.Entries)
            {
                if (entry.IsFolder || OdfSignatureReader.IsSignatureFile(entry.Name))
                {
                    continue;
                }

                string mediaType = manifest.TryGetEntry(entry.Name, out ManifestEntry? listed) && listed.MediaType.Length > 0 ? listed.MediaType : FallbackMediaType(entry.Name);
                _entries.Add(entry);
                _items.Add((entry.Name, mediaType));
            }

            // Two references are the properties of the signature.
            Require(scope, SignatureReadLimits.MaxReferencesName, SecurityLimits.MaxReferencesPerSignature, _items.Count + 2L);
        }

        internal List<(string Path, string MediaType)> Items => _items;

        internal byte[][] Digests(DigestAlgorithm digest)
        {
            if (_digests.TryGetValue(digest, out byte[][]? known))
            {
                return known;
            }

            byte[][] digests = new byte[_entries.Count][];
            byte[] buffer = new byte[CopyBufferBytes];
            for (int i = 0; i < digests.Length; i++)
            {
                _scope.Cancellation.ThrowIfCancellationRequested();
                using var hash = IncrementalHash.CreateHash(digest.Name);
                using Stream content = _package.Zip.OpenEntry(_entries[i]);
                int read;
                while ((read = content.Read(buffer, 0, buffer.Length)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                }

                digests[i] = hash.GetHashAndReset();
            }

            return _digests[digest] = digests;
        }

        private static string FallbackMediaType(string name)
        {
            return name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ? "text/xml" : name == OdfFormatDetection.MimetypeEntryName ? "text/plain" : DefaultMediaType;
        }
    }
}
