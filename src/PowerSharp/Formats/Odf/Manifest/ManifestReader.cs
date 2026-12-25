// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Manifest;

/// <summary>
/// Reads <c>META-INF/manifest.xml</c> of an ODF package and compares it with the ZIP archive (OASIS ODF 1.4 Part 2 section 3.4; FR-ODP-003,
/// FR-ODP-004, FR-ODP-007).
/// </summary>
/// <remarks>
/// <para>
/// Reading is two steps so that the media type fallback of <see cref="OdfPackage"/> (FR-ODP-002) can use the manifest before the package is
/// recognized. <see cref="Parse"/> reads the manifest as it is and reports only what is wrong inside it. <see cref="Reconcile"/> then compares
/// the entries with the archive and makes the manifest the package uses. <see cref="Read"/> does both.
/// </para>
/// <list type="bullet">
/// <item><description>
/// The elements and attributes of the <c>urn:oasis:names:tc:opendocument:xmlns:manifest:1.0</c> namespace are read: <c>manifest:version</c> of
/// the root, and of each <c>manifest:file-entry</c> <c>manifest:full-path</c>, <c>manifest:media-type</c>, <c>manifest:version</c>,
/// <c>manifest:size</c>, <c>manifest:preferred-view-mode</c> and the <c>manifest:encryption-data</c> element with its <c>manifest:algorithm</c>,
/// <c>manifest:start-key-generation</c>, <c>manifest:key-derivation</c> (with the Argon2id attributes <c>argon2-iterations</c>, <c>argon2-memory</c> and <c>argon2-lanes</c> of ODF 1.4,
/// in the manifest or the <c>loext</c> namespace) and <c>manifest:keyinfo</c> children. Attributes written without a
/// namespace, as some producers do, are accepted. Everything else is skipped.
/// </description></item>
/// <item><description>
/// A <c>manifest:size</c>, <c>manifest:key-size</c> or <c>manifest:iteration-count</c> that is not a non-negative (positive for the latter two)
/// decimal number that fits, and a Base64 value that is invalid or longer than 1,024 bytes, is ignored with PS2308. An entry without a
/// <c>manifest:full-path</c> is ignored with PS2308 and a repeated path with PS2306; the first entry of a path wins.
/// </description></item>
/// <item><description>
/// A missing manifest, one that is not well-formed XML and one whose root is not <c>manifest:manifest</c> are reconstructed from the archive and
/// reported with PS2302. The reconstruction makes an entry for every file of the archive that is not <c>mimetype</c> or under
/// <c>META-INF/</c>, with the media type inferred from the path (and, for a directory that holds a <c>content.xml</c>, from the document element
/// of that file), and for every such directory a subdocument entry (FR-ODP-007).
/// </description></item>
/// <item><description>
/// A parsed manifest is checked against the archive. A listed file or directory that the archive does not have is reported with PS2303 and left
/// out of the entries; a file that the archive has and the manifest does not list is reported with PS2303 and kept, with an inferred entry.
/// </description></item>
/// </list>
/// <para>
/// Nothing is allocated by a size that the document claims: the manifest is read forward by the safe XML reader, whose limits apply, and every
/// decoded value is at most 1,024 bytes.
/// </para>
/// </remarks>
internal static partial class ManifestReader
{
    private const int MaxDecodedBytes = 1024;

    private const string LoextNamespace = "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0";

    // A Base64 text for MaxDecodedBytes bytes is at most 1,368 characters; white space inside it is allowed, so the cap leaves room.
    private const int MaxEncodedChars = 2048;

    private static readonly SafeXmlReaderOptions s_xmlOptions = new(XmlDtdPolicy.Ignore) { ReportNonUtfEncoding = false };

    /// <summary>Reads the manifest and makes the manifest of the package: <see cref="Parse"/> followed by <see cref="Reconcile"/>.</summary>
    /// <param name="zip">The reader of the archive.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="packageMediaType">The media type of the package (from <c>mimetype</c> or the manifest), used for a root entry that the manifest lacks.</param>
    /// <returns>The manifest to use.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The manifest or a part read to infer a media type exceeds an XML or archive limit (PS0511).</exception>
    public static OdfManifest Read(ZipPackageReader zip, OperationScope scope, string packageMediaType)
    {
        return Reconcile(zip, scope, Parse(zip, scope), packageMediaType);
    }

    /// <summary>
    /// Reads <c>META-INF/manifest.xml</c> as it is. Nothing is reported about the archive; invalid attribute values (PS2308) and repeated paths
    /// (PS2306) are.
    /// </summary>
    /// <param name="zip">The reader of the archive.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>What was found; never <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The manifest exceeds an XML limit (PS0511).</exception>
    public static OdfManifestParse Parse(ZipPackageReader zip, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(zip);
        ArgumentNullException.ThrowIfNull(scope);
        if (!zip.TryGetEntry(OdfFormatDetection.ManifestEntryName, out ZipPackageEntry? entry))
        {
            return new OdfManifestParse(OdfManifestStatus.Missing, null, []);
        }

        var state = new ParseState(scope);
        try
        {
            using XmlReader reader = zip.CreateXmlReader(entry, s_xmlOptions, OdfFormatDetection.ManifestEntryName);
            return ReadDocument(reader, state);
        }
        catch (XmlException exception)
        {
            return state.ToResult(OdfManifestStatus.Malformed, exception.LineNumber, exception.LinePosition);
        }
    }

