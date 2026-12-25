// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Xml;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// Reads and verifies the XML signatures of a binary document (T32.09.01, FR-SEC-170): the streams of the <c>_xmlsignatures</c> storage
/// ([MS-OFFCRYPTO] 2.5.3), each an XML signature whose package object holds a manifest over the streams of the compound file ([MS-OFFCRYPTO] 2.5.2.4).
/// </summary>
/// <remarks>
/// <para>
/// Everything but the manifest is verified as for package signatures (<see cref="SignatureVerifier.VerifyXml"/>). The manifest has to name every
/// stream of the file except the streams and storages that [MS-OFFCRYPTO] 2.5.2.4 lists; a stream it does not name makes the signature invalid
/// (<see cref="SignatureProblemKind.IncompleteCoverage"/>). The <c>Current User</c> stream of a PPT file is hashed as empty (section 2.5.2.4).
/// </para>
/// <para>
/// Open question: [MS-OFFCRYPTO] does not specify the form of the <c>URI</c> of a manifest reference to a stream, and no file signed this way has
/// been available. A URI is read as the path of the stream: an optional leading slash, the storage names and the stream name separated by slashes,
/// each percent-decoded. A reference with a transform is reported as unsupported, because no canonicalization of a stream is specified.
/// </para>
/// </remarks>
internal static class BinaryXmlSignatureReader
{
    /// <summary>The name of the storage of the signatures.</summary>
    internal const string StorageName = "_xmlsignatures";

    private const string CurrentUser = "Current User";
    private const string PowerPointDocument = "PowerPoint Document";

    private static readonly HashSet<string> s_excludedStorages = new(StringComparer.OrdinalIgnoreCase)
    {
        "\u0005Bagaaqy23kudbhchAaq5u2chNd", "\u0006DataSpaces", StorageName, "MsoDataStore",
    };

    private static readonly HashSet<string> s_excludedStreams = new(StringComparer.OrdinalIgnoreCase)
    {
        "\u0009DRMContent", "_signatures", "\u0005SummaryInformation", "\u0005DocumentSummaryInformation",
    };

    /// <summary>Verifies every XML signature of a compound file.</summary>
    /// <param name="root">The root storage of the file.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The signatures in the order of their stream names; empty when the file has none.</returns>
    /// <exception cref="ResourceLimitExceededException">There are more signatures, or a larger one, than the security limits allow.</exception>
    internal static IReadOnlyList<DigitalSignature> Verify(CfbStorage root, VerificationOptions? options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(scope);
        var streams = new List<CfbStreamEntry>();
        foreach (CfbEntry entry in root.Entries)
        {
            if (entry is CfbStorage storage && string.Equals(storage.Name, StorageName, StringComparison.OrdinalIgnoreCase))
            {
                foreach (CfbEntry child in storage.Entries)
                {
                    if (child is CfbStreamEntry stream)
                    {
                        streams.Add(stream);
                    }
                }
            }
        }

        if (streams.Count > SecurityLimits.MaxSignaturesPerPackage)
        {
            ThrowLimit(scope, SignatureReadLimits.MaxSignaturesName, SecurityLimits.MaxSignaturesPerPackage, streams.Count);
        }

        streams.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
        VerificationOptions effective = options ?? new VerificationOptions();
        DateTimeOffset verificationTime = effective.VerificationTime ?? scope.TimeProvider.GetUtcNow();
        var results = new List<DigitalSignature>(streams.Count);
        foreach (CfbStreamEntry stream in streams)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            results.Add(VerifySignature(root, stream, effective, verificationTime, scope));
        }

