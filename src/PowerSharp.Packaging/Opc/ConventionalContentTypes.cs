// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Packaging.Detection;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// The conventional content type of each file extension that a package may hold, which the reader uses to infer a missing content type and the
/// writer uses to decide which extensions get a <c>Default</c> entry (spec 06 section 6.5, FR-PKG-132, FR-PKG-137, FR-PKG-138).
/// </summary>
/// <remarks>
/// The table is the one of section 6.5; E06 checks it against files that current PowerPoint saved and records corrections there (spec 06 open
/// question 2).
/// </remarks>
internal static class ConventionalContentTypes
{
    /// <summary>The content type of a part when no signature and no extension tells anything better.</summary>
    public const string Fallback = "application/octet-stream";

    /// <summary>The content type of relationships parts.</summary>
    public const string Relationships = "application/vnd.openxmlformats-package.relationships+xml";

    private static readonly FrozenDictionary<string, string> s_byExtension = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["rels"] = Relationships,
        ["xml"] = "application/xml",
        ["jpeg"] = "image/jpeg",
        ["jpg"] = "image/jpeg",
        ["png"] = "image/png",
        ["gif"] = "image/gif",
        ["bmp"] = "image/bmp",
        ["tif"] = "image/tiff",
        ["tiff"] = "image/tiff",
        ["emf"] = "image/x-emf",
        ["wmf"] = "image/x-wmf",
        ["svg"] = "image/svg+xml",
        ["wdp"] = "image/vnd.ms-photo",
        ["bin"] = "application/vnd.openxmlformats-officedocument.oleObject",
        ["vml"] = "application/vnd.openxmlformats-officedocument.vmlDrawing",
        ["xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ["docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ["fntdata"] = "application/x-fontdata",
        ["mp3"] = "audio/mpeg",
        ["wav"] = "audio/wav",
        ["m4a"] = "audio/mp4",
        ["mp4"] = "video/mp4",
        ["wma"] = "audio/x-ms-wma",
        ["wmv"] = "video/x-ms-wmv",
        ["glb"] = "model/gltf-binary",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Gets the conventional content type of an extension.</summary>
    /// <param name="extension">The extension in lowercase ASCII without the dot, as <see cref="PartName.Extension"/> gives it.</param>
    /// <param name="contentType">The content type, or <see langword="null"/> when the extension is not in the table.</param>
    /// <returns><see langword="true"/> when the extension is in the table.</returns>
    public static bool TryGet(string extension, [NotNullWhen(true)] out string? contentType)
    {
        ArgumentNullException.ThrowIfNull(extension);
        return s_byExtension.TryGetValue(extension, out contentType);
    }

    /// <summary>Tells whether a content type is the conventional one of an extension: the same media type up to the case of its names (FR-PKG-137).</summary>
    /// <param name="extension">The extension in lowercase ASCII without the dot.</param>
    /// <param name="contentType">The content type of the part, as read.</param>
    /// <returns><see langword="true"/> when the extension is in the table and <paramref name="contentType"/> is its media type.</returns>
    public static bool IsConventional(string extension, string contentType)
    {
        ArgumentNullException.ThrowIfNull(contentType);
        if (!TryGet(extension, out string? conventional))
        {
            return false;
        }

        return ContentType.TryParse(contentType, out ContentType actual)
            && ContentType.TryParse(conventional, out ContentType expected)
            && actual.Equals(expected);
    }

    /// <summary>
    /// Infers the content type of a part that has none (FR-PKG-132, spec 06 section 6.5): first by the media sniffer, then by the extension
    /// table, else <see cref="Fallback"/>.
    /// </summary>
    /// <remarks>
    /// A signature wins over the extension when it names a specific media type with at least high confidence. A signature of a container
    /// family says less than the extension does, so the extension table wins for them: ZIP (an embedded <c>xlsx</c> or <c>docx</c>), compound
    /// file (an embedded <c>bin</c>), ASF (<c>wma</c> against <c>wmv</c>) and the font formats (<c>fntdata</c>). A weak signature loses to
    /// the table too. Without an entry in the table, any signature wins.
    /// </remarks>
    /// <param name="extension">The extension of the part in lowercase ASCII without the dot, or the empty string.</param>
    /// <param name="header">The first bytes of the part (at most <see cref="MediaSniffer.MaxBytes"/> are looked at); empty when the part cannot be read.</param>
    /// <returns>The content type.</returns>
    public static string Infer(string extension, ReadOnlySpan<byte> header)
    {
        SniffResult sniffed = MediaSniffer.Sniff(header);
        bool byTable = TryGet(extension, out string? conventional);
        if (sniffed.IsMatch)
        {
            bool specific = sniffed.Confidence >= DetectionConfidence.High && !IsContainerFamily(sniffed.MediaType);
            if (!byTable || specific)
            {
                return sniffed.MediaType;
            }
        }

        return byTable ? conventional! : Fallback;
    }

    private static bool IsContainerFamily(string mediaType)
    {
        return mediaType is MediaSignatures.Zip or MediaSignatures.Cfb or MediaSignatures.Asf
            or MediaSignatures.Eot or MediaSignatures.Ttf or MediaSignatures.Otf or MediaSignatures.FontCollection
            or MediaSignatures.Woff or MediaSignatures.Woff2;
    }
}