    private static OdfManifestParse ReadDocument(XmlReader reader, ParseState state)
    {
        if (reader.MoveToContent() != XmlNodeType.Element || !IsManifestElement(reader, "manifest"))
        {
            return state.ToResult(OdfManifestStatus.Malformed, null, null);
        }

        state.Version = Attribute(reader, "version");
        if (reader.IsEmptyElement)
        {
            return state.ToResult(OdfManifestStatus.Parsed, null, null);
        }

        int depth = reader.Depth;
        reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element && IsManifestElement(reader, "file-entry"))
            {
                ReadFileEntry(reader, state);
            }
            else if (reader.NodeType == XmlNodeType.Element && IsManifestElement(reader, "encrypted-key") && state.EncryptedKeys.Count < OdfPgpKeyInfo.MaxKeys)
            {
                state.EncryptedKeys.Add(OdfPgpKeyInfo.Read(reader));
            }
            else
            {
                reader.Skip();
            }
        }

        return state.ToResult(OdfManifestStatus.Parsed, null, null);
    }

    // Reads the attributes and the encryption data of one file-entry and leaves the reader after its end.
    private static void ReadFileEntry(XmlReader reader, ParseState state)
    {
        DiagnosticLocation location = ParseState.Here(reader);
        string? path = Attribute(reader, "full-path");
        string mediaType = Attribute(reader, "media-type") ?? string.Empty;
        string? version = Attribute(reader, "version");
        string? preferredViewMode = Attribute(reader, "preferred-view-mode");
        long? size = null;
        string? sizeText = Attribute(reader, "size");
        if (sizeText is not null)
        {
            size = ParseNumber(sizeText, "size", path, reader, state);
        }

        OdfEncryptionData? encryption = null;
        if (reader.IsEmptyElement)
        {
            reader.Read();
        }
        else
        {
            int depth = reader.Depth;
            reader.Read();
            while (!reader.EOF && reader.Depth > depth)
            {
                if (encryption is null && reader.NodeType == XmlNodeType.Element && IsManifestElement(reader, "encryption-data"))
                {
                    encryption = ReadEncryption(reader, path, state);
                }
                else
                {
                    reader.Skip();
                }
            }

            reader.Read();
        }

        state.Add(path, new ManifestEntry(path ?? string.Empty, mediaType, version, size, preferredViewMode, encryption), location);
    }

    // Reads one manifest:encryption-data element and leaves the reader after its end.
    private static OdfEncryptionData ReadEncryption(XmlReader reader, string? path, ParseState state)
    {
        string? checksumType = Attribute(reader, "checksum-type");
        ImmutableArray<byte> checksum = Decode(Attribute(reader, "checksum"), "checksum", path, reader, state);
        string? algorithmName = null;
        ImmutableArray<byte> initialisationVector = [];
        string? startKeyGenerationName = null;
        int? startKeySize = null;
        string? keyDerivationName = null;
        int? keySize = null;
        int? iterationCount = null;
        ImmutableArray<byte> salt = [];
        bool hasKeyInfo = false;
        int? argon2Iterations = null;
        int? argon2MemoryKiB = null;
        int? argon2Lanes = null;

        if (reader.IsEmptyElement)
        {
            reader.Read();
        }
        else
        {
            int depth = reader.Depth;
            reader.Read();
            while (!reader.EOF && reader.Depth > depth)
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    reader.Skip();
                }
                else if (IsManifestElement(reader, "algorithm"))
                {
                    algorithmName = Attribute(reader, "algorithm-name");
                    initialisationVector = Decode(Attribute(reader, "initialisation-vector"), "initialisation-vector", path, reader, state);
                    reader.Skip();
                }
                else if (IsManifestElement(reader, "start-key-generation"))
                {
                    startKeyGenerationName = Attribute(reader, "start-key-generation-name");
                    startKeySize = ParseInt(Attribute(reader, "key-size"), "start-key-size", path, reader, state);
                    reader.Skip();
                }
                else if (IsManifestElement(reader, "key-derivation"))
                {
                    keyDerivationName = Attribute(reader, "key-derivation-name");
                    keySize = ParseInt(Attribute(reader, "key-size"), "key-size", path, reader, state);
                    iterationCount = ParseInt(Attribute(reader, "iteration-count"), "iteration-count", path, reader, state);
                    salt = Decode(Attribute(reader, "salt"), "salt", path, reader, state);
                    argon2Iterations = ParseInt(ExtensionAttribute(reader, "argon2-iterations"), "argon2-iterations", path, reader, state);
                    argon2MemoryKiB = ParseInt(ExtensionAttribute(reader, "argon2-memory"), "argon2-memory", path, reader, state);
                    argon2Lanes = ParseInt(ExtensionAttribute(reader, "argon2-lanes"), "argon2-lanes", path, reader, state);
                    reader.Skip();
                }
                else
                {
                    hasKeyInfo |= IsManifestElement(reader, "keyinfo");
                    reader.Skip();
                }
            }

            reader.Read();
        }

        return new OdfEncryptionData(
            checksumType,
            checksum,
            algorithmName,
            initialisationVector,
            startKeyGenerationName,
            startKeySize,
            keyDerivationName,
            keySize,
            iterationCount,
            salt,
            hasKeyInfo,
            argon2Iterations,
            argon2MemoryKiB,
            argon2Lanes);
    }

    private static bool IsManifestElement(XmlReader reader, string localName)
    {
        return reader.LocalName == localName && reader.NamespaceURI == OdfFormatDetection.ManifestNamespace;
    }

    // Producers that wrote the attributes without the namespace exist; the prefix-less form is accepted too.
    private static string? Attribute(XmlReader reader, string localName)
    {
        return reader.GetAttribute(localName, OdfFormatDetection.ManifestNamespace) ?? reader.GetAttribute(localName);
    }

    // The Argon2id parameters of ODF 1.4 are written in the manifest namespace by some producers and with the loext prefix by LibreOffice.
    private static string? ExtensionAttribute(XmlReader reader, string localName)
    {
        return Attribute(reader, localName) ?? reader.GetAttribute(localName, LoextNamespace);
    }

    private static int? ParseInt(string? text, string attribute, string? path, XmlReader reader, ParseState state)
    {
        if (text is null)
        {
            return null;
        }

        long? value = ParseNumber(text, attribute, path, reader, state);
        if (value is null)
        {
            return null;
        }

        if (value is 0 or > int.MaxValue)
        {
            state.Invalid(attribute, path, reader);
            return null;
        }

        return (int)value.Value;
    }

    // A decimal number of digits only (no sign, no exponent); a value that does not fit in a long is invalid.
    private static long? ParseNumber(string text, string attribute, string? path, XmlReader reader, ParseState state)
    {
        string trimmed = text.Trim();
        if (trimmed.Length > 0 && long.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out long value))
        {
            return value;
        }

        state.Invalid(attribute, path, reader);
        return null;
    }

    private static ImmutableArray<byte> Decode(string? text, string attribute, string? path, XmlReader reader, ParseState state)
    {
        if (text is null)
        {
            return [];
        }

        if (text.Length <= MaxEncodedChars)
        {
            byte[] buffer = new byte[MaxDecodedBytes + 3];
            if (Convert.TryFromBase64String(text, buffer, out int written) && written <= MaxDecodedBytes)
            {
                return ImmutableArray.Create(buffer, 0, written);
            }
        }

        state.Invalid(attribute, path, reader);
        return [];
    }

    private sealed class ParseState
    {
        private readonly OperationScope _scope;
        private readonly ImmutableArray<ManifestEntry>.Builder _entries = ImmutableArray.CreateBuilder<ManifestEntry>();
        private readonly HashSet<string> _paths = new(StringComparer.Ordinal);

        public ParseState(OperationScope scope)
        {
            _scope = scope;
        }

        public string? Version { get; set; }

        public ImmutableArray<OdfPgpKeyInfo>.Builder EncryptedKeys { get; } = ImmutableArray.CreateBuilder<OdfPgpKeyInfo>();

        public static DiagnosticLocation Here(XmlReader reader)
        {
            if (reader is IXmlLineInfo info && info.HasLineInfo())
            {
                return new DiagnosticLocation(PartName: OdfFormatDetection.ManifestEntryName, Line: info.LineNumber, Column: info.LinePosition);
            }

            return new DiagnosticLocation(PartName: OdfFormatDetection.ManifestEntryName);
        }

        public void Add(string? path, ManifestEntry entry, DiagnosticLocation location)
        {
            if (string.IsNullOrEmpty(path))
            {
                _scope.Diagnostics.Report(DiagnosticDescriptors.InvalidAttributeValueIgnored, location, deduplicationKey: "full-path:");
            }
            else if (!_paths.Add(path))
            {
                _scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "duplicate:" + path);
            }
            else
            {
                _entries.Add(entry);
            }
        }

        public void Invalid(string attribute, string? path, XmlReader reader)
        {
            _scope.Diagnostics.Report(DiagnosticDescriptors.InvalidAttributeValueIgnored, Here(reader), deduplicationKey: attribute + ":" + path);
        }

        public OdfManifestParse ToResult(OdfManifestStatus status, int? line, int? column)
        {
            return new OdfManifestParse(status, Version, _entries.ToImmutable(), line is > 0 ? line : null, column is > 0 ? column : null) { EncryptedKeys = EncryptedKeys.ToImmutable() };
        }
    }
}
