// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// Tells whether the content of a ZIP entry is already compressed, so that <see cref="IncompressibleContentPolicy.Store"/> stores it instead of
/// deflating it (FR-PKG-056; spec 06 section 6.3 step 1). The decision depends only on the content type the caller gives and on the first bytes
/// of the content, never on the entry name, the clock or the host, so equal input gives equal archives (FR-PKG-063).
/// </summary>
/// <remarks>
/// The formats are those of FR-PKG-056: JPEG, PNG, GIF, WebP, MP3, the MP4 family, WMA and WMV (ASF), ZIP-based packages and WOFF and WOFF2. A
/// content type matches on its media type alone (parameters after a semicolon and case are ignored). A signature matches when the leading
/// bytes are those of the format's file header; content shorter than a signature never matches it.
/// </remarks>
internal static class IncompressibleContent
{
    /// <summary>The number of leading bytes that <see cref="HasIncompressibleSignature"/> looks at.</summary>
    public const int SignatureLength = 16;

    private static readonly FrozenSet<string> s_contentTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        // JPEG, PNG, GIF, WebP and the other still-image formats that are compressed by design.
        "image/jpeg",
        "image/jpg",
        "image/pjpeg",
        "image/png",
        "image/apng",
        "image/gif",
        "image/webp",
        "image/avif",
        "image/heic",
        "image/heif",
        "image/vnd.ms-photo",

        // MP3, the MP4 family (MP4, M4A, M4V, QuickTime, 3GPP), WMA and WMV (ASF).
        "audio/mpeg",
        "audio/mp3",
        "audio/mpeg3",
        "audio/x-mpeg-3",
        "audio/mp4",
        "audio/m4a",
        "audio/x-m4a",
        "audio/aac",
        "audio/3gpp",
        "audio/3gpp2",
        "audio/x-ms-wma",
        "video/mp4",
        "video/x-m4v",
        "video/quicktime",
        "video/3gpp",
        "video/3gpp2",
        "video/x-ms-wmv",
        "video/x-ms-asf",
        "application/vnd.ms-asf",

        // WOFF and WOFF2.
        "font/woff",
        "font/woff2",
        "application/font-woff",
        "application/font-woff2",
        "application/x-font-woff",

