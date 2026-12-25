// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Media;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Media;

/// <summary>
/// Writes the media elements of audio and video frames: the legacy element and <c>p14:media</c>, both with a relationship to the one part of the asset or to the link (spec 15 section 5.1, SR-MED-010 to
/// SR-MED-012, FR-MED-006, FR-MED-028, FR-MED-031, T15.02.03).
/// </summary>
/// <remarks>
/// A frame that has the source and the times that it was read with is written as it was read. Any other one gets new content of <c>p:nvPr</c> before the part is planned: what the file had is changed as
/// little as possible, so attributes that nobody knows and the captions in the extension list of <c>p14:media</c> stay. The identifiers in it are those of the part that is written.
/// </remarks>
internal sealed class MediaWriter
{
    /// <summary>The relationship type of <c>a:videoFile</c>.</summary>
    internal const string VideoRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/video";

    /// <summary>The relationship type of <c>a:audioFile</c> and <c>a:wavAudioFile</c>.</summary>
    internal const string AudioRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/audio";

    /// <summary>The relationship type of <c>p14:media</c>.</summary>
    internal const string MediaRelationshipType = "http://schemas.microsoft.com/office/2007/relationships/media";

    private const string A = PptxNames.DrawingMl;
    private const string P = PptxNames.PresentationMl;
    private const string R = PptxNames.Relationships;
    private const string P14 = Office2010MediaReader.P14;

    private static readonly string[] s_order = ["trim", "fade", "bmkLst", "extLst"];

    private readonly IBlipWriteHost _part;
    private readonly ClonedParts? _parts;
    private readonly Dictionary<Shape, List<PreservedPayload>> _written = new(ReferenceEqualityComparer.Instance);

    /// <summary>Initializes the writer of one page.</summary>
    /// <param name="part">The relationships of the page.</param>
    /// <param name="parts">The parts of the save, or <see langword="null"/> when the markup is only compared; the media is then named by its hash.</param>
    public MediaWriter(IBlipWriteHost part, ClonedParts? parts)
    {
        ArgumentNullException.ThrowIfNull(part);
        _part = part;
        _parts = parts;
    }

    /// <summary>Gets or sets what reports content that cannot be written, or <see langword="null"/> to report nothing.</summary>
    public DiagnosticsReporter? Diagnostics { get; set; }

    /// <summary>Gets or sets the name of the page, for diagnostics.</summary>
    public string? PartName { get; set; }

    /// <summary>Registers the writer.</summary>
    /// <param name="seams">The seams of the shape-tree writer.</param>
    public void Register(ShapeTreeWriteSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        seams.ApplicationPayloads = shape => _written.GetValueOrDefault(shape);
    }

    /// <summary>Plans the new content of the frames of a tree.</summary>
    /// <param name="emitter">The emitter of the part.</param>
    /// <param name="tree">The tree.</param>
    public void Plan(PreservedXmlEmitter emitter, ShapeTree tree)
    {
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(tree);
        foreach (Shape shape in tree.Descendants())
        {
            foreach (PreservedPayload payload in _written.GetValueOrDefault(shape) ?? [])
            {
                _ = emitter.Plan(payload);
            }
        }
    }

    /// <summary>Makes the content of <c>p:nvPr</c> of a frame that is new or was changed; the content of another one is written as it was read.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="read">What was read for the frame, or <see langword="null"/> for a new one.</param>
    /// <param name="kept">The content of <c>p:nvPr</c> that was read, as the frame has it now.</param>
    /// <param name="map">Gives the relationship on this page for one of the page that the frame was read from, or <see langword="null"/> when they are the same.</param>
    public void Prepare(MediaFrame frame, MediaRead? read, IReadOnlyList<PreservedPayload> kept, Func<string, string?>? map)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(kept);

        // A frame that another reader made, such as the one of a PPT file, has no markup yet. Nothing names media that is missing.
        bool isNewSource = frame.IsSourceReplaced || (read is null && frame.Source is not MissingMedia);
        if (!isNewSource && read is not null && frame.Trim == read.Trim && frame.Fade == read.Fade && frame.Bookmarks.SequenceEqual(read.Bookmarks) && HasSameCaptions(frame, read))
        {
            return;
        }

