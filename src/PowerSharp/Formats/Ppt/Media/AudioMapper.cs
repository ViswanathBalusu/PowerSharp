// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Ole;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Media;

namespace PowerSharp.Formats.Ppt.Media;

/// <summary>
/// Maps the audio objects of the external object list to the sources of audio frames (FR-PPT-231, FR-PPT-232): an embedded sound refers to the sound
/// collection, a linked WAV or MIDI file has its path, and CD audio its tracks and times.
/// </summary>
internal static class AudioMapper
{
    private const int CdAudioLength = 8;
    private const int SecondsPerMinute = 60;

    /// <summary>Maps an audio object.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="entry">The object.</param>
    /// <param name="sounds">The sounds of the file.</param>
    /// <returns>
    /// The source, made when somebody asks for it; <see cref="MissingMedia"/> when the file has no such sound, path or time; <see langword="null"/> when
    /// the object is no audio.
    /// </returns>
    internal static Lazy<MediaSource>? Map(RecordReader reader, ExternalObjectEntry entry, PptSounds sounds)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(sounds);
        switch (entry.Kind)
        {
            case ExternalObjectKind.WavAudioEmbedded:
                uint sound = entry.SoundIdRef ?? 0;
                return new Lazy<MediaSource>(() => sounds.GetAsset(sound) is { } asset ? new EmbeddedWave(asset, sounds.GetName(sound)) : new MissingMedia(null));
            case ExternalObjectKind.WavAudioLink:
            case ExternalObjectKind.MidiAudio:
                return new Lazy<MediaSource>(ReadLink(reader, entry.Record));
            case ExternalObjectKind.CdAudio:
                return new Lazy<MediaSource>(ReadCdAudio(reader, entry.Record));
            default:
                return null;
        }
    }

    /// <summary>Reads the path of linked media.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="container">The container with the path.</param>
    /// <returns>The link; <see cref="MissingMedia"/> without a usable path.</returns>
    internal static MediaSource ReadLink(RecordReader reader, in RecordEntry container)
    {
        string? path = OleObjectMapper.ReadString(reader, container, 0);
        return path is not null && Uri.TryCreate(path, UriKind.RelativeOrAbsolute, out Uri? target) ? new LinkedMedia(target) : new MissingMedia(path);
    }

    // Two TmsfTimeStruct: track, minute, second and frame. The model counts in whole seconds.
    private static MediaSource ReadCdAudio(RecordReader reader, in RecordEntry container)
    {
        if (!DocumentReports.TryFindAtom(reader, container, (ushort)RecordType.ExternalCdAudioAtom, CdAudioLength, out _, out ReadOnlySequence<byte> body))
        {
            return new MissingMedia(null);
        }

        Span<byte> bytes = stackalloc byte[CdAudioLength];
        body.Slice(0, CdAudioLength).CopyTo(bytes);
        return new CdAudio(new AudioCdRange(bytes[0], Time(bytes[1], bytes[2]), bytes[4], Time(bytes[5], bytes[6])));
    }

    private static TimeSpan Time(byte minutes, byte seconds)
    {
        return TimeSpan.FromSeconds((minutes * SecondsPerMinute) + seconds);
    }
}
