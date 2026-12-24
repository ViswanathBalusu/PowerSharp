// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Media;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes the media of audio and video frames as external objects ([MS-PPT] 2.10.5 to 2.10.14, FR-PPT-329): the inverse of <see cref="AudioMapper"/> and <see cref="VideoMapper"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>WAV sounds</b> are in the sound collection. Other embedded media become a link to the file that <see cref="IMediaLinkHandler"/> names, or the poster picture alone; both are reported
/// with <c>PS2246</c>, once for each frame.
/// </para>
/// <para>
/// <b>Links</b> are written as they are: a sound with the extension of MIDI as MIDI, every other sound as a wave link, an AVI video as an AVI movie and every other video as an MCI movie.
/// Only PowerPoint can tell whether it plays a compressed sound from a wave link.
/// </para>
/// <para>
/// <b>What is lost:</b> trims, fades, bookmarks, the volume and the start of the playback, which the timing of the slide has.
/// </para>
/// </remarks>
/// <param name="objects">Gives the identifiers.</param>
/// <param name="links">Names the files of media that the format cannot embed, or <see langword="null"/>.</param>
/// <param name="losses">Receives what becomes a link or a picture.</param>
internal sealed class MediaWriter(ExternalObjectWriter objects, IMediaLinkHandler? links, PptWriteLosses losses)
{
    // What PowerPoint writes for a sound whose length it does not know (measured).
    private const int UnknownLength = int.MaxValue;
    private const byte EmbeddedAtomVersion = 1;
    private const ushort EmbeddedAtomInstance = 1;
    private const string DefaultSoundName = "Sound";

    private readonly Dictionary<(MediaAsset Asset, bool IsWave), ReadOnlyMemory<byte>?> _sounds = [];

    /// <summary>Adds the media of a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The identifier of the object; 0 when only the poster stays.</returns>
    internal uint Add(MediaFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        PptMediaFlags flags = GetFlags(frame);
        switch (frame.Source)
        {
            case EmbeddedWave wave when Read(wave.Asset, isWave: true) is { } data:
                return AddWave(wave.Asset, string.IsNullOrEmpty(wave.Name) ? NameOf(frame) : wave.Name, data, flags);
            case EmbeddedMedia media when frame is AudioFrame && Read(media.Asset, isWave: false) is { } data:
                return AddWave(media.Asset, NameOf(frame), data, flags);
            case CdAudio disc:
                return AddDisc(disc.Range, flags);
            case LinkedMedia link:
                return AddLink(frame, ActionWriter.ToPath(link.Target.OriginalString), flags);
            case MissingMedia { Target: { Length: > 0 } target }:
                return AddLink(frame, target, flags);
            case { EmbeddedAsset: { } asset } when links?.GetLinkTarget(asset) is { Length: > 0 } target:
                return Report(frame, ConversionLossKind.Linked, "written as a link to a file") ? AddLink(frame, target, flags) : 0;
            default:
                _ = Report(frame, ConversionLossKind.Dropped, "written as its poster picture");
                return 0;
        }
    }

    private static string NameOf(MediaFrame frame)
    {
        return string.IsNullOrEmpty(frame.Name) ? DefaultSoundName : frame.Name;
    }

    private static PptMediaFlags GetFlags(MediaFrame frame)
    {
        MediaPlayback playback = frame.Playback;
        return (playback.Loop ? PptMediaFlags.Loop : 0)
            | (playback.Rewind ? PptMediaFlags.Rewind : 0)
            | (frame.IsNarration || IsNarratedMovie(frame) ? PptMediaFlags.Narration : 0);
    }

    // The model has narrations for sounds only; the atom of the file that was read keeps the flag of a movie.
    private static bool IsNarratedMovie(MediaFrame frame)
    {
        const int FlagsOffset = RecordHeader.Size + sizeof(uint);
        if (frame is not VideoFrame || frame.PreservedOrNull is not { } preserved)
        {
            return false;
        }

        foreach (PreservedPayload payload in preserved)
        {
            if (payload is { Format: PreservedFormat.Ppt, IsBinary: true } && payload.Data.Length >= FlagsOffset + sizeof(uint)
                && PreservedRecords.GetType(payload.Data.Span) == RecordType.ExternalMediaAtom)
            {
                return ((PptMediaFlags)BinaryPrimitives.ReadUInt32LittleEndian(payload.Data.Span[FlagsOffset..]) & PptMediaFlags.Narration) != 0;
            }
        }

        return false;
    }