        var payloads = new List<PreservedPayload>(kept);
        int legacy = payloads.FindIndex(MediaElementReader.IsLegacyElement);
        int office = payloads.FindIndex(Office2010MediaReader.IsMediaExtension);
        bool hasTimes = frame.Trim != default || frame.Fade != default || frame.Bookmarks.Count > 0;
        bool isLost = false;
        bool hasCaptions = frame is VideoFrame { Captions.Count: > 0 };

        // PowerPoint does not open a file with p14:media next to a:wavAudioFile, so a sound with times or captions is an a:audioFile, which has no name.
        bool isWave = frame.Source is EmbeddedWave && !hasTimes && !(office >= 0 && FindMedia(GraphicDataXml.Load(payloads[office], map))?.Element(XName.Get("extLst", P14)) is not null);

        // A frame that was read from another format has no element yet.
        bool isWithoutElement = legacy < 0 && office < 0 && frame.Source is not MissingMedia;
        bool isNewElement = isNewSource || isWithoutElement || (frame.Source is EmbeddedWave && !isWave && legacy >= 0 && payloads[legacy].LocalName == "wavAudioFile");
        if (isNewElement)
        {
            PreservedPayload? before = legacy < 0 ? null : payloads[legacy];
            XElement element = CreateLegacy(frame, isWave, before is null ? null : GraphicDataXml.Load(before, map), out isLost);
            PreservedAnchor anchor = before?.Anchor ?? PreservedAnchor.BeforeChild(frame.Placeholder is null ? 0 : 1);
            PreservedPayload changed = before?.LocalName == element.Name.LocalName
                ? before.WithText(Format(element), [])
                : PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, anchor, A, element.Name.LocalName, Format(element), "a");
            if (before is null)
            {
                payloads.Insert(0, changed);
                office += office < 0 ? 0 : 1;
            }
            else
            {
                payloads[legacy] = changed;
            }
        }

        if (frame.Source is CdAudio or MissingMedia && (isNewSource || office < 0))
        {
            // p14:media names media, which these have not; its times and captions have no other place.
            isLost |= hasTimes || hasCaptions || (office >= 0 && FindMedia(GraphicDataXml.Load(payloads[office], map)) is { HasElements: true });
            if (office >= 0)
            {
                payloads.RemoveAt(office);
            }
        }
        else if (isWave)
        {
            if (office >= 0)
            {
                payloads.RemoveAt(office);
            }
        }
        else if (office >= 0)
        {
            XElement extension = GraphicDataXml.Load(payloads[office], map);
            XElement? media = FindMedia(extension);
            if (media is null)
            {
                media = new XElement(XName.Get("media", P14));
                extension.Add(media);
            }

            if (isNewElement || ((media.Attribute(XName.Get("embed", R)) ?? media.Attribute(XName.Get("link", R))) is null && frame.Source is not (CdAudio or MissingMedia)))
            {
                SetTarget(media, frame);
            }

            PatchTimes(media, frame);
            PatchCaptions(media, frame, read);
            payloads[office] = payloads[office].WithText(Format(extension), []);
        }
        else
        {
            var media = new XElement(XName.Get("media", P14), new XAttribute(XNamespace.Xmlns + "p14", P14));
            SetTarget(media, frame);
            PatchTimes(media, frame);
            PatchCaptions(media, frame, read);
            var extension = new XElement(
                XName.Get("ext", P),
                new XAttribute(XNamespace.Xmlns + "p", P),
                new XAttribute(XNamespace.Xmlns + "r", R),
                new XAttribute("uri", PicReader.MediaExtensionUri),
                media);
            payloads.Add(PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Extension, PreservedAnchor.ExtensionList, P, "ext", Format(extension), "p", extensionUri: PicReader.MediaExtensionUri));
        }

        if (isLost)
        {
            Diagnostics?.Report(
                DiagnosticDescriptors.ContentNotConvertible,
                new DiagnosticLocation(PartName: PartName),
                [new("kind", "MediaProperties"), new("name", frame.Source?.GetType().Name ?? nameof(MissingMedia))],
                deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"media:{PartName}:{frame.Id}"));
        }

        _written[frame] = payloads;
    }

    private static bool HasSameCaptions(MediaFrame frame, MediaRead read)
    {
        return frame is not VideoFrame video || CaptionTrackMapping.Snapshot(video).SequenceEqual(read.Captions);
    }

    private void PatchCaptions(XElement media, MediaFrame frame, MediaRead? read)
    {
        if (frame is VideoFrame video)
        {
            CaptionTrackMapping.Write(media, video, read?.Captions ?? [], AddTrackRelationship);
        }
    }

    private string AddTrackRelationship(CaptionTrack track)
    {
        ReadOnlyMemory<byte> content = track.Content;
        if (_parts is null)
        {
            // Nothing is written: the name only has to be the same for the same track.
            return _part.CarryRelationship(new Relationship(string.Empty, CaptionTrackMapping.RelationshipType, "track:" + track.Data, TargetMode.External))!;
        }

        Packaging.Opc.PartName name = _parts.Add(PartKind.MediaFile, CaptionTrackMapping.ContentType, "vtt", content);
        return _part.CarryRelationship(new Relationship(string.Empty, CaptionTrackMapping.RelationshipType, name.Value, TargetMode.Internal) { ResolvedTarget = name })!;
    }

    // The element of EG_Media for the source. An extension list goes with it where the schema has a place for one, which is everywhere but on a:wavAudioFile.
    private XElement CreateLegacy(MediaFrame frame, bool isWave, XElement? before, out bool isLost)
    {
        bool isQuickTime = frame.Source is LinkedMedia && before?.Name.LocalName == "quickTimeFile" && frame.MediaKind == MediaKind.Video;
        string name = frame.Source switch
        {
            EmbeddedWave when isWave => "wavAudioFile",
            CdAudio => "audioCd",
            _ when isQuickTime => "quickTimeFile",
            _ => frame.MediaKind == MediaKind.Video ? "videoFile" : "audioFile",
        };
        XElement? extensions = before?.Element(XName.Get("extLst", A));
        extensions?.Remove();
        isLost = isWave ? extensions is not null : frame.Source is EmbeddedWave { Name: not null };
        XElement element = before?.Name.LocalName == name
            ? before
            : new XElement(XName.Get(name, A), new XAttribute(XNamespace.Xmlns + "a", A), new XAttribute(XNamespace.Xmlns + "r", R));
        element.RemoveNodes();
        if (frame.Source is CdAudio { Range: var range })
        {
            element.Add(CreateCdTime("st", range.StartTrack, range.StartTime), CreateCdTime("end", range.EndTrack, range.EndTime));
        }
        else
        {
            // The content type that a link may have is the one of the media before.
            element.SetAttributeValue("contentType", null);
            string id = AddRelationship(frame, isWave, frame.MediaKind == MediaKind.Video ? VideoRelationshipType : AudioRelationshipType);
            element.SetAttributeValue(XName.Get(isWave ? "embed" : "link", R), id);
            if (isWave)
            {
                element.SetAttributeValue("name", ((EmbeddedWave)frame.Source).Name);
            }
        }

        if (!isWave)
        {
            element.Add(extensions);
        }

        return element;
    }

    private static XElement CreateCdTime(string name, int track, TimeSpan time)
    {
        var element = new XElement(XName.Get(name, A), new XAttribute("track", track.ToString(CultureInfo.InvariantCulture)));
        if (time != TimeSpan.Zero)
        {
            element.SetAttributeValue("time", (time.Ticks / TimeSpan.TicksPerSecond).ToString(CultureInfo.InvariantCulture));
        }

        return element;
    }

    private static XElement? FindMedia(XElement extension)
    {
        return extension.Element(XName.Get("media", P14));
    }

    private void SetTarget(XElement media, MediaFrame frame)
    {
        string id = AddRelationship(frame, isSound: false, MediaRelationshipType);
        bool isLink = frame.Source is LinkedMedia;
        media.SetAttributeValue(XName.Get("embed", R), isLink ? null : id);
        media.SetAttributeValue(XName.Get("link", R), isLink ? id : null);
    }

    private string AddRelationship(MediaFrame frame, bool isSound, string type)
    {
        if (frame.Source is LinkedMedia link)
        {
            return _part.CarryRelationship(new Relationship(string.Empty, type, link.Target.OriginalString, TargetMode.External))!;
        }

        MediaAsset asset = frame.Source.EmbeddedAsset!;
        if (_parts is null)
        {
            // Nothing is written: the name only has to be the same for the same media.
            return _part.CarryRelationship(new Relationship(string.Empty, type, "media:" + asset.Data, TargetMode.External))!;
        }

        Packaging.Opc.PartName name = _parts.AddMedia(asset, isSound);
        return _part.CarryRelationship(new Relationship(string.Empty, type, name.Value, TargetMode.Internal) { ResolvedTarget = name })!;
    }

    // Only what differs from the markup is written, so numbers that were read keep their spelling.
    private static void PatchTimes(XElement media, MediaFrame frame)
    {
        PatchPair(media, "trim", ("st", frame.Trim.Start), ("end", frame.Trim.End));
        PatchPair(media, "fade", ("in", frame.Fade.In), ("out", frame.Fade.Out));
        XElement? list = media.Element(XName.Get("bmkLst", P14));
        XElement[] before = [.. list?.Elements(XName.Get("bmk", P14)) ?? []];
        if (frame.Bookmarks.SequenceEqual(before.Select(ReadBookmark).OfType<MediaBookmark>().OrderBy(static bookmark => bookmark.Time)))
        {
            return;
        }

        var after = new List<XElement>();
        foreach (MediaBookmark bookmark in frame.Bookmarks)
        {
            after.Add(Array.Find(before, element => bookmark.Equals(ReadBookmark(element)) && !after.Contains(element))
                ?? new XElement(XName.Get("bmk", P14), new XAttribute("name", bookmark.Name), new XAttribute("time", Format(bookmark.Time))));
        }

        // An entry that could not be read is not one that was removed.
        after.AddRange(before.Where(static element => ReadBookmark(element) is null));
        foreach (XElement element in before)
        {
            element.Remove();
        }

        list ??= Insert(media, "bmkLst");
        list.Add(after);
        if (!list.HasElements)
        {
            list.Remove();
        }
    }

    private static MediaBookmark? ReadBookmark(XElement element)
    {
        return element.Attribute("name") is { Value.Length: > 0 } name && ReadTime(element, "time") is { } time ? new MediaBookmark(name.Value, time) : null;
    }

    private static TimeSpan? ReadTime(XElement? element, string attribute)
    {
        return element?.Attribute(attribute) is { } value
            && OoxmlValues.ParseDouble(value.Value) is { HasValue: true } parsed
            && Office2010MediaReader.TryConvert(parsed.Value, out TimeSpan time)
            ? time
            : null;
    }

    private static void PatchPair(XElement media, string name, (string Attribute, TimeSpan Time) first, (string Attribute, TimeSpan Time) second)
    {
        XElement? element = media.Element(XName.Get(name, P14));
        bool isChanged = false;
        foreach ((string attribute, TimeSpan time) in new[] { first, second })
        {
            if ((ReadTime(element, attribute) ?? TimeSpan.Zero) != time)
            {
                element ??= Insert(media, name);
                element.SetAttributeValue(attribute, time == TimeSpan.Zero ? null : Format(time));
                isChanged = true;
            }
        }

        if (isChanged && element is { HasAttributes: false, HasElements: false })
        {
            element.Remove();
        }
    }

    private static XElement Insert(XElement media, string name)
    {
        var created = new XElement(XName.Get(name, P14));
        int rank = Array.IndexOf(s_order, name);
        if (media.Elements().FirstOrDefault(child => child.Name.NamespaceName == P14 && Array.IndexOf(s_order, child.Name.LocalName) > rank) is { } next)
        {
            next.AddBeforeSelf(created);
        }
        else
        {
            media.Add(created);
        }

        return created;
    }

    private static string Format(TimeSpan time)
    {
        return ((decimal)time.Ticks / TimeSpan.TicksPerMillisecond).ToString("0.####", CultureInfo.InvariantCulture);
    }

    private static string Format(XElement element)
    {
        return element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }
}
