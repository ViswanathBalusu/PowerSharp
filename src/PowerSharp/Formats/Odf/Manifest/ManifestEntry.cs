// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;

namespace PowerSharp.Formats.Odf.Manifest;

/// <summary>The kind of document that a subdocument directory holds, from the media type of its manifest entry (FR-ODP-007).</summary>
internal enum OdfSubdocumentKind
{
    /// <summary>The entry is not a subdocument directory: it is a file, the root, or a directory whose media type is not an OpenDocument type.</summary>
    None,

    /// <summary><c>application/vnd.oasis.opendocument.chart</c>: a chart.</summary>
    Chart,

    /// <summary><c>application/vnd.oasis.opendocument.formula</c>: a formula (MathML).</summary>
    Formula,

    /// <summary><c>application/vnd.oasis.opendocument.text</c>: a text document.</summary>
    Text,

    /// <summary><c>application/vnd.oasis.opendocument.spreadsheet</c>: a spreadsheet.</summary>
    Spreadsheet,

    /// <summary><c>application/vnd.oasis.opendocument.graphics</c>: a drawing.</summary>
    Drawing,

    /// <summary><c>application/vnd.oasis.opendocument.presentation</c>: a presentation.</summary>
    Presentation,

    /// <summary>Another OpenDocument type (image, database, master or web text, or a template type of any kind).</summary>
    OtherOdf,
}

/// <summary>The media types of the subdocuments that a presentation can embed (ODF 1.4 Part 2 section 3.4; FR-ODP-007).</summary>
internal static class OdfSubdocument
{
    private const string Prefix = "application/vnd.oasis.opendocument.";
    private const string TemplateSuffix = "-template";

    /// <summary>Tells what a media type says about a subdocument directory.</summary>
    /// <param name="mediaType">The media type of the manifest entry of the directory; the letter case is ignored.</param>
    /// <returns>The kind; <see cref="OdfSubdocumentKind.None"/> for <see langword="null"/>, an empty value and a media type that is not an OpenDocument one.</returns>
    public static OdfSubdocumentKind Classify(string? mediaType)
    {
        if (string.IsNullOrEmpty(mediaType) || !mediaType.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return OdfSubdocumentKind.None;
        }

        ReadOnlySpan<char> name = mediaType.AsSpan(Prefix.Length);
        if (name.EndsWith(TemplateSuffix, StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^TemplateSuffix.Length];
        }

        if (name.Equals("chart", StringComparison.OrdinalIgnoreCase))
        {
            return OdfSubdocumentKind.Chart;
        }

        if (name.Equals("formula", StringComparison.OrdinalIgnoreCase))
        {
            return OdfSubdocumentKind.Formula;
        }

        if (name.Equals("text", StringComparison.OrdinalIgnoreCase))
        {
            return OdfSubdocumentKind.Text;
        }

        if (name.Equals("spreadsheet", StringComparison.OrdinalIgnoreCase))
        {
            return OdfSubdocumentKind.Spreadsheet;
        }

        if (name.Equals("graphics", StringComparison.OrdinalIgnoreCase))
        {
            return OdfSubdocumentKind.Drawing;
        }

        return name.Equals("presentation", StringComparison.OrdinalIgnoreCase) ? OdfSubdocumentKind.Presentation : OdfSubdocumentKind.OtherOdf;
    }
}

