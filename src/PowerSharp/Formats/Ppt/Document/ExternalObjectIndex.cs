// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>The kind of an external object of the <c>ExObjListContainer</c> (FR-PPT-047), told by the record type of its container.</summary>
internal enum ExternalObjectKind : byte
{
    /// <summary>An <c>ExHyperlinkContainer</c> (<c>RT_ExternalHyperlink</c> 0x0FD7).</summary>
    Hyperlink = 0,

    /// <summary>An <c>ExOleEmbedContainer</c> (<c>RT_ExternalOleEmbed</c> 0x0FCC): an embedded OLE object.</summary>
    OleEmbed = 1,

    /// <summary>An <c>ExOleLinkContainer</c> (<c>RT_ExternalOleLink</c> 0x0FCE): a linked OLE object.</summary>
    OleLink = 2,

    /// <summary>An <c>ExControlContainer</c> (<c>RT_ExternalOleControl</c> 0x0FEE): an ActiveX control.</summary>
    Control = 3,

    /// <summary>An <c>ExAviMovieContainer</c> (<c>RT_ExternalAviMovie</c> 0x1006).</summary>
    AviMovie = 4,

    /// <summary>An <c>ExMCIMovieContainer</c> (<c>RT_ExternalMciMovie</c> 0x1007).</summary>
    MciMovie = 5,

    /// <summary>An <c>ExWAVAudioEmbeddedContainer</c> (<c>RT_ExternalWavAudioEmbedded</c> 0x100F): a sound of the sound collection.</summary>
    WavAudioEmbedded = 6,

    /// <summary>An <c>ExWAVAudioLinkContainer</c> (<c>RT_ExternalWavAudioLink</c> 0x1010): a linked sound file.</summary>
    WavAudioLink = 7,

    /// <summary>An <c>ExMIDIAudioContainer</c> (<c>RT_ExternalMidiAudio</c> 0x100D).</summary>
    MidiAudio = 8,

    /// <summary>An <c>ExCDAudioContainer</c> (<c>RT_ExternalCdAudio</c> 0x100E).</summary>
    CdAudio = 9,
}

/// <summary>The fields of an <c>ExOleObjAtom</c> (<c>RT_ExternalOleObjectAtom</c> 0x0FC3, 24 bytes) of an OLE object or control (FR-PPT-234, FR-PPT-238).</summary>
/// <param name="DrawAspect"><c>drawAspect</c>: 1 content, 4 icon (<c>DVASPECT</c> values).</param>
/// <param name="ObjectType"><c>type</c>: embedded, linked or control.</param>
/// <param name="SubType"><c>subType</c>: the kind hint of the object (Excel, Word, MS Graph and others, FR-PPT-238).</param>
/// <param name="PersistIdRef"><c>persistIdRef</c>: the persist identifier of the <c>ExOleObjStg</c>, 0 for a link.</param>
internal readonly record struct ExternalOleObjectInfo(uint DrawAspect, uint ObjectType, uint SubType, uint PersistIdRef);

/// <summary>One external object of the <c>ExObjListContainer</c>, found by its identifier (FR-PPT-047).</summary>
/// <param name="ExObjId">The identifier a shape names through its <c>ExObjRefAtom</c>.</param>
/// <param name="Kind">The kind of the object.</param>
/// <param name="Record">
/// The container of the object, as the reader of the list walked it: walk its children for the strings, the preview and the other atoms that
/// a later mapper reads.
/// </param>
/// <param name="Ordinal">The position of the object in the list, from 0.</param>
/// <param name="Ole">The <c>ExOleObjAtom</c> of an OLE object or control, or <see langword="null"/> for the other kinds.</param>
/// <param name="SoundIdRef">The <c>soundIdRef</c> of an embedded sound (<c>ExWAVAudioEmbeddedAtom</c>), or <see langword="null"/> for the other kinds.</param>
internal sealed record ExternalObjectEntry(uint ExObjId, ExternalObjectKind Kind, RecordEntry Record, int Ordinal, ExternalOleObjectInfo? Ole, uint? SoundIdRef);

