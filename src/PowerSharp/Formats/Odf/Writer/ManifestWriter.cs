// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Xml;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// Writes <c>META-INF/manifest.xml</c> of an ODF package (OASIS ODF 1.4 Part 2 section 3.4; FR-ODP-011, FR-ODP-370, FR-ODP-394): the root entry
/// with the media type of the package and <c>manifest:version</c> of the written edition, then the entries as the caller lists them.
/// </summary>
/// <remarks>
/// <para>
/// The only namespace of the part is <c>manifest:</c>. The root element has <c>manifest:version</c>; every <c>manifest:file-entry</c> has
/// <c>manifest:full-path</c>, <c>manifest:media-type</c> (empty when the type is not known, as the schema requires the attribute) and, when the
/// entry has them, <c>manifest:version</c>, <c>manifest:size</c> and <c>manifest:preferred-view-mode</c>, in that order around the media type
/// (<c>full-path</c>, <c>version</c>, <c>media-type</c>, <c>size</c>, <c>preferred-view-mode</c>). The directory of a subdocument gets the written
/// edition as its <c>manifest:version</c> when the entry has none. An encrypted entry carries a <c>manifest:encryption-data</c> element with the
/// <c>manifest:algorithm</c>, <c>manifest:key-derivation</c> and <c>manifest:start-key-generation</c> children that its data holds, in the order
/// in which LibreOffice writes them, and its <c>manifest:size</c> is required because a reader checks the inflated size against it (FR-ODP-343).
/// </para>
/// <para>
/// The entries are written in the order given, so the caller decides the order (the package writer sorts by path). The output is that of
/// <see cref="SafeXml.CreateWriter"/>, which is deterministic. OpenPGP key transport cannot be written yet and is refused. The Argon2id parameters
/// of AES-GCM encryption (FR-ODP-347) are written as LibreOffice writes and reads them, as <c>loext:argon2-iterations</c>,
/// <c>loext:argon2-memory</c> and <c>loext:argon2-lanes</c> of <c>manifest:key-derivation</c>; the <c>loext</c> namespace is declared on the root
/// element only when an entry has them.
/// </para>
/// </remarks>
internal static class ManifestWriter
{
    private const string Prefix = "manifest";
    private const string LoextPrefix = "loext";

    private static readonly SafeXmlWriterOptions s_options = new(WriteDeclaration: true, Standalone: false);

    /// <summary>Writes the manifest.</summary>
    /// <param name="output">The stream that receives the manifest. It is not closed.</param>
    /// <param name="version">The edition of ODF that the package is written for.</param>
    /// <param name="packageMediaType">The media type of the package, written as that of the root entry (<c>/</c>).</param>
    /// <param name="entries">The entries below the root, in the order in which they are written; none of them is the root.</param>
    /// <param name="encryptedKeys">The session key of the package, encrypted to each of its OpenPGP recipients (FR-ODP-349), or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">An argument or an entry is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is not a member of <see cref="OdfVersion"/>.</exception>
    /// <exception cref="ArgumentException">
    /// An entry has no path, is the root, repeats a path, or is encrypted without <see cref="ManifestEntry.Size"/>; or its encryption data has
    /// a <c>manifest:keyinfo</c> child, which the format does not define, or some but not all of the Argon2id parameters.
    /// </exception>
    public static void Write(Stream output, OdfVersion version, string packageMediaType, IReadOnlyList<ManifestEntry> entries, IReadOnlyList<OdfPgpKeyInfo>? encryptedKeys = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(packageMediaType);
        ArgumentNullException.ThrowIfNull(entries);
        string versionText = OdfXmlPartWriter.VersionText(version);

        var paths = new HashSet<string>(entries.Count, StringComparer.Ordinal);
        bool argon2 = false;
        foreach (ManifestEntry entry in entries)
        {
            ArgumentNullException.ThrowIfNull(entry, nameof(entries));
            if (Check(entry, paths) is { } problem)
            {
                throw new ArgumentException(problem, nameof(entries));
            }

            argon2 |= entry.Encryption?.Argon2Parameters is not null;
        }

        using XmlWriter writer = SafeXml.CreateWriter(output, s_options);
        writer.WriteStartElement(Prefix, "manifest", OdfNamespaces.ManifestUri);

        // Declared explicitly so that it comes before manifest:version; the framework writer would put an implicit declaration after the attributes.
        var declarations = new NamespaceDeclarations();
        _ = declarations.Add(Prefix, OdfNamespaces.ManifestUri);
        if (argon2)
        {
            _ = declarations.Add(LoextPrefix, OdfNamespaces.LoextUri);
        }

        declarations.WriteTo(writer);
        writer.WriteAttributeString(Prefix, "version", OdfNamespaces.ManifestUri, versionText);
        foreach (OdfPgpKeyInfo key in encryptedKeys ?? [])
        {
            // The schema has them before the first file.
            key.Write(writer, Prefix);
        }

        WriteEntry(writer, new ManifestEntry(ManifestEntry.RootPath, packageMediaType, versionText), versionText);
        foreach (ManifestEntry entry in entries)
        {
            WriteEntry(writer, entry, versionText);
        }

        writer.WriteEndElement();
        writer.Flush();
    }