    // The bytes of a sound. What the model calls a wave is taken as it is, because the sound collections of old files have other formats too; for other media the signature counts, whatever
    // the content type says.
    private ReadOnlyMemory<byte>? Read(MediaAsset asset, bool isWave)
    {
        if (_sounds.TryGetValue((asset, isWave), out ReadOnlyMemory<byte>? known))
        {
            return known;
        }

        const int HeadLength = 12;
        ReadOnlyMemory<byte>? result = null;
        if (asset.Length < int.MaxValue / 2)
        {
            using Stream content = asset.OpenRead();
            byte[] head = new byte[(int)Math.Min(asset.Length, HeadLength)];
            content.ReadExactly(head);
            if (isWave || (head.Length == HeadLength && head.AsSpan(0, 4).SequenceEqual("RIFF"u8) && head.AsSpan(8).SequenceEqual("WAVE"u8)))
            {
                byte[] data = new byte[(int)asset.Length];
                head.CopyTo(data, 0);
                content.ReadExactly(data.AsSpan(head.Length));
                result = data;
            }
        }

        _sounds.Add((asset, isWave), result);
        return result;
    }

    private uint AddWave(MediaAsset asset, string name, ReadOnlyMemory<byte> data, PptMediaFlags flags)
    {
        uint sound = objects.AddSound(name, data);
        double length = asset.Probe?.Duration?.TotalMilliseconds ?? UnknownLength;
        int milliseconds = length is > 0 and < UnknownLength ? (int)length : UnknownLength;
        return objects.Add((writer, id) =>
        {
            writer.BeginContainer((ushort)RecordType.ExternalWavAudioEmbedded);
            WriteMediaAtom(writer, id, flags);
            writer.BeginAtom((ushort)RecordType.ExternalWavAudioEmbeddedAtom, EmbeddedAtomVersion, EmbeddedAtomInstance);
            writer.WriteUInt32(sound);
            writer.WriteInt32(milliseconds);
            writer.EndAtom();
            writer.EndContainer();
        });
    }

    // Two times of track, minute, second and frame.
    private uint AddDisc(AudioCdRange range, PptMediaFlags flags)
    {
        return objects.Add((writer, id) =>
        {
            writer.BeginContainer((ushort)RecordType.ExternalCdAudio);
            WriteMediaAtom(writer, id, flags);
            writer.BeginAtom((ushort)RecordType.ExternalCdAudioAtom);
            WriteTime(writer, range.StartTrack, range.StartTime);
            WriteTime(writer, range.EndTrack, range.EndTime);
            writer.EndAtom();
            writer.EndContainer();
        });
    }

    private static void WriteTime(RecordWriter writer, int track, TimeSpan time)
    {
        // The longest time that the fields can hold.
        const long Longest = (byte.MaxValue * 60L) + 59;
        long seconds = Math.Clamp((long)time.TotalSeconds, 0, Longest);
        writer.WriteByte((byte)Math.Clamp(track, 0, byte.MaxValue));
        writer.WriteByte((byte)(seconds / 60));
        writer.WriteByte((byte)(seconds % 60));
        writer.WriteByte(0);
    }

    private uint AddLink(MediaFrame frame, string path, PptMediaFlags flags)
    {
        bool isVideo = frame is VideoFrame;
        string extension = GetExtension(path);
        RecordType type = isVideo
            ? extension is ".avi" ? RecordType.ExternalAviMovie : RecordType.ExternalMciMovie
            : extension is ".mid" or ".midi" or ".rmi" ? RecordType.ExternalMidiAudio : RecordType.ExternalWavAudioLink;
        return objects.Add((writer, id) =>
        {
            writer.BeginContainer((ushort)type);
            if (isVideo)
            {
                writer.BeginContainer((ushort)RecordType.ExternalVideo);
            }

            WriteMediaAtom(writer, id, flags);
            ProgTagWriter.WriteString(writer, 0, path);
            if (isVideo)
            {
                writer.EndContainer();
            }

            writer.EndContainer();
        });
    }

    // Path.GetExtension depends on the system for the separators.
    private static string GetExtension(string path)
    {
        int dot = path.LastIndexOf('.');
        return dot < 0 || path.AsSpan(dot).ContainsAny('/', '\\') ? string.Empty : path[dot..].ToLowerInvariant();
    }

    private static void WriteMediaAtom(RecordWriter writer, uint id, PptMediaFlags flags)
    {
        writer.BeginAtom((ushort)RecordType.ExternalMediaAtom);
        writer.WriteUInt32(id);
        writer.WriteUInt32((uint)flags);
        writer.EndAtom();
    }

    private bool Report(MediaFrame frame, ConversionLossKind kind, string action)
    {
        return losses.Report(
            DiagnosticDescriptors.MediaLinkedOrReducedToPoster,
            kind,
            kind == ConversionLossKind.Linked ? LossSeverity.Major : LossSeverity.DataLoss,
            "media",
            action,
            frame,
            key: frame.Name);
    }
}