/// <summary>
/// The index of the external objects of a presentation by <c>exObjId</c> (FR-PPT-047): hyperlinks, embedded and linked OLE objects, controls,
/// movies, sounds, CD audio and MIDI, with the <c>exObjIdSeed</c> of the list.
/// </summary>
/// <remarks>
/// <para>
/// The index is built from the <c>ExObjListContainer</c> (<c>RT_ExternalObjectList</c> 0x0409) without reading any payload: an entry holds
/// the container's record and the few integers that identify it. A shape resolves its <c>ExObjRefAtom</c> with <see cref="TryGet(uint, out ExternalObjectEntry?)"/>.
/// The first object wins when an identifier is repeated (PS2206 is reported, and the repeated object stays in <see cref="Entries"/>); an object
/// without a readable identifier atom is skipped with PS2204; a child that is none of the ten kinds is left to the caller.
/// </para>
/// <para>
/// UNVERIFIED LAYOUTS. The repository holds no copy of [MS-PPT]. The identifier is read from the <c>ExHyperlinkAtom</c> (0x0FD3, offset 0) of a
/// hyperlink, the <c>ExOleObjAtom</c> (offset 8) of an OLE object, link or control, and the <c>ExMediaAtom</c> (0x1004, offset 0) of a movie or
/// audio object, which for a movie lies in the <c>ExVideoContainer</c> (0x1005) child. <c>exObjIdSeed</c> is the first four bytes of the
/// <c>ExObjListAtom</c> (0x040A). The offsets are the constants of <see cref="ExternalObjectReader"/>.
/// </para>
/// </remarks>
internal sealed class ExternalObjectIndex
{
    private readonly List<ExternalObjectEntry> _entries;
    private readonly Dictionary<uint, ExternalObjectEntry> _byId;

    internal ExternalObjectIndex(uint exObjIdSeed, bool hasSeed, List<ExternalObjectEntry> entries, Dictionary<uint, ExternalObjectEntry> byId)
    {
        ExObjIdSeed = exObjIdSeed;
        HasSeed = hasSeed;
        _entries = entries;
        _byId = byId;
    }

    /// <summary>Gets an index without objects and without a seed, for a file that has no external object list.</summary>
    internal static ExternalObjectIndex Empty => new(0, false, [], []);

    /// <summary>Gets <c>exObjIdSeed</c> of the <c>ExObjListAtom</c>: the identifier for the next object that is added; 0 when there is no atom.</summary>
    internal uint ExObjIdSeed { get; }

    /// <summary>Gets a value indicating whether the list has an <c>ExObjListAtom</c> that could be read.</summary>
    internal bool HasSeed { get; }

    /// <summary>Gets the objects in the order of the list, including those whose identifier repeats an earlier one.</summary>
    internal IReadOnlyList<ExternalObjectEntry> Entries => _entries;

    /// <summary>Gets the number of objects in the list.</summary>
    internal int Count => _entries.Count;

    /// <summary>Gets the objects of a kind in the order of the list.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The objects.</returns>
    internal IEnumerable<ExternalObjectEntry> OfKind(ExternalObjectKind kind)
    {
        foreach (ExternalObjectEntry entry in _entries)
        {
            if (entry.Kind == kind)
            {
                yield return entry;
            }
        }
    }

    /// <summary>Resolves an <c>exObjId</c>.</summary>
    /// <param name="exObjId">The identifier.</param>
    /// <param name="entry">The object, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the index has the identifier.</returns>
    internal bool TryGet(uint exObjId, [NotNullWhen(true)] out ExternalObjectEntry? entry)
    {
        return _byId.TryGetValue(exObjId, out entry);
    }

    /// <summary>Resolves an <c>exObjId</c> that has to be of a kind: an <c>ExObjRefAtom</c> of an OLE frame must name an OLE object.</summary>
    /// <param name="exObjId">The identifier.</param>
    /// <param name="kind">The kind the caller expects.</param>
    /// <param name="entry">The object, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the index has the identifier and the object is of the kind.</returns>
    internal bool TryGet(uint exObjId, ExternalObjectKind kind, [NotNullWhen(true)] out ExternalObjectEntry? entry)
    {
        return _byId.TryGetValue(exObjId, out entry) && entry.Kind == kind;
    }
}