        // ZIP and the ZIP-based packages that the formats of this library use or embed.
        "application/zip",
        "application/x-zip",
        "application/x-zip-compressed",
        "application/epub+zip",
        "application/java-archive",
        "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        "application/vnd.openxmlformats-officedocument.presentationml.slideshow",
        "application/vnd.openxmlformats-officedocument.presentationml.template",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.template",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.template",
        "application/vnd.ms-powerpoint.presentation.macroenabled.12",
        "application/vnd.ms-powerpoint.slideshow.macroenabled.12",
        "application/vnd.ms-powerpoint.template.macroenabled.12",
    }.ToFrozenSet(StringComparer.Ordinal);

    // The eight bytes that start every PNG file.
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    // The first 16 bytes of an ASF file (WMA, WMV): the ASF Header Object GUID 75B22630-668E-11CF-A6D9-00AA0062CE6C in its file byte order.
    private static ReadOnlySpan<byte> AsfHeader => [0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C];

    /// <summary>Gets a value indicating whether a content type names an already-compressed format.</summary>
    /// <param name="contentType">The content type of the entry (<c>type/subtype</c>, with optional parameters), or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for a type in the list of FR-PKG-056 and its close relatives; <see langword="false"/> for <see langword="null"/>, an empty or unknown type.</returns>
    public static bool IsIncompressibleContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            return false;
        }

        ReadOnlySpan<char> mediaType = contentType.AsSpan();
        int parameters = mediaType.IndexOf(';');
        if (parameters >= 0)
        {
            mediaType = mediaType[..parameters];
        }

        mediaType = mediaType.Trim();
        if (mediaType.IsEmpty || mediaType.Length > 160)
        {
            return false;
        }

        Span<char> lower = stackalloc char[mediaType.Length];
        for (int i = 0; i < mediaType.Length; i++)
        {
            char c = mediaType[i];
            lower[i] = c is >= 'A' and <= 'Z' ? (char)(c + ('a' - 'A')) : c;
        }

        string text = new(lower);
        if (s_contentTypes.Contains(text))
        {
            return true;
        }

        // The ODF packages (text, presentation, spreadsheet, graphics and their templates), but not the flat XML forms.
        return text.StartsWith("application/vnd.oasis.opendocument.", StringComparison.Ordinal)
            && !text.EndsWith("xml", StringComparison.Ordinal);
    }

    /// <summary>Gets a value indicating whether the first bytes of some content are the file header of an already-compressed format.</summary>
    /// <param name="head">The first bytes of the content, as many as are known (<see cref="SignatureLength"/> are enough).</param>
    /// <returns>
    /// <see langword="true"/> for the signatures of JPEG, PNG, GIF, WebP, MP3 (an ID3 tag or an MPEG audio layer III frame header), the MP4
    /// family (<c>ftyp</c> box), ASF (WMA, WMV), ZIP (a local file header) and WOFF and WOFF2.
    /// </returns>
    public static bool HasIncompressibleSignature(ReadOnlySpan<byte> head)
    {
        if (head.Length < 3)
        {
            return false;
        }

        // JPEG: SOI marker followed by the first marker.
        if (head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF)
        {
            return true;
        }

        // MP3: an ID3v2 tag, or the header of an MPEG audio layer III frame (sync, version not reserved, layer III, bitrate and rate valid).
        if (head[0] == (byte)'I' && head[1] == (byte)'D' && head[2] == (byte)'3')
        {
            return true;
        }

        if (head[0] == 0xFF && (head[1] & 0xE0) == 0xE0 && ((head[1] >> 3) & 3) != 1 && ((head[1] >> 1) & 3) == 1)
        {
            return head.Length >= 4 && (head[2] >> 4) != 0xF && ((head[2] >> 2) & 3) != 3;
        }

        if (head.Length < 4)
        {
            return false;
        }

        // GIF87a / GIF89a.
        if (head.StartsWith("GIF8"u8) && head.Length >= 6 && (head[4] == (byte)'7' || head[4] == (byte)'9') && head[5] == (byte)'a')
        {
            return true;
        }

        // ZIP local file header, WOFF and WOFF2.
        if (head.StartsWith("PK\u0003\u0004"u8) || head.StartsWith("wOFF"u8) || head.StartsWith("wOF2"u8))
        {
            return true;
        }

        // PNG.
        if (head.StartsWith(PngSignature))
        {
            return true;
        }

        // WebP: a RIFF container of form type WEBP.
        if (head.Length >= 12 && head.StartsWith("RIFF"u8) && head.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return true;
        }

        // The MP4 family: the first box is "ftyp", whose type sits after the 4-byte size.
        if (head.Length >= 8 && head.Slice(4, 4).SequenceEqual("ftyp"u8))
        {
            return true;
        }

        return head.Length >= SignatureLength && head[..SignatureLength].SequenceEqual(AsfHeader);
    }

    /// <summary>
    /// Decides whether an entry is stored (FR-PKG-056): by its explicit <see cref="EntryCompression"/>, else by the policy, the content type and,
    /// when the type does not decide it, the signature.
    /// </summary>
    /// <param name="compression">The entry's compression request.</param>
    /// <param name="policy">The archive's policy.</param>
    /// <param name="contentType">The content type given for the entry, or <see langword="null"/>.</param>
    /// <returns>
    /// <see cref="StoreDecision.Store"/> or <see cref="StoreDecision.Deflate"/> when the decision is final, <see cref="StoreDecision.Sniff"/> when
    /// the first bytes of the content decide it.
    /// </returns>
    public static StoreDecision Decide(EntryCompression compression, IncompressibleContentPolicy policy, string? contentType)
    {
        if (compression == EntryCompression.Store)
        {
            return StoreDecision.Store;
        }

        if (compression == EntryCompression.Compress || policy != IncompressibleContentPolicy.Store)
        {
            return StoreDecision.Deflate;
        }

        return IsIncompressibleContentType(contentType) ? StoreDecision.Store : StoreDecision.Sniff;
    }
}

/// <summary>How far the writer has decided whether an entry is stored (<see cref="IncompressibleContent.Decide"/>).</summary>
internal enum StoreDecision
{
    /// <summary>The entry is deflated, at the archive's level.</summary>
    Deflate,

    /// <summary>The entry is stored.</summary>
    Store,

    /// <summary>The first bytes of the content decide: stored for the signature of an already-compressed format, else deflated.</summary>
    Sniff,
}
