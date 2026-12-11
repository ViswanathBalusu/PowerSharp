// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Packaging.Detection;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// What the media sniffer says about the content type of a part: the type that a part without one gets, and whether the type that a part
/// declares contradicts its signature (spec 06 sections 4.18 and 6.5; FR-PKG-132, FR-PKG-422; PS0623, PS0681).
/// </summary>
/// <remarks>
/// <para>
/// <b>Inference.</b> The order of spec 06 section 6.5 is "the media sniffer, then the extension table, then <c>application/octet-stream</c>".
/// <see cref="Infer"/> reads it as follows, so that the sniffer decides whenever its answer says more than the extension does. A signature wins
/// over the extension when it names a specific media type with at least <see cref="DetectionConfidence.High"/> confidence, whatever the
/// extension is (an image named <c>.bin</c>, a JPEG named <c>.png</c>). A signature loses to the table, because the extension is then the
/// better evidence, when it is weak (<see cref="DetectionConfidence.Low"/>) or when it names only a container family: ZIP (an embedded
/// <c>xlsx</c> or <c>docx</c> package), compound file (an embedded <c>bin</c> object), ASF (<c>wma</c> against <c>wmv</c>) and the font
/// formats (<c>fntdata</c> holds fonts whose declared type is the conventional one of the extension, not a generic <c>font/*</c>). Without an
/// entry in the table for the extension any signature wins, container families and weak ones included, because something is better than
/// <c>application/octet-stream</c>.
/// </para>
/// <para>
/// <b>Contradiction.</b> A declared content type is checked only when it names a media family that the sniffer can tell (an image, audio, video,
/// font, glTF, PDF, RTF, Ogg, FLAC, ZIP or compound-file type; aliases such as <c>image/jpg</c> or <c>audio/x-wav</c> count as their family) and
/// the signature is a match of at least <see cref="DetectionConfidence.High"/> in another family. Anything else is never a contradiction: XML
/// and other text types, the Office document types (which are ZIP or compound files that the type does not claim to be), the obfuscated
/// <c>application/x-fontdata</c>, <c>application/octet-stream</c>, a type the table does not know, and a part whose bytes the sniffer does not
/// know. The check never changes the declared type; readers still parse a part by their own validation (FR-PKG-422).
/// </para>
/// </remarks>
internal static class ContentTypeSniffing
{
    // Alias (a media type that producers write) to family (the media type of the sniffer). Lookups ignore the case of ASCII letters.
    private static readonly FrozenDictionary<string, string> s_families = BuildFamilies();

    /// <summary>
    /// Infers the content type of a part that has none (FR-PKG-132, spec 06 section 6.5): first by the media sniffer, then by the extension
    /// table, else <see cref="ConventionalContentTypes.Fallback"/>.
    /// </summary>
    /// <param name="extension">The extension of the part in lowercase ASCII without the dot, or the empty string.</param>
    /// <param name="header">The first bytes of the part (at most <see cref="MediaSniffer.MaxBytes"/> are looked at); empty when the part cannot be read.</param>
    /// <returns>The content type.</returns>
    public static string Infer(string extension, ReadOnlySpan<byte> header)
    {
        SniffResult sniffed = MediaSniffer.Sniff(header);
        bool byTable = ConventionalContentTypes.TryGet(extension, out string? conventional);
        if (sniffed.IsMatch)
        {
            bool specific = sniffed.Confidence >= DetectionConfidence.High && !IsContainerFamily(sniffed.MediaType);
            if (!byTable || specific)
            {
                return sniffed.MediaType;
            }
        }

        return byTable ? conventional! : ConventionalContentTypes.Fallback;
    }

    /// <summary>
    /// Tells whether a declared content type is one that <see cref="Contradicts"/> can judge, so that a caller reads the first bytes of the part
    /// only when it matters.
    /// </summary>
    /// <param name="declaredContentType">The declared content type, as read.</param>
    /// <returns><see langword="true"/> when the type is in a media family that the sniffer tells.</returns>
    public static bool IsChecked(string declaredContentType)
    {
        ArgumentNullException.ThrowIfNull(declaredContentType);
        return TryGetFamily(declaredContentType, out _);
    }