/// <summary>Reads the <c>ExObjListContainer</c> into an <see cref="ExternalObjectIndex"/> (FR-PPT-047).</summary>
internal static class ExternalObjectReader
{
    /// <summary>The size of an <c>ExObjListAtom</c> in bytes.</summary>
    internal const int ListAtomLength = 4;

    /// <summary>The size of an <c>ExOleObjAtom</c> in bytes (<c>recLen</c> 0x18).</summary>
    internal const int OleObjectAtomLength = 24;

    private const int HyperlinkIdLength = 4;
    private const int MediaAtomLength = 4;
    private const int SoundIdRefLength = 4;
    private const int OleDrawAspectOffset = 0;
    private const int OleTypeOffset = 4;
    private const int OleExObjIdOffset = 8;
    private const int OleSubTypeOffset = 12;
    private const int OlePersistIdRefOffset = 16;

    /// <summary>Reads the external object list of the document container.</summary>
    /// <param name="reader">The reader the list came from.</param>
    /// <param name="list">The <c>ExObjListContainer</c>.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <returns>The index.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The list exceeds a record limit.</exception>
    internal static ExternalObjectIndex Read(RecordReader reader, in RecordEntry list, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(reporter);
        uint seed = 0;
        bool hasSeed = false;
        var entries = new List<ExternalObjectEntry>();
        var byId = new Dictionary<uint, ExternalObjectEntry>();
        foreach (RecordEntry child in reader.Children(list))
        {
            if (child.Header.Type == (ushort)RecordType.ExternalObjectListAtom)
            {
                if (!hasSeed && reader.TryGetBody(child, ListAtomLength, out ReadOnlySequence<byte> seedBody))
                {
                    seed = DocumentReports.ReadUInt32(seedBody, 0);
                    hasSeed = true;
                }

                continue;
            }

            if (!TryGetKind(child.Header.Type, out ExternalObjectKind kind) || !child.Header.IsContainer)
            {
                continue;
            }

            if (!TryReadObject(reader, child, kind, entries.Count, out ExternalObjectEntry? entry))
            {
                DocumentReports.Report(reporter, DiagnosticDescriptors.RecordLengthExceedsItsParent, child.Offset, "external object without an identifier");
                continue;
            }

            entries.Add(entry);
            if (!byId.TryAdd(entry.ExObjId, entry))
            {
                DocumentReports.Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, child.Offset, "duplicate exObjId");
            }
        }

