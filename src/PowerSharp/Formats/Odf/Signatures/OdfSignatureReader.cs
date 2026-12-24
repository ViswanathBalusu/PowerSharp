// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Xml;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Formats.Odf.Signatures;

/// <summary>
/// Reads and verifies the document signatures of an ODF package, <c>META-INF/documentsignatures.xml</c> (OASIS ODF 1.4 Part 2, digital signatures;
/// FR-ODP-360), with the XML-DSig verifier of spec 32.
/// </summary>
/// <remarks>
/// <para>
/// The file holds one XML signature per signer. Unlike an OPC signature, its <c>SignedInfo</c> refers to the files of the package itself: a relative URI is
/// the percent-encoded path of an entry, whose bytes, or canonical XML when the reference says so, are digested. This class checks those references; the
/// references to objects of the signature, the signature value, the certificate, its chain, the algorithms, XAdES and the time-stamps are checked by
/// <see cref="SignatureVerifier.VerifyXml"/> under the rules of the other formats: nothing is fetched, forbidden transforms are refused, and a signature
/// is valid only when every check passed.
/// </para>
/// <para>
/// A document signature has to refer to every file of the package except the signature files below <c>META-INF/</c>. A file that is left out is an
/// <see cref="SignatureProblemKind.IncompleteCoverage"/>, so a file that was added after signing never goes unnoticed. Two entries of one name count as
/// not covered, because a reference cannot say which one was signed. An entry that the manifest says is encrypted is reported as unsupported: which bytes
/// producers sign there is not known.
/// </para>
/// <para>
/// Each signature is verified in a document of its own, which has the namespace declarations and <c>xml:</c> attributes of the elements around it, so
/// identifiers that several signers use (LibreOffice writes <c>idSignedProperties</c> in each) name the element of the same signature.
/// </para>
/// <para>
/// The signing time is that of XAdES, else the <c>dc:date</c> of a signature property, and the comment its <c>dc:description</c>. Both are given only when
/// the signature covers them. A time without a zone is read as UTC.
/// </para>
/// </remarks>
internal static class OdfSignatureReader
{
    /// <summary>The path of the document signatures.</summary>
    internal const string SignaturePath = "META-INF/documentsignatures.xml";

    private const string SignaturesNamespace = "urn:oasis:names:tc:opendocument:xmlns:digitalsignature:1.0";
    private const string LegacySignaturesNamespace = "http://openoffice.org/2004/documentsignatures";
    private const string DsigNamespace = "http://www.w3.org/2000/09/xmldsig#";
    private const string DublinCoreNamespace = "http://purl.org/dc/elements/1.1/";
    private const string MetaInfPrefix = "META-INF/";
    private const int CopyBufferBytes = 81_920;

    private static readonly SafeXmlReaderOptions s_readerOptions = new(RecoverInvalidCharacters: false);
    private static readonly PartName s_part = PartName.Parse("/" + SignaturePath);
    private static readonly string[] s_timeFormats = ["yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK", "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-ddK"];

    private enum FileShape
    {
        Readable,
        Malformed,
    }

    /// <summary>Tells whether a package has a file of document signatures, readable or not.</summary>
    /// <param name="package">The package.</param>
    /// <returns>Whether it has.</returns>
    internal static bool IsSigned(OdfPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        return TryFindSignatureEntry(package, out _);
    }

    /// <summary>Gives what verifies the signatures of a kept file each time it is called, for the signature list of the presentation.</summary>
    /// <param name="blobs">The store of the presentation.</param>
    /// <param name="file">The file (<see cref="Crypto.OdfPackageDecryption.KeepSigned"/>).</param>
    /// <param name="load">The options of the load, for the limits and the clock.</param>
    /// <returns>The verifier.</returns>
    internal static Func<VerificationOptions?, IReadOnlyList<DigitalSignature>> CreateVerifier(BlobStore blobs, BlobId file, LoadOptions load)
    {
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(load);
        return options =>
        {
            // The load reported what is wrong with the package already.
            using var scope = new OperationScope(load.Limits, new DiagnosticsReporter(DiagnosticsSinks.Null), timeProvider: load.TimeProvider);
            using Stream stream = blobs.Get(file).OpenRead();
            using var package = OdfPackage.Open(stream, scope);
            return Verify(package, options, scope);
        };
    }