    /// <summary>Tells whether the signature of a part contradicts the content type that the part declares (FR-PKG-422).</summary>
    /// <param name="declaredContentType">The declared content type, as read; it is not changed.</param>
    /// <param name="header">The first bytes of the part (at most <see cref="MediaSniffer.MaxBytes"/> are looked at).</param>
    /// <param name="sniffedMediaType">The media type of the signature when the call returns <see langword="true"/>; else <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the declared type is in a family that the sniffer tells and the signature is a match of at least <see cref="DetectionConfidence.High"/> in another family.</returns>
    public static bool Contradicts(string declaredContentType, ReadOnlySpan<byte> header, [NotNullWhen(true)] out string? sniffedMediaType)
    {
        ArgumentNullException.ThrowIfNull(declaredContentType);
        sniffedMediaType = null;
        if (!TryGetFamily(declaredContentType, out string? declared))
        {
            return false;
        }

        SniffResult sniffed = MediaSniffer.Sniff(header);
        if (!sniffed.IsMatch || sniffed.Confidence < DetectionConfidence.High)
        {
            return false;
        }

        // A signature whose type the table does not list is its own family.
        string family = TryGetFamily(sniffed.MediaType, out string? known) ? known : sniffed.MediaType;
        if (string.Equals(declared, family, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        sniffedMediaType = sniffed.MediaType;
        return true;
    }

    // The family of a content type: its media type (the text before the first semicolon, without spaces and tabs around it) in the table.
    private static bool TryGetFamily(ReadOnlySpan<char> contentType, [NotNullWhen(true)] out string? family)
    {
        int semicolon = contentType.IndexOf(';');
        ReadOnlySpan<char> media = (semicolon < 0 ? contentType : contentType[..semicolon]).Trim(" \t");
        return s_families.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(media, out family);
    }

    private static bool IsContainerFamily(string mediaType)
    {
        return mediaType is MediaSignatures.Zip or MediaSignatures.Cfb or MediaSignatures.Asf
            or MediaSignatures.Eot or MediaSignatures.Ttf or MediaSignatures.Otf or MediaSignatures.FontCollection
            or MediaSignatures.Woff or MediaSignatures.Woff2;
    }

    private static FrozenDictionary<string, string> BuildFamilies()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void Family(string family, params string[] aliases)
        {
            map[family] = family;
            foreach (string alias in aliases)
            {
                map[alias] = family;
            }
        }

        // Images (the media types of the sniffer are the ones of ImageSniffer).
        Family("image/png", "image/x-png");
        Family("image/jpeg", "image/jpg", "image/pjpeg");
        Family("image/gif");
        Family("image/bmp", "image/x-bmp", "image/x-ms-bmp", "image/x-windows-bmp");
        Family("image/tiff", "image/tif", "image/x-tiff");
        Family("image/x-icon", "image/vnd.microsoft.icon", "image/ico", "image/icon");
        Family("image/x-emf", "image/emf");
        Family("image/x-wmf", "image/wmf");
        Family("image/svg+xml");
        Family("image/webp");
        Family("image/avif");
        Family("image/heic", "image/heif", "image/heic-sequence", "image/heif-sequence");
        Family("image/jxl");
        Family("image/vnd.ms-photo", "image/jxr");
        Family("image/pict", "image/x-pict");

        // Documents and containers.
        Family(MediaSignatures.Pdf, "application/x-pdf");
        Family(MediaSignatures.Rtf, "text/rtf");
        Family(MediaSignatures.Zip, "application/x-zip-compressed");
        Family(MediaSignatures.Cfb);

        // Fonts: TrueType, OpenType and collections are all sfnt.
        Family(
            MediaSignatures.Ttf,
            MediaSignatures.Otf,
            MediaSignatures.FontCollection,
            "font/sfnt",
            "font/ttc",
            "application/x-font-ttf",
            "application/x-font-otf",
            "application/x-font-opentype",
            "application/x-truetype-font",
            "application/font-sfnt",
            "application/vnd.ms-opentype");
        Family(MediaSignatures.Woff, "application/font-woff", "application/x-font-woff");
        Family(MediaSignatures.Woff2, "application/font-woff2");
        Family(MediaSignatures.Eot);

        // Audio and video. The MP4 family is one family: the brand of the file does not say whether a player calls it audio or video.
        Family(MediaSignatures.Mp3, "audio/mp3", "audio/mpeg3", "audio/x-mpeg", "audio/x-mp3", "audio/x-mpeg-3");
        Family(
            MediaSignatures.Mp4,
            MediaSignatures.Mp4Audio,
            MediaSignatures.M4V,
            MediaSignatures.QuickTime,
            "audio/x-m4a",
            "audio/m4a",
            "video/m4v",
            "video/3gpp",
            "video/3gpp2",
            "audio/3gpp");
        Family(MediaSignatures.Wav, "audio/x-wav", "audio/wave", "audio/vnd.wave");
        Family(MediaSignatures.Avi, "video/avi", "video/msvideo");
        Family(MediaSignatures.Asf, "video/x-ms-wmv", "audio/x-ms-wma", "video/x-ms-wm");
        Family(MediaSignatures.Midi, "audio/mid", "audio/x-midi", "audio/x-mid", "audio/sp-midi");
        Family(MediaSignatures.Ogg, "audio/ogg", "video/ogg");
        Family(MediaSignatures.Flac, "audio/x-flac");
        Family(MediaSignatures.GltfBinary);

        return map.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