        return new ExternalObjectIndex(seed, hasSeed, entries, byId);
    }

    /// <summary>Tells the kind of external object that a record type is the container of.</summary>
    /// <param name="recordType">The <c>recType</c>.</param>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> for the ten container types of the list.</returns>
    internal static bool TryGetKind(ushort recordType, out ExternalObjectKind kind)
    {
        switch (recordType)
        {
            case (ushort)RecordType.ExternalHyperlink:
                kind = ExternalObjectKind.Hyperlink;
                return true;
            case (ushort)RecordType.ExternalOleEmbed:
                kind = ExternalObjectKind.OleEmbed;
                return true;
            case (ushort)RecordType.ExternalOleLink:
                kind = ExternalObjectKind.OleLink;
                return true;
            case (ushort)RecordType.ExternalOleControl:
                kind = ExternalObjectKind.Control;
                return true;
            case (ushort)RecordType.ExternalAviMovie:
                kind = ExternalObjectKind.AviMovie;
                return true;
            case (ushort)RecordType.ExternalMciMovie:
                kind = ExternalObjectKind.MciMovie;
                return true;
            case (ushort)RecordType.ExternalWavAudioEmbedded:
                kind = ExternalObjectKind.WavAudioEmbedded;
                return true;
            case (ushort)RecordType.ExternalWavAudioLink:
                kind = ExternalObjectKind.WavAudioLink;
                return true;
            case (ushort)RecordType.ExternalMidiAudio:
                kind = ExternalObjectKind.MidiAudio;
                return true;
            case (ushort)RecordType.ExternalCdAudio:
                kind = ExternalObjectKind.CdAudio;
                return true;
            default:
                kind = default;
                return false;
        }
    }

    private static bool TryReadObject(RecordReader reader, in RecordEntry container, ExternalObjectKind kind, int ordinal, [NotNullWhen(true)] out ExternalObjectEntry? entry)
    {
        entry = null;
        switch (kind)
        {
            case ExternalObjectKind.Hyperlink:
                if (!TryReadAt(reader, container, (ushort)RecordType.ExternalHyperlinkAtom, HyperlinkIdLength, 0, out uint linkId))
                {
                    return false;
                }

                entry = new ExternalObjectEntry(linkId, kind, container, ordinal, null, null);
                return true;
            case ExternalObjectKind.OleEmbed:
            case ExternalObjectKind.OleLink:
            case ExternalObjectKind.Control:
                if (!DocumentReports.TryFindAtom(reader, container, (ushort)RecordType.ExternalOleObjectAtom, OleObjectAtomLength, out _, out ReadOnlySequence<byte> oleBody))
                {
                    return false;
                }

                Span<byte> ole = stackalloc byte[OleObjectAtomLength];
                _ = DocumentReports.CopyPrefix(oleBody, ole);
                var info = new ExternalOleObjectInfo(
                    BinaryPrimitives.ReadUInt32LittleEndian(ole[OleDrawAspectOffset..]),
                    BinaryPrimitives.ReadUInt32LittleEndian(ole[OleTypeOffset..]),
                    BinaryPrimitives.ReadUInt32LittleEndian(ole[OleSubTypeOffset..]),
                    BinaryPrimitives.ReadUInt32LittleEndian(ole[OlePersistIdRefOffset..]));
                entry = new ExternalObjectEntry(BinaryPrimitives.ReadUInt32LittleEndian(ole[OleExObjIdOffset..]), kind, container, ordinal, info, null);
                return true;
            default:
                return TryReadMedia(reader, container, kind, ordinal, out entry);
        }
    }

    // Movies and audio: the ExMediaAtom holds the identifier; a movie keeps it in its ExVideoContainer.
    private static bool TryReadMedia(RecordReader reader, in RecordEntry container, ExternalObjectKind kind, int ordinal, [NotNullWhen(true)] out ExternalObjectEntry? entry)
    {
        entry = null;
        RecordEntry holder = container;
        if (kind is ExternalObjectKind.AviMovie or ExternalObjectKind.MciMovie)
        {
            bool found = false;
            foreach (RecordEntry child in reader.Children(container))
            {
                if (child.Header.Type == (ushort)RecordType.ExternalVideo && child.Header.IsContainer)
                {
                    holder = child;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return false;
            }
        }

        if (!TryReadAt(reader, holder, (ushort)RecordType.ExternalMediaAtom, MediaAtomLength, 0, out uint exObjId))
        {
            return false;
        }

        uint? soundIdRef = null;
        if (kind == ExternalObjectKind.WavAudioEmbedded
            && TryReadAt(reader, container, (ushort)RecordType.ExternalWavAudioEmbeddedAtom, SoundIdRefLength, 0, out uint sound))
        {
            soundIdRef = sound;
        }

        entry = new ExternalObjectEntry(exObjId, kind, container, ordinal, null, soundIdRef);
        return true;
    }

    private static bool TryReadAt(RecordReader reader, in RecordEntry container, ushort atomType, int minimumLength, int offset, out uint value)
    {
        if (!DocumentReports.TryFindAtom(reader, container, atomType, minimumLength, out _, out ReadOnlySequence<byte> body))
        {
            value = 0;
            return false;
        }

        value = DocumentReports.ReadUInt32(body, offset);
        return true;
    }
}
