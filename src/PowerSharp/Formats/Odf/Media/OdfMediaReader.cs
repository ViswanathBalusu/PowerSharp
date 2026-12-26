// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Media;

/// <summary>
/// Reads <c>draw:plugin</c> as an audio or video frame with its playback (FR-ODP-254, T23.10.03) and finds the audio files that animations and transitions name.
/// The bytes are stored, never played; media outside the document is a link that nothing follows.
/// </summary>
internal static class OdfMediaReader
{
    // Below this change the sound cannot be heard, and the volume of the model is zero.
    private const double SilentDecibel = -96;
    private const double DecibelPerTen = 20;

    // The media type under which the OpenOffice.org lineage writes every medium that its player shows.
    private const string AnyMedia = "application/vnd.sun.star.media";

    /// <summary>Reads a plug-in.</summary>
    /// <param name="reader">The reader, on the start tag. When the method makes a frame, it ends on the node after the element, else it stays.</param>
    /// <param name="page">The page.</param>
    /// <returns>The frame, or <see langword="null"/> when the element is no medium or its file is missing (PS2306).</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static MediaFrame? Read(XmlReader reader, OdfPageContext page)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        OdfPartContext part = page.Part;
        OdfReadContext document = part.Document;
        string? href = OdfNamespaces.GetAttribute(reader, OdfNamespace.Xlink, "href")?.Trim();
        if (string.IsNullOrEmpty(href) || document.Content is not { } content)
        {
            return null;
        }

        DiagnosticLocation? location = part.Locate(reader);
        string? declared = OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "mime-type")?.Trim();
        MediaSource source;
        MediaKind kind;
        if (content.TryGetFile(href, out BlobId id, out string path))
        {
            string? extension = ExtensionOf(path);
            (string ContentType, string? Extension)? description = MediaSniffer.Describe(content.ReadPrefix(id, MediaSniffer.PrefixLength), KnownType(declared), extension);
            if (description is not { } described || KindOf(described.ContentType) is not { } known)
            {
                return null;
            }

            // The type on the element decides between sound and picture for a container that may hold both.
            kind = KindOf(declared) ?? known;
            source = new EmbeddedMedia(document.Presentation.Media.RegisterLoaded(id, described.ContentType, described.Extension));
        }
        else if (OdfDocumentContent.GetExternalTarget(content, href) is { } target)
        {
            if ((KindOf(declared) ?? KindOfExtension(ExtensionOf(href))) is not { } known)
            {
                return null;
            }

            kind = known;
            source = new LinkedMedia(target);
        }
        else
        {
            part.Scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "odf.media:" + href);
            return null;
        }

        MediaFrame frame = kind == MediaKind.Video ? new VideoFrame(source) : new AudioFrame(source);
        frame.Locks = new PictureLocks(NoChangeAspect: true);
        ReadParameters(reader, frame, page, location);
        return frame;
    }

    /// <summary>Finds the audio file that a sound of an animation or a transition names, and puts it into the blob store and the media of the presentation.</summary>
    /// <param name="document">The context of the document.</param>
    /// <param name="href">The value of <c>xlink:href</c>.</param>
    /// <returns>The media, or <see langword="null"/> when the document has no such file or it is no sound.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static MediaAsset? FindAudio(OdfReadContext document, string href)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(href);
        return document.Content is { } content
            && content.TryGetFile(href, out BlobId id, out string path)
            && MediaSniffer.Describe(content.ReadPrefix(id, MediaSniffer.PrefixLength), null, ExtensionOf(path)) is { } described
            && KindOf(described.ContentType) == MediaKind.Audio
            ? document.Presentation.Media.RegisterLoaded(id, described.ContentType, described.Extension)
            : null;
    }

    /// <summary>Turns a volume change into the volume of the model: 0 dB is the full volume, and every 20 dB less a tenth.</summary>
    /// <param name="decibel">The change in decibels.</param>
    /// <returns>The level, from 0 to 1.</returns>
    public static Ratio ToLevel(double decibel)
    {
        return double.IsNaN(decibel) || decibel >= 0 ? Ratio.One
            : decibel <= SilentDecibel ? Ratio.Zero
            : new Ratio((int)Math.Round(Ratio.UnitsPerWhole * DeterministicMath.Pow(10, decibel / DecibelPerTen), MidpointRounding.AwayFromZero));
    }

    private static void ReadParameters(XmlReader reader, MediaFrame frame, OdfPageContext page, DiagnosticLocation? location)
    {
        OdfPartContext part = page.Part;
        bool loop = false;
        bool mute = false;
        Ratio level = Ratio.One;
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (!OdfNamespaces.IsElement(child, OdfNamespace.Draw, "param"))
            {
                part.Capture.CaptureElement(child, frame, PreservedAnchor.PartLevel);
                return;
            }

            string? value = OdfNamespaces.GetAttribute(child, OdfNamespace.Draw, "value")?.Trim();
            switch (OdfNamespaces.GetAttribute(child, OdfNamespace.Draw, "name"))
            {
                case "Loop":
                    loop = ReadFlag(value);
                    break;
                case "Mute":
                    mute = ReadFlag(value);
                    break;
                case "VolumeDB":
                    if (OdfNumber.TryReadDouble(value, part.Scope, "VolumeDB", location, out double decibel))
                    {
                        level = ToLevel(decibel);
                    }

                    break;
                default:
                    // Zoom and whatever else a player knows.
                    part.Capture.CaptureElement(child, frame, PreservedAnchor.PartLevel);
                    return;
            }

            child.Skip();
        });

        MediaPlayback playback = MediaPlayback.Default with { Loop = loop, Volume = new MediaVolume(level, mute) };
        part.Document.Playbacks.Add((frame, playback));
    }

    private static bool ReadFlag(string? value)
    {
        return value is "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }

    private static string? KnownType(string? declared)
    {
        return KindOf(declared) is null ? null : declared;
    }

    private static MediaKind? KindOf(string? contentType)
    {
        return contentType is null || string.Equals(contentType, AnyMedia, StringComparison.OrdinalIgnoreCase) ? null
            : contentType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) ? MediaKind.Audio
            : contentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase) ? MediaKind.Video
            : null;
    }

    private static MediaKind? KindOfExtension(string? extension)
    {
        return extension?.ToUpperInvariant() switch
        {
            "MP4" or "M4V" or "MOV" or "QT" or "3GP" or "AVI" or "WMV" or "ASF" or "MPEG" or "MPG" or "MPE" or "OGV" or "WEBM" or "MKV" => MediaKind.Video,
            "MP3" or "MP2" or "MPGA" or "WAV" or "WMA" or "M4A" or "M4B" or "OGG" or "OGA" or "OPUS" or "FLAC" or "AIFF" or "AIF" or "AIFC" or "MID" or "MIDI" => MediaKind.Audio,
            _ => null,
        };
    }

    private static string? ExtensionOf(string path)
    {
        string extension = Path.GetExtension(path);
        return extension.Length > 1 ? extension[1..] : null;
    }
}
