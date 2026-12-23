// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Media;

namespace PowerSharp.Formats.Ppt.Media;

/// <summary>The flags of an <c>ExMediaAtom</c> ([MS-PPT] 2.10.6).</summary>
[Flags]
internal enum PptMediaFlags
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary><c>fLoop</c>: the media plays until it is stopped.</summary>
    Loop = 1,

    /// <summary><c>fRewind</c>: the media goes back to its start when it ends.</summary>
    Rewind = 2,

    /// <summary><c>fNarration</c>: the media is the recorded narration of the slide.</summary>
    Narration = 4,
}

/// <summary>Maps an AVI or MCI movie to the source of a linked video frame (FR-PPT-233); the poster is the picture of the shape.</summary>
internal static class VideoMapper
{
    /// <summary>Maps a movie.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="entry">The object.</param>
    /// <returns>The source; <see cref="MissingMedia"/> without a path; <see langword="null"/> when the object is no movie.</returns>
    internal static Lazy<MediaSource>? Map(RecordReader reader, ExternalObjectEntry entry)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Kind is not (ExternalObjectKind.AviMovie or ExternalObjectKind.MciMovie))
        {
            return null;
        }

        return new Lazy<MediaSource>(
            DrawingReader.Find(reader, entry.Record, RecordType.ExternalVideo) is { } video ? AudioMapper.ReadLink(reader, video) : new MissingMedia(null));
    }
}

/// <summary>
/// Creates the media frames of the shapes and gives them the playback settings of the file (FR-PPT-233). The timing of a slide has them; a slide
/// without a timing plays its media when they are clicked, as their action says.
/// </summary>
/// <param name="reader">The reader of the document container.</param>
/// <param name="objects">The external objects.</param>
/// <param name="sounds">The sounds of the file.</param>
internal sealed class MediaFrameMapper(RecordReader reader, ExternalObjectIndex objects, PptSounds sounds)
{
    private const int MediaActionLength = 16;
    private const int ActionOffset = 8;
    private const byte MediaAction = 6;

    private readonly List<(MediaFrame Frame, PptMediaFlags Flags, bool PlaysOnClick)> _frames = [];
    private readonly Dictionary<MediaFrame, PptMediaFlags> _flags = new(ReferenceEqualityComparer.Instance);

    /// <summary>Creates the frame of a shape that refers to a media object.</summary>
    /// <param name="exObjId">The identifier of the object.</param>
    /// <param name="shapeReader">The reader of the shape.</param>
    /// <param name="click">The action of a click on the shape, or <see langword="null"/>.</param>
    /// <returns>The frame; <see langword="null"/> when the object is no media.</returns>
    internal MediaFrame? Create(uint exObjId, RecordReader shapeReader, RecordEntry? click)
    {
        if (!objects.TryGet(exObjId, out ExternalObjectEntry? entry))
        {
            return null;
        }

        MediaFrame? frame = AudioMapper.Map(reader, entry, sounds) is { } audio ? new AudioFrame(audio)
            : VideoMapper.Map(reader, entry) is { } video ? new VideoFrame(video)
            : null;
        if (frame is not null)
        {
            PptMediaFlags flags = ReadFlags(reader, entry);
            _frames.Add((frame, flags, IsMediaAction(shapeReader, click)));
            _flags.Add(frame, flags);
            if (frame is VideoFrame && (flags & PptMediaFlags.Narration) != 0
                && DrawingReader.Find(reader, entry.Record, RecordType.ExternalVideo) is { } holder
                && DrawingReader.Find(reader, holder, RecordType.ExternalMediaAtom) is { } atom)
            {
                // Only a sound can be a narration in the model and in PPTX; the record keeps the flag of a movie.
                PreservedRecords.Add(frame, reader, atom);
            }
        }

        return frame;
    }

    /// <summary>Gets how a frame of the file plays.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The flags; none for a frame that did not come from <see cref="Create"/>.</returns>
    internal PptMediaFlags FlagsOf(MediaFrame frame)
    {
        return _flags.GetValueOrDefault(frame);
    }

    /// <summary>
    /// Gives the media that no timing plays their settings. It is called when the timing of all slides was read: PowerPoint 16.0 lets a timing win
    /// also for the media that it does not name, and gives the others a click on them and the volume 80 %.
    /// </summary>
    internal void ApplyPlayback()
    {
        // Which slides have a timing is settled first, because a playback setting makes one.
        List<(MediaFrame Frame, PptMediaFlags Flags, Slide Slide)> open = [];
        foreach ((MediaFrame frame, PptMediaFlags flags, bool playsOnClick) in _frames)
        {
            if (frame.HasId && (playsOnClick || flags != PptMediaFlags.None) && frame.FindAncestor<Slide>() is { } slide
                && SlideTiming.Of(slide)?.RootOrNull is null)
            {
                open.Add((frame, flags, slide));
            }
        }

        foreach ((MediaFrame frame, PptMediaFlags flags, Slide slide) in open)
        {
            frame.Playback = MediaPlayback.Default with
            {
                Start = MediaStart.WhenClicked,
                Volume = new MediaVolume(new Primitives.Ratio(80_000), Muted: false),
                Loop = (flags & PptMediaFlags.Loop) != 0,
                Rewind = (flags & PptMediaFlags.Rewind) != 0,
            };
            if (frame is AudioFrame && (flags & PptMediaFlags.Narration) != 0 && SlideTiming.Of(slide)?.RootOrNull is { } root)
            {
                foreach (MediaTimeNode node in EffectNodes.NodesOf(root).OfType<MediaTimeNode>())
                {
                    if (EffectNodes.ShapeOf(node.Target) == frame.Id)
                    {
                        node.IsNarration = true;
                    }
                }
            }
        }
    }

    /// <summary>Reads the flags of a media object.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="entry">The object.</param>
    /// <returns>The flags; none without an atom that has them.</returns>
    internal static PptMediaFlags ReadFlags(RecordReader reader, ExternalObjectEntry entry)
    {
        const int Length = 8;
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(entry);
        RecordEntry holder = DrawingReader.Find(reader, entry.Record, RecordType.ExternalVideo) ?? entry.Record;
        return DocumentReports.TryFindAtom(reader, holder, (ushort)RecordType.ExternalMediaAtom, Length, out _, out ReadOnlySequence<byte> body)
            ? (PptMediaFlags)DocumentReports.ReadUInt32(body, 4) & (PptMediaFlags.Loop | PptMediaFlags.Rewind | PptMediaFlags.Narration)
            : PptMediaFlags.None;
    }

    private static bool IsMediaAction(RecordReader reader, RecordEntry? click)
    {
        return click is { } container
            && DocumentReports.TryFindAtom(
                reader, container, (ushort)RecordType.InteractiveInfoAtom, MediaActionLength, out _, out ReadOnlySequence<byte> body)
            && body.Slice(ActionOffset).FirstSpan[0] == MediaAction;
    }
}