    /// <summary>Verifies every document signature of a package.</summary>
    /// <param name="package">The package; one that was encrypted as a whole is given decrypted.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>
    /// The signatures in document order; empty when the package has no signature file. A file that is not a list of XML signatures gives one invalid signature,
    /// so a damaged one is never taken for an unsigned document.
    /// </returns>
    /// <exception cref="ResourceLimitExceededException">There are more signatures or references, or a larger file, than the security limits allow.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static IReadOnlyList<DigitalSignature> Verify(OdfPackage package, VerificationOptions? options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(scope);
        scope.Cancellation.ThrowIfCancellationRequested();
        if (!IsSigned(package))
        {
            return [];
        }

        if (LoadRoot(package, scope) is not { } root)
        {
            return [Malformed()];
        }

        VerificationOptions effective = options ?? new VerificationOptions();
        DateTimeOffset verificationTime = effective.VerificationTime ?? scope.TimeProvider.GetUtcNow();
        var results = new List<DigitalSignature>();
        for (XmlNode? child = root.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is XmlElement element)
            {
                scope.Cancellation.ThrowIfCancellationRequested();
                var signature = new LocatedSignature(s_part, SignatureXml.Detach(element), []);
                results.Add(SignatureVerifier.VerifyXml(new Files(package, scope).Describe(), signature, effective, verificationTime, scope));
            }
        }

        return results;
    }

    /// <summary>Loads the signature file of a package, to add signatures to it.</summary>
    /// <param name="package">The package.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The root element, or <see langword="null"/> when the package has no signature file.</returns>
    /// <exception cref="CorruptDocumentException">The file is not a list of XML signatures.</exception>
    internal static XmlElement? LoadSignatures(OdfPackage package, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(scope);
        if (!IsSigned(package))
        {
            return null;
        }

        XmlElement? root = LoadRoot(package, scope);
        if (root is null)
        {
            OdfErrors.ThrowCorrupt(
                scope.Diagnostics,
                package.Format,
                FormatErrorCodes.Write,
                "The signature file of the OpenDocument presentation cannot be read, so no signature can be added to it. Nothing was written. Call Security.Signatures.Clear first.",
                new DiagnosticLocation(PartName: SignaturePath));
        }

        return root;
    }

    /// <summary>Tells whether a file below <c>META-INF/</c> holds signatures by its name; the manifest is not one of them.</summary>
    /// <param name="name">The path in the package.</param>
    /// <returns>Whether it does. No signature refers to such a file.</returns>
    internal static bool IsSignatureFile(string name)
    {
        return name.StartsWith(MetaInfPrefix, StringComparison.Ordinal)
            && name.AsSpan(MetaInfPrefix.Length).Contains("signatures", StringComparison.Ordinal);
    }

    private static XmlElement? LoadRoot(OdfPackage package, OperationScope scope)
    {
        _ = TryFindSignatureEntry(package, out ZipPackageEntry? entry);
        using MemoryStream? bytes = entry is null ? null : Read(package, entry, scope);
        if (bytes is null || Scan(bytes, scope) == FileShape.Malformed)
        {
            return null;
        }

        bytes.Position = 0;
        return OpcSignatureLocator.LoadDocument(bytes, SignaturePath, scope)?.DocumentElement;
    }

    private static DigitalSignature Malformed()
    {
        SignatureProblem[] problems = [new SignatureProblem(SignatureProblemKind.MalformedSignature, SignaturePath)];
        return new DigitalSignature(SignatureKind.OdfXmlDsig, null, SignatureValidity.Invalid, problems);
    }

    // An entry that is there but cannot be read, or is there twice, is found without a value: the document has a signature that cannot be checked.
    private static bool TryFindSignatureEntry(OdfPackage package, out ZipPackageEntry? entry)
    {
        entry = null;
        int count = 0;
        foreach (ZipPackageEntry candidate in package.Zip.Entries)
        {
            if (string.Equals(candidate.Name, SignaturePath, StringComparison.OrdinalIgnoreCase))
            {
                count++;
                entry = candidate;
            }
        }

        if (count > 1 || entry is { IsReadable: false })
        {
            entry = null;
        }

        return count > 0;
    }

    private static MemoryStream? Read(OdfPackage package, ZipPackageEntry entry, OperationScope scope)
    {
        if (entry.UncompressedSize > SecurityLimits.MaxSignaturePartBytes)
        {
            ThrowLimit(scope, SignatureReadLimits.MaxPartBytesName, SecurityLimits.MaxSignaturePartBytes, entry.UncompressedSize);
        }

        var bytes = new MemoryStream();
        try
        {
            using Stream content = package.Zip.OpenEntry(entry);
            byte[] buffer = new byte[CopyBufferBytes];
            int read;
            while ((read = content.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (bytes.Length + read > SecurityLimits.MaxSignaturePartBytes)
                {
                    ThrowLimit(scope, SignatureReadLimits.MaxPartBytesName, SecurityLimits.MaxSignaturePartBytes, bytes.Length + read);
                }

                bytes.Write(buffer, 0, read);
            }
        }
        catch (CorruptDocumentException)
        {
            bytes.Dispose();
            return null;
        }
        catch
        {
            bytes.Dispose();
            throw;
        }

        bytes.Position = 0;
        return bytes;
    }

    // The first pass builds nothing: it checks the shape of the file and counts, so that a file that would build millions of nodes is never loaded.
    private static FileShape Scan(MemoryStream bytes, OperationScope scope)
    {
        try
        {
            using XmlReader reader = SafeXml.CreateReader(bytes, s_readerOptions, scope, SignaturePath);
            if (reader.MoveToContent() != XmlNodeType.Element
                || reader.LocalName != "document-signatures"
                || reader.NamespaceURI is not (SignaturesNamespace or LegacySignaturesNamespace))
            {
                return FileShape.Malformed;
            }

            int signatures = 0;
            long references = 0;
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                bool isDsig = string.Equals(reader.NamespaceURI, DsigNamespace, StringComparison.Ordinal);
                if (reader.Depth == 1)
                {
                    if (!isDsig || reader.LocalName != "Signature")
                    {
                        return FileShape.Malformed;
                    }

                    if (++signatures > SecurityLimits.MaxSignaturesPerPackage)
                    {
                        ThrowLimit(scope, SignatureReadLimits.MaxSignaturesName, SecurityLimits.MaxSignaturesPerPackage, signatures);
                    }

                    references = 0;
                }
                else if (isDsig && reader.LocalName == "Reference" && ++references > SecurityLimits.MaxReferencesPerSignature)
                {
                    ThrowLimit(scope, SignatureReadLimits.MaxReferencesName, SecurityLimits.MaxReferencesPerSignature, references);
                }
            }

            return signatures == 0 ? FileShape.Malformed : FileShape.Readable;
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException)
        {
            return FileShape.Malformed;
        }
    }

    private static PackageSignatureTime? ReadTime(ReferenceGuard guard)
    {
        if (FindProperty(guard, "date") is not { } element)
        {
            return null;
        }

        // LibreOffice separated the nanoseconds with a comma for years, and .NET keeps seven digits.
        string text = element.InnerText.Trim().Replace(',', '.');
        int point = text.IndexOf('.', StringComparison.Ordinal);
        if (point >= 0)
        {
            int end = point + 1;
            while (end < text.Length && char.IsAsciiDigit(text[end]))
            {
                end++;
            }

            text = string.Concat(text.AsSpan(0, Math.Min(end, point + 8)), text.AsSpan(end));
        }

        DateTimeOffset? time = DateTimeOffset.TryParseExact(text, s_timeFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset parsed)
            ? parsed
            : null;
        return new PackageSignatureTime(element, null, text, time);
    }

    private static string? ReadComments(ReferenceGuard guard, SignedInfoVerification signedInfo)
    {
        return FindProperty(guard, "description") is { } element && signedInfo.Covers(element) ? element.InnerText : null;
    }

    // The one element of a name that is the child of a SignatureProperty of an object of the signature.
    private static XmlElement? FindProperty(ReferenceGuard guard, string localName)
    {
        XmlNodeList found = guard.Signature.GetElementsByTagName(localName, DublinCoreNamespace);
        return found.Count == 1
            && found[0] is XmlElement element
            && element.ParentNode is XmlElement property && ManifestReferenceVerifier.IsDsig(property, "SignatureProperty")
            && property.ParentNode is XmlElement properties && ManifestReferenceVerifier.IsDsig(properties, "SignatureProperties")
            && properties.ParentNode is XmlElement owner && guard.IsSignatureObject(owner)
            ? element
            : null;
    }

    private static void ThrowLimit(OperationScope scope, string limitName, long configured, long observed)
    {
        scope.Diagnostics.ThrowLimitExceeded(new LimitId(limitName), configured, observed, new DiagnosticLocation(PartName: SignaturePath));
    }

    /// <summary>The files of the package while one signature is verified.</summary>
    private sealed class Files
    {
        private readonly OdfPackage _package;
        private readonly OperationScope _scope;
        private readonly OdfManifest _manifest;
        private readonly Dictionary<string, ZipPackageEntry> _entries = new(StringComparer.Ordinal);
        private readonly List<string> _names = [];
        private readonly HashSet<string> _ambiguous = new(StringComparer.Ordinal);
        private readonly HashSet<string> _claimed = new(StringComparer.Ordinal);
        private readonly HashSet<string> _verified = new(StringComparer.Ordinal);
        private readonly Dictionary<XmlElement, SignedInfoReferenceResult> _references = new(ReferenceEqualityComparer.Instance);

        internal Files(OdfPackage package, OperationScope scope)
        {
            _package = package;
            _scope = scope;
            _manifest = package.GetManifest();
            foreach (ZipPackageEntry entry in package.Zip.Entries)
            {
                if (entry.IsFolder)
                {
                    continue;
                }

                if (!_entries.TryAdd(entry.Name, entry))
                {
                    _ = _ambiguous.Add(entry.Name);
                }
                else if (!IsSignatureFile(entry.Name))
                {
                    _names.Add(entry.Name);
                }
            }
        }

        internal SignatureVerifier.SignedContent Describe()
        {
            return new SignatureVerifier.SignedContent(SignatureKind.OdfXmlDsig, VerifyFiles, _ => Cover())
            {
                ExternalReference = element => _references.GetValueOrDefault(element),
                ReadTime = OdfSignatureReader.ReadTime,
                ReadComments = OdfSignatureReader.ReadComments,
            };
        }

        private (List<string> Covered, List<string> Uncovered, bool CoversDocument) Cover()
        {
            var covered = new List<string>();
            var uncovered = new List<string>();
            bool isComplete = true;
            foreach (string name in _names)
            {
                bool isAmbiguous = _ambiguous.Contains(name);
                (_verified.Contains(name) && !isAmbiguous ? covered : uncovered).Add(name);

                // A file that is referred to and changed is reported as changed, not as left out.
                isComplete &= _claimed.Contains(name) && !isAmbiguous;
            }

            return (covered, uncovered, isComplete);
        }

        private ManifestVerification VerifyFiles(ReferenceGuard guard)
        {
            if (guard.RejectsDocument)
            {
                return new ManifestVerification(ManifestStatus.SignatureRejected, []);
            }

            var results = new List<ManifestReferenceResult>();
            for (XmlNode? node = guard.Signature.FirstChild; node is not null; node = node.NextSibling)
            {
                if (!ManifestReferenceVerifier.IsDsig(node, "SignedInfo"))
                {
                    continue;
                }

                for (XmlNode? child = node.FirstChild; child is not null; child = child.NextSibling)
                {
                    // References into the signature, and those without a URI, are for the verifier of SignedInfo.
                    if (child is XmlElement reference
                        && ManifestReferenceVerifier.IsDsig(reference, "Reference")
                        && reference.GetAttributeNode("URI")?.Value is { Length: > 0 } uri
                        && uri[0] != '#')
                    {
                        _scope.Cancellation.ThrowIfCancellationRequested();
                        ManifestReferenceResult result = VerifyFile(reference, uri, results.Count);
                        results.Add(result);
                        _references[reference] = new SignedInfoReferenceResult(
                            result.Index, uri, null, result.IsValid ? SignedInfoReferenceStatus.Valid : SignedInfoReferenceStatus.Rejected)
                        {
                            IsExternal = true,
                        };
                    }
                }

                break;
            }

            return new ManifestVerification(results.Count == 0 ? ManifestStatus.ManifestMissing : ManifestStatus.Found, results);
        }

        private ManifestReferenceResult VerifyFile(XmlElement reference, string uri, int index)
        {
            var result = new ManifestReferenceResult(index, uri, ManifestReferenceStatus.Malformed);
            if (!ManifestReferenceVerifier.TryReadChildren(reference, out XmlElement? transforms, out XmlElement? digestMethod, out XmlElement? digestValue)
                || digestMethod!.GetAttributeNode("Algorithm")?.Value is not { } digestUri)
            {
                return result;
            }

            // The name is claimed before anything can fail, so that a file with a reference that cannot be checked is not also reported as left out.
            string name = Uri.UnescapeDataString(uri);
            bool isKnown = !uri.AsSpan().ContainsAny('#', '?') && _entries.ContainsKey(name);
            bool isRepeated = isKnown && !_claimed.Add(name);
            ManifestReferenceStatus chain = ManifestReferenceVerifier.ReadTransforms(
                transforms,
                out List<string> algorithms,
                out RelationshipSelection? selection,
                out CanonicalizationAlgorithm? canonicalization,
                out string? prefixList);
            result = result with { DigestMethod = digestUri, Transforms = algorithms, EntryName = isKnown ? name : null };
            if (chain != ManifestReferenceStatus.Valid || selection is not null)
            {
                // The Relationships Transform is one of OPC and means nothing here.
                return result with { Status = selection is not null ? ManifestReferenceStatus.InvalidTransformChain : chain };
            }

            if (!SignatureAlgorithms.TryGetDigest(digestUri, out DigestAlgorithm? digest))
            {
                return result with { Status = ManifestReferenceStatus.UnsupportedDigestMethod };
            }

            if (ManifestReferenceVerifier.ReadDigestValue(digestValue!, digest!.SizeInBytes) is not { } expected)
            {
                return result;
            }

            if (!isKnown)
            {
                bool isPath = !uri.StartsWith('/') && !uri.AsSpan().ContainsAny('#', '?')
                    && ReferenceGuard.ClassifyPartReference(uri) == ReferenceGuardViolation.None;
                return result with
                {
                    Status = ManifestReferenceStatus.Unresolved,
                    ResolveError = isPath ? PackageReferenceError.PartMissing : PackageReferenceError.NotAPartName,
                    EntryName = isPath ? name : null,
                };
            }

            if (isRepeated)
            {
                return result with { Status = ManifestReferenceStatus.DuplicateReference, GuardViolation = ReferenceGuardViolation.RepeatedResolution };
            }

            if (_manifest.TryGetEntry(name, out ManifestEntry? listed) && listed.IsEncrypted)
            {
                return result with { Status = ManifestReferenceStatus.UnsupportedTransform };
            }

            ZipPackageEntry entry = _entries[name];
            if (!entry.IsReadable || _ambiguous.Contains(name))
            {
                return result with { Status = ManifestReferenceStatus.DigestMismatch };
            }

            byte[]? actual;
            try
            {
                using Stream content = _package.Zip.OpenEntry(entry);
                actual = ManifestReferenceVerifier.ComputeDigest(content, digest, null, canonicalization, prefixList, _scope, s_part);
            }
            catch (CorruptDocumentException)
            {
                // Bytes that cannot be decompressed are not the bytes that were signed.
                return result with { Status = ManifestReferenceStatus.DigestMismatch };
            }

            if (actual is null)
            {
                return result with { Status = ManifestReferenceStatus.ContentNotWellFormed };
            }

            if (!CryptographicOperations.FixedTimeEquals(actual, expected))
            {
                return result with { Status = ManifestReferenceStatus.DigestMismatch };
            }

            _ = _verified.Add(name);
            return result with { Status = ManifestReferenceStatus.Valid };
        }
    }
}