/// <summary>
/// What a <c>manifest:encryption-data</c> element says about how one package entry is encrypted (ODF 1.4 Part 2 section 3.4.5 and following;
/// FR-ODP-340, FR-ODP-341). The values are those of the manifest, unchecked beyond their syntax; the decryption task decides which algorithms it supports.
/// </summary>
/// <param name="ChecksumType">The value of <c>manifest:checksum-type</c> (a URN such as <c>urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k</c>, or the legacy <c>SHA1/1K</c>), or <see langword="null"/>.</param>
/// <param name="Checksum">The decoded <c>manifest:checksum</c>; empty when absent or not valid Base64.</param>
/// <param name="AlgorithmName">The value of <c>manifest:algorithm-name</c> of the <c>manifest:algorithm</c> child, or <see langword="null"/>.</param>
/// <param name="InitialisationVector">The decoded <c>manifest:initialisation-vector</c>; empty when absent or not valid Base64.</param>
/// <param name="StartKeyGenerationName">The value of <c>manifest:start-key-generation-name</c>, or <see langword="null"/> (the format then implies SHA-1).</param>
/// <param name="StartKeySize">The <c>manifest:key-size</c> of the <c>manifest:start-key-generation</c> child in bytes, or <see langword="null"/> (the format then implies 20).</param>
/// <param name="KeyDerivationName">The value of <c>manifest:key-derivation-name</c>, or <see langword="null"/>.</param>
/// <param name="KeySize">The <c>manifest:key-size</c> of the <c>manifest:key-derivation</c> child in bytes, or <see langword="null"/> (the format then implies 16).</param>
/// <param name="IterationCount">The <c>manifest:iteration-count</c> of the key derivation, or <see langword="null"/>.</param>
/// <param name="Salt">The decoded <c>manifest:salt</c>; empty when absent or not valid Base64.</param>
/// <param name="HasKeyInfo">Whether the element has a <c>manifest:keyinfo</c> child (OpenPGP key transport, FR-ODP-349).</param>
internal sealed record OdfEncryptionData(
    string? ChecksumType,
    ImmutableArray<byte> Checksum,
    string? AlgorithmName,
    ImmutableArray<byte> InitialisationVector,
    string? StartKeyGenerationName,
    int? StartKeySize,
    string? KeyDerivationName,
    int? KeySize,
    int? IterationCount,
    ImmutableArray<byte> Salt,
    bool HasKeyInfo);

/// <summary>
/// One <c>manifest:file-entry</c> of <c>META-INF/manifest.xml</c>, or an entry that the reader inferred from the ZIP archive (FR-ODP-003,
/// FR-ODP-004, FR-ODP-007). The package root, a file and a directory are entries of the same shape.
/// </summary>
/// <param name="FullPath">The value of <c>manifest:full-path</c>: <c>/</c> for the package root, a path without a leading slash for a file, and one that ends with <c>/</c> for a directory.</param>
/// <param name="MediaType">The value of <c>manifest:media-type</c>; empty when the manifest gives none or the entry is inferred and its type is unknown.</param>
/// <param name="Version">The value of <c>manifest:version</c> of the entry (the ODF version of a subdocument or the root), or <see langword="null"/>.</param>
/// <param name="Size">The value of <c>manifest:size</c>: the size of the decrypted, uncompressed data of an encrypted entry, or <see langword="null"/>.</param>
/// <param name="PreferredViewMode">The value of <c>manifest:preferred-view-mode</c> (<c>edit</c>, <c>presentation-slide-show</c>, <c>read-only</c> or an extension value), or <see langword="null"/>.</param>
/// <param name="Encryption">The encryption data, or <see langword="null"/> when the entry is not encrypted.</param>
/// <param name="IsInferred"><see langword="true"/> when the manifest does not list the entry and the reader made it from the ZIP archive.</param>
internal sealed record ManifestEntry(
    string FullPath,
    string MediaType,
    string? Version = null,
    long? Size = null,
    string? PreferredViewMode = null,
    OdfEncryptionData? Encryption = null,
    bool IsInferred = false)
{
    /// <summary>The full path of the package root entry.</summary>
    public const string RootPath = "/";

    /// <summary>Gets a value indicating whether this is the root entry of the package (<c>manifest:full-path</c> is <c>/</c>).</summary>
    public bool IsRoot => string.Equals(FullPath, RootPath, StringComparison.Ordinal);

    /// <summary>Gets a value indicating whether this entry is a directory: a path with a name that ends with <c>/</c> (the root is not one).</summary>
    public bool IsDirectory => FullPath.Length > 1 && FullPath[^1] == '/';

    /// <summary>Gets a value indicating whether the entry has encryption data (FR-ODP-340).</summary>
    public bool IsEncrypted => Encryption is not null;

    /// <summary>
    /// Gets what kind of subdocument this entry is: for a directory whose media type is an OpenDocument type, the kind (FR-ODP-007);
    /// for anything else <see cref="OdfSubdocumentKind.None"/>.
    /// </summary>
    public OdfSubdocumentKind SubdocumentKind => IsDirectory ? OdfSubdocument.Classify(MediaType) : OdfSubdocumentKind.None;
}
