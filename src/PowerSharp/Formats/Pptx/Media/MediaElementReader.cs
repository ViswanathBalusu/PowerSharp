// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Media;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Media;

/// <summary>The times of a media frame as the file has them; a frame that still has these and its source is written as it was read.</summary>
/// <param name="Trim">The trim.</param>
/// <param name="Fade">The fade.</param>
/// <param name="Bookmarks">The bookmarks, sorted by time.</param>
internal sealed record MediaRead(MediaTrim Trim, MediaFade Fade, ReadOnlyCollection<MediaBookmark> Bookmarks)
{
    /// <summary>The caption tracks that the model took from the file.</summary>
    public IReadOnlyList<CaptionSnapshot> Captions { get; init; } = [];
}

/// <summary>What a relationship of a media element leads to.</summary>
internal enum MediaTargetState
{
    /// <summary>The element names nothing, or has the placeholder that PowerPoint writes next to embedded video.</summary>
    None = 0,

    /// <summary>The relationship or its part is missing.</summary>
    Broken,

    /// <summary>A part of the file.</summary>
    Part,

    /// <summary>A target outside the file.</summary>
    Link,
}

/// <summary>What a media element names.</summary>
/// <param name="State">What the relationship leads to.</param>
/// <param name="Part">The part, when there is one.</param>
/// <param name="Text">The target as it is written, or the identifier of a relationship that does not exist.</param>
internal readonly record struct MediaTarget(MediaTargetState State, PartName Part, string? Text)
{
    /// <summary>Gets whether the target gives media.</summary>
    public bool IsMedia => State is MediaTargetState.Part or MediaTargetState.Link;

    /// <summary>Gets whether both name the same media.</summary>
    /// <param name="other">The other target.</param>
    /// <returns><see langword="true"/> for one part, and for one text of a link.</returns>
    public bool IsSameAs(MediaTarget other)
    {
        return State == other.State && (State == MediaTargetState.Part ? Part == other.Part : string.Equals(Text, other.Text, StringComparison.Ordinal));
    }
}

/// <summary>
/// Makes the audio and video frames of a page from the media elements in <c>p:nvPr</c> (spec 15 section 5.1, SR-MED-001 to SR-MED-006, FR-MED-032, T15.02.01, T15.02.05). The elements stay in the kept content
/// of the frame, which <see cref="MediaWriter"/> writes back as they are until the frame is changed.
/// </summary>
/// <remarks>
/// The source is made when it is asked for (NFR-MED-001): a load only looks up relationships. <c>p14:media</c> decides when both elements lead somewhere (SR-MED-006). PowerPoint gives the legacy element of
/// embedded video an external relationship to <c>NULL</c>, which is no disagreement.
/// </remarks>
internal sealed class MediaElementReader
{
    /// <summary>The target that PowerPoint gives the legacy relationship of embedded video.</summary>
    internal const string PlaceholderTarget = "NULL";

    private const string A = PptxNames.DrawingMl;

    private readonly NonVisualPropertiesReader _nonVisual;
    private readonly ShapeTransformTable _transforms;
    private readonly ShapeGeometryTable _geometries;
    private readonly DrawingML.IBlipReadHost _relationships;
    private readonly ObjectReadBindings? _bindings;
    private readonly Dictionary<Shape, MediaRead> _reads = new(ReferenceEqualityComparer.Instance);

    /// <summary>Initializes the reader of one page.</summary>
    /// <param name="nonVisual">The reader of the non-visual properties, which keeps the media elements.</param>
    /// <param name="transforms">The transforms of the page.</param>
    /// <param name="geometries">The geometry of the page.</param>
    /// <param name="relationships">The relationships of the page.</param>
    /// <param name="bindings">The presentation and its parts, or <see langword="null"/> for a page that is not loaded: its media stays pictures.</param>
    public MediaElementReader(NonVisualPropertiesReader nonVisual, ShapeTransformTable transforms, ShapeGeometryTable geometries, DrawingML.IBlipReadHost relationships, ObjectReadBindings? bindings)
    {
        ArgumentNullException.ThrowIfNull(nonVisual);
        ArgumentNullException.ThrowIfNull(transforms);
        ArgumentNullException.ThrowIfNull(geometries);
        ArgumentNullException.ThrowIfNull(relationships);
        _nonVisual = nonVisual;
        _transforms = transforms;
        _geometries = geometries;
        _relationships = relationships;
        _bindings = bindings;
    }

