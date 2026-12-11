// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml;

namespace PowerSharp.Formats.Odf;

/// <summary>What a media type says about an OpenDocument package (FR-ODP-001, FR-ODP-002, FR-ODP-453).</summary>
internal enum OdfMediaKind
{
    /// <summary>The media type is not an OpenDocument or OpenOffice.org type: the package is not an ODF document.</summary>
    NotOdf,

    /// <summary><c>application/vnd.oasis.opendocument.presentation</c>: an ODP document.</summary>
    Presentation,

    /// <summary><c>application/vnd.oasis.opendocument.presentation-template</c>: an OTP template.</summary>
    PresentationTemplate,

    /// <summary>An OpenDocument type of another document kind (text, spreadsheet, graphics, and so on): ODF, but not a presentation.</summary>
    OtherOdf,

    /// <summary>An OpenOffice.org 1.x type (<c>application/vnd.sun.xml.*</c>), which PowerSharp does not read (FR-ODP-453).</summary>
    LegacyOpenOffice,
}

/// <summary>
/// Tells what an ODF package is from its media type: the content of the <c>mimetype</c> entry or, when that entry is missing or unusable,
/// the media type of the root <c>manifest:file-entry</c> (OASIS ODF 1.4 Part 2 sections 3.3 and 3.4; FR-ODP-001, FR-ODP-002,
/// FR-PKG-405).
/// </summary>
/// <remarks>
/// <para>
/// The checks are lenient about what writers get wrong and strict about what the media type is. Surrounding white space and a byte order
/// mark around the media type are ignored, because producers that write the entry with a trailing newline exist; the comparison with the
/// known types ignores the case of the letters, as media types do. Everything else about the entry (position, compression, extra field) is
/// judged by <see cref="OdfPackage"/>.
/// </para>
/// <para>
/// Nothing here allocates by a size that the document claims: the media type is at most <see cref="MaxMimetypeBytes"/> bytes, and the
/// manifest is read forward by an <see cref="XmlReader"/> that already enforces the XML limits.
/// </para>
/// </remarks>
internal static class OdfFormatDetection
{
    /// <summary>The name of the entry that holds the media type (ODF 1.4 Part 2 section 3.3).</summary>
    public const string MimetypeEntryName = "mimetype";

    /// <summary>The name of the manifest entry (ODF 1.4 Part 2 section 3.4).</summary>
    public const string ManifestEntryName = "META-INF/manifest.xml";

    /// <summary>The media type of an ODP presentation.</summary>
    public const string PresentationMediaType = "application/vnd.oasis.opendocument.presentation";

    /// <summary>The media type of an OTP presentation template.</summary>
    public const string PresentationTemplateMediaType = "application/vnd.oasis.opendocument.presentation-template";

    /// <summary>The XML namespace of the manifest elements and attributes, which every ODF version uses.</summary>
    public const string ManifestNamespace = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";

    /// <summary>The most bytes of the <c>mimetype</c> entry that count: the longest media type is far shorter, so a longer entry is not one.</summary>
    public const int MaxMimetypeBytes = 256;

    private const string OdfMediaTypePrefix = "application/vnd.oasis.opendocument.";
    private const string LegacyMediaTypePrefix = "application/vnd.sun.xml.";
    private const string RootFullPath = "/";