        return results;
    }

    private static DigitalSignature VerifySignature(CfbStorage root, CfbStreamEntry stream, VerificationOptions options, DateTimeOffset verificationTime, OperationScope scope)
    {
        if (stream.Length > SecurityLimits.MaxSignaturePartBytes)
        {
            ThrowLimit(scope, SignatureReadLimits.MaxPartBytesName, SecurityLimits.MaxSignaturePartBytes, stream.Length);
        }

        var bytes = new MemoryStream();
        using (Stream content = stream.OpenRead())
        {
            content.CopyTo(bytes);
        }

        bytes.Position = 0;
        XmlDocument? document = OpcSignatureLocator.LoadDocument(bytes, StorageName, scope);
        if (document?.DocumentElement is not { LocalName: "Signature", NamespaceURI: "http://www.w3.org/2000/09/xmldsig#" })
        {
            SignatureProblem[] malformed = [new SignatureProblem(SignatureProblemKind.MalformedSignature, null)];
            return new DigitalSignature(SignatureKind.BinaryXmlDsig, null, SignatureValidity.Invalid, malformed);
        }

        Dictionary<string, CfbStreamEntry> streams = CollectStreams(root);
        var verified = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var signed = new SignatureVerifier.SignedContent(
            SignatureKind.BinaryXmlDsig,
            guard => VerifyManifest(guard, streams, verified, scope),
            _ =>
            {
                var covered = new List<string>();
                var uncovered = new List<string>();
                foreach (string path in streams.Keys)
                {
                    (verified.Contains(path) ? covered : uncovered).Add(path);
                }

                covered.Sort(StringComparer.Ordinal);
                uncovered.Sort(StringComparer.Ordinal);
                return (covered, uncovered, uncovered.Count == 0);
            });

        // The stream name is a number; it names the signature in diagnostics as the parts of package signatures do.
        var located = new LocatedSignature(PartName.Parse("/_xmlsignatures/signature.xml"), document, []);
        return SignatureVerifier.VerifyXml(signed, located, options, verificationTime, scope);
    }

    /// <summary>Finds the streams that a signature has to cover ([MS-OFFCRYPTO] 2.5.2.4).</summary>
    /// <param name="root">The root storage of the file.</param>
    /// <returns>The streams by their paths: the names of the storages and of the stream, separated by slashes.</returns>
    internal static Dictionary<string, CfbStreamEntry> CollectStreams(CfbStorage root)
    {
        var streams = new Dictionary<string, CfbStreamEntry>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<(CfbStorage Storage, string Path)>();
        pending.Push((root, string.Empty));
        while (pending.Count > 0)
        {
            (CfbStorage storage, string path) = pending.Pop();
            foreach (CfbEntry entry in storage.Entries)
            {
                if (entry is CfbStorage child && !s_excludedStorages.Contains(child.Name))
                {
                    pending.Push((child, path + child.Name + "/"));
                }
                else if (entry is CfbStreamEntry stream && !s_excludedStreams.Contains(stream.Name))
                {
                    streams[path + stream.Name] = stream;
                }
            }
        }

        return streams;
    }

    private static ManifestVerification VerifyManifest(ReferenceGuard guard, Dictionary<string, CfbStreamEntry> streams, HashSet<string> verified, OperationScope scope)
    {
        ManifestStatus status = ManifestReferenceVerifier.FindPackageObject(guard, out XmlElement? packageObject);
        if (status != ManifestStatus.Found)
        {
            return new ManifestVerification(status, []);
        }

        if (guard.RejectsDocument)
        {
            return new ManifestVerification(ManifestStatus.SignatureRejected, []) { PackageObject = packageObject };
        }

        var results = new List<ManifestReferenceResult>();
        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool hasManifest = false;
        for (XmlNode? manifest = packageObject!.FirstChild; manifest is not null; manifest = manifest.NextSibling)
        {
            if (!ManifestReferenceVerifier.IsDsig(manifest, "Manifest"))
            {
                continue;
            }

            hasManifest = true;
            for (XmlNode? reference = manifest.FirstChild; reference is not null; reference = reference.NextSibling)
            {
                if (!ManifestReferenceVerifier.IsDsig(reference, "Reference"))
                {
                    continue;
                }

                scope.Cancellation.ThrowIfCancellationRequested();
                if (results.Count >= SecurityLimits.MaxReferencesPerSignature)
                {
                    ThrowLimit(scope, SignatureReadLimits.MaxReferencesName, SecurityLimits.MaxReferencesPerSignature, results.Count + 1L);
                }

                results.Add(VerifyReference((XmlElement)reference, results.Count, streams, claimed, verified));
            }
        }

        return hasManifest
            ? new ManifestVerification(ManifestStatus.Found, results) { PackageObject = packageObject }
            : new ManifestVerification(ManifestStatus.ManifestMissing, []) { PackageObject = packageObject };
    }

    private static ManifestReferenceResult VerifyReference(
        XmlElement reference,
        int index,
        Dictionary<string, CfbStreamEntry> streams,
        HashSet<string> claimed,
        HashSet<string> verified)
    {
        string? uri = reference.GetAttributeNode("URI")?.Value;
        var result = new ManifestReferenceResult(index, uri, ManifestReferenceStatus.Malformed);
        if (uri is null
            || !ManifestReferenceVerifier.TryReadChildren(reference, out XmlElement? transforms, out XmlElement? digestMethod, out XmlElement? digestValue)
            || digestMethod!.GetAttributeNode("Algorithm")?.Value is not { } algorithm)
        {
            return result;
        }

        result = result with { DigestMethod = algorithm };
        if (transforms is not null)
        {
            return result with { Status = ManifestReferenceStatus.UnsupportedTransform };
        }

        if (!SignatureAlgorithms.TryGetDigest(algorithm, out DigestAlgorithm? digest))
        {
            return result with { Status = ManifestReferenceStatus.UnsupportedDigestMethod };
        }

        if (ManifestReferenceVerifier.ReadDigestValue(digestValue!, digest!.SizeInBytes) is not { } expected)
        {
            return result;
        }

        string[] segments = (uri.StartsWith('/') ? uri[1..] : uri).Split('/');
        for (int i = 0; i < segments.Length; i++)
        {
            segments[i] = Uri.UnescapeDataString(segments[i]);
        }

        string path = string.Join('/', segments);
        if (!streams.TryGetValue(path, out CfbStreamEntry? stream))
        {
            return result with { Status = ManifestReferenceStatus.Unresolved, ResolveError = PackageReferenceError.PartMissing };
        }

        if (!claimed.Add(path))
        {
            return result with { Status = ManifestReferenceStatus.DuplicateReference, GuardViolation = ReferenceGuardViolation.RepeatedResolution };
        }

        if (!CryptographicOperations.FixedTimeEquals(ComputeDigest(path, stream, streams, digest), expected))
        {
            return result with { Status = ManifestReferenceStatus.DigestMismatch };
        }

        verified.Add(path);
        return result with { Status = ManifestReferenceStatus.Valid };
    }

    /// <summary>Computes the digest of a stream as a signature holds it.</summary>
    /// <param name="path">The path of the stream.</param>
    /// <param name="stream">The stream.</param>
    /// <param name="streams">All streams of the file: they tell a PPT file, whose <c>Current User</c> stream is hashed as empty.</param>
    /// <param name="digest">The digest algorithm.</param>
    /// <returns>The digest.</returns>
    internal static byte[] ComputeDigest(string path, CfbStreamEntry stream, Dictionary<string, CfbStreamEntry> streams, DigestAlgorithm digest)
    {
        using var hash = IncrementalHash.CreateHash(digest.Name);
        bool hashedAsEmpty = string.Equals(path, CurrentUser, StringComparison.OrdinalIgnoreCase) && streams.ContainsKey(PowerPointDocument);
        if (!hashedAsEmpty)
        {
            byte[] buffer = new byte[81_920];
            using Stream content = stream.OpenRead();
            int read;
            while ((read = content.Read(buffer, 0, buffer.Length)) > 0)
            {
                hash.AppendData(buffer, 0, read);
            }
        }

        return hash.GetHashAndReset();
    }

    private static void ThrowLimit(OperationScope scope, string limitName, long configured, long observed)
    {
        scope.Diagnostics.ThrowLimitExceeded(new LimitId(limitName), configured, observed, new DiagnosticLocation(PartName: StorageName));
    }
}