    /// <summary>Makes the reader create the media frames of the pictures.</summary>
    /// <param name="pictures">The reader of <c>p:pic</c>.</param>
    public void Register(PicReader pictures)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        if (_bindings is not null)
        {
            pictures.MediaFrameFactory = Read;
            pictures.CameraFeedFactory = ReadCameraFeed;
        }
    }

    /// <summary>Gets the times that were read for a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="read">The times.</param>
    /// <returns><see langword="true"/> for a frame that was read, and for its clones.</returns>
    public bool TryGet(Shape frame, [NotNullWhen(true)] out MediaRead? read)
    {
        return _reads.TryGetValue(frame, out read);
    }

    /// <summary>Copies what was kept for a frame.</summary>
    /// <param name="from">The frame.</param>
    /// <param name="to">The frame that gets it.</param>
    /// <param name="target">The table that gets it.</param>
    public void CopyPreservation(Shape from, Shape to, MediaElementReader target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (_reads.TryGetValue(from, out MediaRead? read))
        {
            target._reads[to] = read;
        }
    }

    /// <summary>Gets whether a payload of <c>p:nvPr</c> is a legacy media element.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> for one of the five elements of <c>EG_Media</c>.</returns>
    public static bool IsLegacyElement(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return payload.Kind == PreservedKind.Element
            && payload.LocalName is "videoFile" or "audioFile" or "quickTimeFile" or "wavAudioFile" or "audioCd"
            && payload.NamespaceUri is { } uri
            && string.Equals(OoxmlNamespaces.ToTransitional(uri), A, StringComparison.Ordinal);
    }

    private CameraFeedFrame? ReadCameraFeed(PictureFrame staging)
    {
        if (!_nonVisual.TryGetPreservation(staging, out NonVisualPreservation? kept) || CameraFeedMapping.FindMarker(kept) is not { } marker)
        {
            return null;
        }

        var frame = new CameraFeedFrame(marker);
        TableReader.TakeOver(staging, frame, _nonVisual, _transforms);
        _geometries.Transfer(staging, frame);
        frame.TakeOver(staging);
        return frame;
    }

    private MediaFrame? Read(ShapeReadServices services, PptxPartReader reader, PictureFrame staging, PictureMediaKind kind)
    {
        if (!_nonVisual.TryGetPreservation(staging, out NonVisualPreservation? kept))
        {
            return null;
        }

        PreservedPayload? legacy = null;
        PreservedPayload? office = null;
        foreach (PreservedPayload payload in kept.Application)
        {
            legacy ??= IsLegacyElement(payload) ? payload : null;
            office ??= Office2010MediaReader.IsMediaExtension(payload) ? payload : null;
        }

        if (legacy is null && office is null)
        {
            return null;
        }

        DiagnosticLocation location = reader.CurrentLocation();
        LegacyMedia element = legacy is null ? default : ReadLegacy(services.Context, legacy, reader.PartName, location);
        OfficeMedia media = office is null ? OfficeMedia.None : Office2010MediaReader.Read(services.Context, office, reader.PartName, location, Resolve);
        string key = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"media:{staging.Id}");
        MediaTarget target = media.Target;
        if (target.IsMedia)
        {
            if (element.Cd is not null || (element.Target.IsMedia && !element.Target.IsSameAs(target)))
            {
                reader.Report(DiagnosticDescriptors.LegacyMediaElementAndP14Media, default, key);
            }
            else if (element.Target.State == MediaTargetState.Broken)
            {
                reader.Report(DiagnosticDescriptors.MediaPartMissingOrRelationshipBroken, default, key);
            }
        }
        else
        {
            if (target.State == MediaTargetState.Broken || (element.Cd is null && !element.Target.IsMedia))
            {
                reader.Report(DiagnosticDescriptors.MediaPartMissingOrRelationshipBroken, default, key);
            }

            if (element.Cd is not null || element.Target.IsMedia)
            {
                target = element.Target;
            }
            else if (target.State == MediaTargetState.None)
            {
                target = element.Target;
            }
        }

        var source = new Lazy<MediaSource>(CreateSource(target, target.IsMedia ? null : element.Cd, element), LazyThreadSafetyMode.PublicationOnly);
        MediaFrame frame = (kind == PictureMediaKind.Unspecified ? KindOf(target) : kind == PictureMediaKind.Audio ? MediaKind.Audio : MediaKind.Video) == MediaKind.Audio
            ? new AudioFrame(source)
            : new VideoFrame(source);
        frame.SetTimesFromFile(media.Trim, media.Fade, media.Bookmarks);
        var read = new MediaRead(media.Trim, media.Fade, media.Bookmarks);
        if (frame is VideoFrame video && office is not null && _bindings is not null)
        {
            CaptionTrackMapping.Read(GraphicDataXml.Load(office, null), video, ReadTrackPart, () => reader.Report(DiagnosticDescriptors.InvalidCaptionTrackPreserved, default, key));
            read = read with { Captions = CaptionTrackMapping.Snapshot(video) };
        }

        _reads.Add(frame, read);
        TableReader.TakeOver(staging, frame, _nonVisual, _transforms);
        _geometries.Transfer(staging, frame);
        frame.TakeOver(staging);
        return frame;
    }

    // The bytes of the track part of a relationship: null for a linked or missing track, and empty for one that is over the caption limit.
    private byte[]? ReadTrackPart(string relationshipId)
    {
        if (Resolve(relationshipId) is not { State: MediaTargetState.Part } target || _bindings!.GetPart(target.Part) is not { } part)
        {
            return null;
        }

        using Stream content = part.OpenRead();
        byte[] buffer = new byte[81920];
        using var bytes = new MemoryStream();
        int count;
        while ((count = content.Read(buffer)) > 0)
        {
            if (bytes.Length + count > WebVttParser.MaxBytes)
            {
                return [];
            }

            bytes.Write(buffer, 0, count);
        }

        return bytes.ToArray();
    }

    private LegacyMedia ReadLegacy(PptxReadContext context, PreservedPayload payload, string? partName, DiagnosticLocation location)
    {
        using PptxPartReader element = GraphicDataXml.Open(context, payload, partName, location);
        switch (payload.LocalName)
        {
            case "audioCd":
                return new LegacyMedia(default, ReadCd(context, element), IsWave: false, null);
            case "wavAudioFile":
                return new LegacyMedia(Resolve(element.GetAttribute("embed", PptxNames.Relationships)), null, IsWave: true, element.GetAttribute("name"));
            default:
                return new LegacyMedia(Resolve(element.GetAttribute("link", PptxNames.Relationships)), null, IsWave: false, null);
        }
    }

    // CT_AudioCD: a:st and a:end, each with a track (unsignedByte) and a time (unsignedInt of seconds, 0 by default).
    private static AudioCdRange ReadCd(PptxReadContext context, PptxPartReader reader)
    {
        var values = new PptxValueReader(context, reader);
        var range = default(AudioCdRange);
        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        while (!isEmpty && DrawingML.FillReader.NextChild(reader, depth))
        {
            if (reader.NamespaceURI == A && reader.LocalName is "st" or "end")
            {
                _ = values.TryReadInteger("track", 0, byte.MaxValue, out long track, required: true);
                _ = values.TryReadInteger("time", 0, uint.MaxValue, out long time);
                range = reader.LocalName == "st"
                    ? range with { StartTrack = (int)track, StartTime = TimeSpan.FromSeconds(time) }
                    : range with { EndTrack = (int)track, EndTime = TimeSpan.FromSeconds(time) };
            }

            _ = reader.ReadRawElement(out _);
        }

        return range;
    }

    private MediaTarget Resolve(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return default;
        }

        if (_relationships.GetRelationship(id) is not { } relationship)
        {
            return new MediaTarget(MediaTargetState.Broken, default, id);
        }

        if (relationship.TargetMode == TargetMode.External)
        {
            return string.Equals(relationship.Target, PlaceholderTarget, StringComparison.Ordinal)
                ? default
                : new MediaTarget(Uri.TryCreate(relationship.Target, UriKind.RelativeOrAbsolute, out _) ? MediaTargetState.Link : MediaTargetState.Broken, default, relationship.Target);
        }

        return relationship.ResolvedTarget is { } part && (_bindings!.GetBlob(part) is not null || _bindings.GetPart(part) is not null)
            ? new MediaTarget(MediaTargetState.Part, part, part.Value)
            : new MediaTarget(MediaTargetState.Broken, default, relationship.Target);
    }

    // The function must not hold the reader: the source lives as long as the frame.
    private Func<MediaSource> CreateSource(MediaTarget target, AudioCdRange? cd, LegacyMedia element)
    {
        string? text = target.Text;
        if (cd is { } range)
        {
            return () => new CdAudio(range);
        }

        if (target.State == MediaTargetState.Link)
        {
            return () => new LinkedMedia(new Uri(text!, UriKind.RelativeOrAbsolute));
        }

        if (target.State != MediaTargetState.Part)
        {
            return () => new MissingMedia(text);
        }

        Presentation presentation = _bindings!.Presentation;
        PartName part = target.Part;
        (bool isWave, string? name) = (element.IsWave, element.Name);
        if (_bindings.GetMedia is not { } getMedia)
        {
            return () => Wrap(presentation.Media.GetByPart(part));
        }

        MediaSource source = Wrap(getMedia(part));
        return () => source;

        MediaSource Wrap(MediaAsset? found)
        {
            return found switch
            {
                null => new MissingMedia(text),
                { Kind: MediaKind.Audio } asset when isWave => new EmbeddedWave(asset, name),
                { } asset => new EmbeddedMedia(asset),
            };
        }
    }

    // p14:media alone does not say what it is: the content type of the part does, or the extension of the link.
    private MediaKind KindOf(MediaTarget target)
    {
        if (target.State == MediaTargetState.Part && _bindings!.GetPart(target.Part) is { ContentType: { } type } && type.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
        {
            return MediaKind.Audio;
        }

        string extension = target.Text is { } text ? Path.GetExtension(text).TrimStart('.').ToUpperInvariant() : string.Empty;
        return extension is "MP3" or "WAV" or "WAVE" or "M4A" or "M4B" or "WMA" or "AIF" or "AIFF" or "AIFC" or "AU" or "SND" or "MID" or "MIDI" or "RMI" or "AAC" or "ADTS" or "FLAC" or "OGA"
            ? MediaKind.Audio
            : MediaKind.Video;
    }

    /// <summary>What a legacy media element says.</summary>
    private readonly record struct LegacyMedia(MediaTarget Target, AudioCdRange? Cd, bool IsWave, string? Name);
}