    /// <summary>Tells what a media type is.</summary>
    /// <param name="mediaType">The media type, as returned by <see cref="DecodeMimetype"/> or read from the manifest, or <see langword="null"/>.</param>
    /// <returns>The kind; <see cref="OdfMediaKind.NotOdf"/> for <see langword="null"/>.</returns>
    public static OdfMediaKind Classify(string? mediaType)
    {
        if (string.IsNullOrEmpty(mediaType))
        {
            return OdfMediaKind.NotOdf;
        }

        if (mediaType.Equals(PresentationMediaType, StringComparison.OrdinalIgnoreCase))
        {
            return OdfMediaKind.Presentation;
        }

        if (mediaType.Equals(PresentationTemplateMediaType, StringComparison.OrdinalIgnoreCase))
        {
            return OdfMediaKind.PresentationTemplate;
        }

        if (mediaType.StartsWith(OdfMediaTypePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return OdfMediaKind.OtherOdf;
        }

        return mediaType.StartsWith(LegacyMediaTypePrefix, StringComparison.OrdinalIgnoreCase) ? OdfMediaKind.LegacyOpenOffice : OdfMediaKind.NotOdf;
    }

    /// <summary>Maps the kind of a presentation package to its format.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see cref="DocumentFormat.Odp"/> or <see cref="DocumentFormat.Otp"/>, or <see langword="null"/> for a kind that is not a presentation.</returns>
    public static DocumentFormat? ToFormat(OdfMediaKind kind)
    {
        return kind switch
        {
            OdfMediaKind.Presentation => DocumentFormat.Odp,
            OdfMediaKind.PresentationTemplate => DocumentFormat.Otp,
            _ => null,
        };
    }

    /// <summary>
    /// Decodes the content of a <c>mimetype</c> entry: ASCII text without a line break, which this method accepts with a UTF-8 byte order
    /// mark and white space or NUL bytes around it.
    /// </summary>
    /// <param name="content">The bytes read from the entry, at most <see cref="MaxMimetypeBytes"/> of them count.</param>
    /// <returns>
    /// The media type, or <see langword="null"/> when the content is empty, longer than <see cref="MaxMimetypeBytes"/>, or has a byte that a
    /// media type cannot contain (anything but the printable ASCII characters without a space between its first and last character).
    /// </returns>
    public static string? DecodeMimetype(ReadOnlySpan<byte> content)
    {
        if (content.Length > MaxMimetypeBytes)
        {
            return null;
        }

        ReadOnlySpan<byte> bom = [0xEF, 0xBB, 0xBF];
        if (content.StartsWith(bom))
        {
            content = content[bom.Length..];
        }

        int start = 0;
        int end = content.Length;
        while (start < end && IsPadding(content[start]))
        {
            start++;
        }

        while (end > start && IsPadding(content[end - 1]))
        {
            end--;
        }

        if (start == end)
        {
            return null;
        }

        Span<char> chars = stackalloc char[end - start];
        for (int i = start; i < end; i++)
        {
            byte b = content[i];
            if (b is <= 0x20 or >= 0x7F)
            {
                return null;
            }

            chars[i - start] = (char)b;
        }

        return new string(chars);
    }

    /// <summary>
    /// Finds the media type of the root entry of a manifest: the <c>manifest:file-entry</c> whose <c>manifest:full-path</c> is <c>/</c>
    /// (FR-ODP-002). The reader is read forward until that entry; it is not required to be the first.
    /// </summary>
    /// <param name="reader">A reader over <c>META-INF/manifest.xml</c>, before its first node.</param>
    /// <returns>The value of <c>manifest:media-type</c>, or <see langword="null"/> when there is no root entry or it has no media type.</returns>
    /// <exception cref="XmlException">The manifest is not well-formed XML before the root entry.</exception>
    public static string? ReadManifestRootMediaType(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "file-entry" || reader.NamespaceURI != ManifestNamespace)
            {
                continue;
            }

            // Producers that wrote the attributes without the namespace exist; the prefix-less form is accepted too.
            string? path = reader.GetAttribute("full-path", ManifestNamespace) ?? reader.GetAttribute("full-path");
            if (path == RootFullPath)
            {
                string? mediaType = reader.GetAttribute("media-type", ManifestNamespace) ?? reader.GetAttribute("media-type");
                return string.IsNullOrWhiteSpace(mediaType) ? null : mediaType;
            }
        }

        return null;
    }

    private static bool IsPadding(byte b)
    {
        return b is 0 or 0x20 or 0x09 or 0x0A or 0x0D;
    }
}
