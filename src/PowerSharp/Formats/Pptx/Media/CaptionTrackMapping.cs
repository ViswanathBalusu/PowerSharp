// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Media;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Pptx.Media;

/// <summary>A caption track as it was read, to see whether the model changed it.</summary>
internal readonly record struct CaptionSnapshot(Guid Id, string Label, string? Language, BlobId Data);

/// <summary>
/// The caption tracks of a video in PPTX (SR-MED-013), after [MS-PPTX]: <c>p173:tracksInfo</c> ("TracksInfo Extensions", <c>CT_TracksInfo</c>, <c>CT_TrackList</c> and <c>CT_Track</c>) in the extension
/// list of <c>p14:media</c>, and the "Track Part", a <c>text/vtt</c> part of the slide. A track that is linked, has no identifier or has no part stays in the markup as it is and is not modeled.
/// </summary>
internal static class CaptionTrackMapping
{
    internal const string Namespace = "http://schemas.microsoft.com/office/powerpoint/2017/3/main";

    internal const string ExtensionUri = "{3AFAAA56-56D3-431D-BCD4-E75A35582382}";

    internal const string RelationshipType = "http://schemas.microsoft.com/office/2017/04/relationships/track";

    internal const string ContentType = "text/vtt";

    private const string P14 = Office2010MediaReader.P14;
    private const string P = PptxNames.PresentationMl;
    private const string R = PptxNames.Relationships;

    internal static IReadOnlyList<CaptionSnapshot> Snapshot(VideoFrame video)
    {
        return [.. video.Captions.Select(static track => new CaptionSnapshot(track.Id, track.Label, track.Language, track.Data))];
    }

    /// <summary>Adds the tracks of a media extension to a video.</summary>
    /// <param name="extension">The <c>p:ext</c> that holds <c>p14:media</c>.</param>
    /// <param name="video">The video.</param>
    /// <param name="open">The bytes of the track part of a relationship: <see langword="null"/> when there is none, empty when it is over the limit.</param>
    /// <param name="reportInvalid">Reports <c>PS1503</c>.</param>
    internal static void Read(XElement extension, VideoFrame video, Func<string, byte[]?> open, Action reportInvalid)
    {
        XElement? list = FindTracks(extension.Element(XName.Get("media", P14)))?.Element(XName.Get("tracksInfo", Namespace))?.Element(XName.Get("trackLst", Namespace));
        foreach (XElement element in list?.Elements(XName.Get("track", Namespace)) ?? [])
        {
            if (element.Attribute(XName.Get("link", R)) is not null
                || element.Attribute(XName.Get("embed", R))?.Value is not { Length: > 0 } id
                || !Guid.TryParse(element.Attribute("id")?.Value, out Guid trackId)
                || video.Captions.Any(track => track.Id == trackId))
            {
                continue;
            }

            byte[]? content = open(id);
            if (content is null or { Length: 0 })
            {
                reportInvalid();
                continue;
            }

            // FR-MED-063: a file that is not valid WebVTT is kept byte for byte.
            CaptionTrack added = video.Captions.AddContent(element.Attribute("label")?.Value ?? string.Empty, element.Attribute("lang")?.Value, content, trackId);
            if (!added.Parse().IsValid)
            {
                reportInvalid();
            }
        }
    }

    /// <summary>Makes the tracks of <c>p14:media</c> those of the video.</summary>
    /// <param name="media">The <c>p14:media</c> element.</param>
    /// <param name="video">The video.</param>
    /// <param name="read">The tracks that were read.</param>
    /// <param name="addPart">Gives the relationship of the part of a new track.</param>
    internal static void Write(XElement media, VideoFrame video, IReadOnlyList<CaptionSnapshot> read, Func<CaptionTrack, string> addPart)
    {
        XElement? extension = FindTracks(media);
        XElement? info = extension?.Element(XName.Get("tracksInfo", Namespace));
        XElement? list = info?.Element(XName.Get("trackLst", Namespace));
        if (video.Captions.Count == 0 && read.Count == 0)
        {
            return;
        }

        var modeled = new HashSet<Guid>(read.Select(static track => track.Id));
        modeled.UnionWith(video.Captions.Select(static track => track.Id));
        var before = new Dictionary<Guid, XElement>();
        foreach (XElement element in list?.Elements(XName.Get("track", Namespace)).ToArray() ?? [])
        {
            if (element.Attribute(XName.Get("link", R)) is null && Guid.TryParse(element.Attribute("id")?.Value, out Guid id) && modeled.Contains(id) && before.TryAdd(id, element))
            {
                element.Remove();
            }
        }

        if (video.Captions.Count > 0 && list is null)
        {
            if (extension is null)
            {
                XElement extensions = media.Element(XName.Get("extLst", P14)) ?? Add(media, new XElement(XName.Get("extLst", P14)));
                extension = Add(extensions, new XElement(XName.Get("ext", P), new XAttribute("uri", ExtensionUri)));
            }

            info ??= Add(extension, new XElement(XName.Get("tracksInfo", Namespace), new XAttribute(XNamespace.Xmlns + "p173", Namespace), new XAttribute("displayLoc", "media")));
            list = Add(info, new XElement(XName.Get("trackLst", Namespace)));
        }

        foreach (CaptionTrack track in video.Captions)
        {
            if (!before.TryGetValue(track.Id, out XElement? element))
            {
                element = new XElement(
                    XName.Get("track", Namespace),
                    new XAttribute("id", track.Id.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant()),
                    new XAttribute("label", track.Label),
                    new XAttribute(XName.Get("embed", R), addPart(track)));
            }

            element.SetAttributeValue("label", track.Label);
            element.SetAttributeValue("lang", track.Language);
            list!.Add(element);
        }

        if (list is { HasElements: false })
        {
            XElement? extensions = extension!.Parent;
            extension.Remove();
            if (extensions is { HasElements: false })
            {
                extensions.Remove();
            }
        }
    }

    private static XElement? FindTracks(XElement? media)
    {
        return media?.Element(XName.Get("extLst", P14))?.Elements(XName.Get("ext", P))
            .FirstOrDefault(static element => string.Equals(element.Attribute("uri")?.Value, ExtensionUri, StringComparison.OrdinalIgnoreCase));
    }

    private static XElement Add(XElement parent, XElement child)
    {
        parent.Add(child);
        return child;
    }
}