    // Returns what is wrong with an entry, or null; the caller throws, so that the exception names the parameter of the public method.
    private static string? Check(ManifestEntry entry, HashSet<string> paths)
    {
        if (string.IsNullOrEmpty(entry.FullPath))
        {
            return "A manifest entry has no path.";
        }

        if (entry.IsRoot)
        {
            return "The root entry is written by the manifest writer and must not be listed.";
        }

        if (!paths.Add(entry.FullPath))
        {
            return "The manifest lists the path " + entry.FullPath + " twice.";
        }

        if (entry.Encryption is { } data)
        {
            if (entry.Size is null)
            {
                return "The encrypted entry " + entry.FullPath + " has no size; manifest:size is required for it.";
            }

            if (data.HasKeyInfo)
            {
                return "The encryption data of " + entry.FullPath + " has a manifest:keyinfo element, which the format does not define there.";
            }

            if (data.Argon2Parameters is null && (data.Argon2Iterations is not null || data.Argon2MemoryKiB is not null || data.Argon2Lanes is not null))
            {
                return "The encryption data of " + entry.FullPath + " has some but not all of the Argon2id parameters.";
            }
        }

        return null;
    }

    private static void WriteEntry(XmlWriter writer, ManifestEntry entry, string versionText)
    {
        writer.WriteStartElement(Prefix, "file-entry", OdfNamespaces.ManifestUri);
        Attribute(writer, "full-path", entry.FullPath);
        string? entryVersion = entry.Version ?? (entry.SubdocumentKind != OdfSubdocumentKind.None ? versionText : null);
        if (entryVersion is not null)
        {
            Attribute(writer, "version", entryVersion);
        }

        Attribute(writer, "media-type", entry.MediaType);
        if (entry.Size is { } size)
        {
            Attribute(writer, "size", size.ToString(CultureInfo.InvariantCulture));
        }

        if (entry.PreferredViewMode is not null)
        {
            Attribute(writer, "preferred-view-mode", entry.PreferredViewMode);
        }

        if (entry.Encryption is { } data)
        {
            WriteEncryption(writer, data);
        }

        writer.WriteEndElement();
    }

    private static void WriteEncryption(XmlWriter writer, OdfEncryptionData data)
    {
        writer.WriteStartElement(Prefix, "encryption-data", OdfNamespaces.ManifestUri);
        if (data.ChecksumType is not null)
        {
            Attribute(writer, "checksum-type", data.ChecksumType);
        }

        if (!data.Checksum.IsDefaultOrEmpty)
        {
            Attribute(writer, "checksum", Base64(data.Checksum));
        }

        if (data.AlgorithmName is not null || !data.InitialisationVector.IsDefaultOrEmpty)
        {
            writer.WriteStartElement(Prefix, "algorithm", OdfNamespaces.ManifestUri);
            if (data.AlgorithmName is not null)
            {
                Attribute(writer, "algorithm-name", data.AlgorithmName);
            }

            if (!data.InitialisationVector.IsDefaultOrEmpty)
            {
                Attribute(writer, "initialisation-vector", Base64(data.InitialisationVector));
            }

            writer.WriteEndElement();
        }

        if (data.KeyDerivationName is not null || data.KeySize is not null || data.IterationCount is not null || !data.Salt.IsDefaultOrEmpty || data.Argon2Parameters is not null)
        {
            writer.WriteStartElement(Prefix, "key-derivation", OdfNamespaces.ManifestUri);
            if (data.KeyDerivationName is not null)
            {
                Attribute(writer, "key-derivation-name", data.KeyDerivationName);
            }

            if (data.KeySize is { } keySize)
            {
                Attribute(writer, "key-size", keySize.ToString(CultureInfo.InvariantCulture));
            }

            if (data.IterationCount is { } iterations)
            {
                Attribute(writer, "iteration-count", iterations.ToString(CultureInfo.InvariantCulture));
            }

            if (!data.Salt.IsDefaultOrEmpty)
            {
                Attribute(writer, "salt", Base64(data.Salt));
            }

            if (data.Argon2Parameters is { } argon2)
            {
                writer.WriteAttributeString(LoextPrefix, "argon2-iterations", OdfNamespaces.LoextUri, argon2.Iterations.ToString(CultureInfo.InvariantCulture));
                writer.WriteAttributeString(LoextPrefix, "argon2-memory", OdfNamespaces.LoextUri, argon2.MemoryKiB.ToString(CultureInfo.InvariantCulture));
                writer.WriteAttributeString(LoextPrefix, "argon2-lanes", OdfNamespaces.LoextUri, argon2.Lanes.ToString(CultureInfo.InvariantCulture));
            }

            writer.WriteEndElement();
        }

        if (data.StartKeyGenerationName is not null || data.StartKeySize is not null)
        {
            writer.WriteStartElement(Prefix, "start-key-generation", OdfNamespaces.ManifestUri);
            if (data.StartKeyGenerationName is not null)
            {
                Attribute(writer, "start-key-generation-name", data.StartKeyGenerationName);
            }

            if (data.StartKeySize is { } startKeySize)
            {
                Attribute(writer, "key-size", startKeySize.ToString(CultureInfo.InvariantCulture));
            }

            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private static void Attribute(XmlWriter writer, string localName, string value)
    {
        writer.WriteAttributeString(Prefix, localName, OdfNamespaces.ManifestUri, value);
    }

    private static string Base64(ImmutableArray<byte> bytes)
    {
        return Convert.ToBase64String(bytes.AsSpan());
    }
}
