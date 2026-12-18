// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>One <c>SoundContainer</c> of the <c>SoundCollectionContainer</c> (FR-PPT-230): a named sound with its identifier and its data.</summary>
/// <param name="SoundId">The identifier that a <c>ExWAVAudioEmbeddedAtom.soundIdRef</c> and an <c>InteractiveInfoAtom.soundIdRef</c> name.</param>
/// <param name="Name">The name of the sound, which may be empty.</param>
/// <param name="Extension">The file name extension of the sound, for example <c>.wav</c>, which may be empty.</param>
/// <param name="Data">The body of the <c>SoundDataBlob</c> as a range of its stream, of any size; it is not read.</param>
/// <param name="Offset">The offset of the container in the stream.</param>
/// <param name="Ordinal">The position of the sound in the collection, from 0.</param>
internal sealed record SoundEntry(uint SoundId, string Name, string Extension, PayloadRange Data, long Offset, int Ordinal)
{
    /// <summary>Registers the data in the blob store without copying it; the store reads the range once to compute the id of its content.</summary>
    /// <param name="store">The blob store of the presentation.</param>
    /// <param name="openSource">Opens a new readable, seekable stream over the stream the collection was read from.</param>
    /// <returns>The id of the content.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> or <paramref name="openSource"/> is <see langword="null"/>.</exception>
    internal BlobId Register(BlobStore store, Func<Stream> openSource)
    {
        return Data.Register(store, openSource);
    }

    /// <summary>Registers the data in the blob store under an id the caller knows; nothing is read until someone opens the blob.</summary>
    /// <param name="store">The blob store of the presentation.</param>
    /// <param name="id">The SHA-256 id of the content, which the store trusts.</param>
    /// <param name="openSource">Opens a new readable, seekable stream over the stream the collection was read from.</param>
    /// <returns><paramref name="id"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> or <paramref name="openSource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> is <c>default(BlobId)</c>.</exception>
    internal BlobId Register(BlobStore store, BlobId id, Func<Stream> openSource)
    {
        return Data.Register(store, id, openSource);
    }
}

/// <summary>The blob id that <see cref="SoundCollection.RegisterBlobs"/> gave to a sound.</summary>
/// <param name="SoundId">The identifier of the sound.</param>
/// <param name="Blob">The id of the audio blob in the blob store.</param>
internal sealed record RegisteredSound(uint SoundId, BlobId Blob);

/// <summary>
/// The sounds of the <c>SoundCollectionContainer</c> (<c>RT_SoundCollection</c> 0x07E4) by sound identifier (FR-PPT-230): each
/// <c>SoundContainer</c> (<c>RT_Sound</c> 0x07E6) becomes an audio blob that is addressed by its sound ID.
/// </summary>
/// <remarks>
/// <para>
/// The collection records the ranges of the <c>SoundDataBlob</c>s and reads none of them; <see cref="RegisterBlobs"/> adds them to the blob
/// store as ranges of the stream (FR-PPT-016). A sound whose container has no <c>SoundDataBlob</c> or an empty one, or whose identifier
/// cannot be told, is skipped with PS2204; a repeated identifier keeps the first sound and reports PS2206.
/// </para>
/// <para>
/// UNVERIFIED LAYOUT. The repository holds no copy of [MS-PPT]. A <c>SoundContainer</c> is read as the <c>CString</c> atoms of instance 0 (the
/// name), 1 (the extension) and 2 (the sound identifier as decimal text) and the <c>SoundDataBlob</c> (0x07E7). When the identifier atom is
/// missing or is not a number, the <c>recInstance</c> of the container is the identifier if it is not 0 (PS2206 is reported). The
/// <c>SoundCollectionAtom</c> (0x07E5) is read as the four-byte <c>soundIdSeed</c>. The instances are the constants of
/// <see cref="SoundCollectionReader"/>.
/// </para>
/// </remarks>
internal sealed class SoundCollection
{
    private readonly List<SoundEntry> _entries;
    private readonly Dictionary<uint, SoundEntry> _byId;

    internal SoundCollection(uint soundIdSeed, bool hasSeed, List<SoundEntry> entries, Dictionary<uint, SoundEntry> byId)
    {
        SoundIdSeed = soundIdSeed;
        HasSeed = hasSeed;
        _entries = entries;
        _byId = byId;
    }

    /// <summary>Gets a collection without sounds, for a file that has no sound collection.</summary>
    internal static SoundCollection Empty => new(0, false, [], []);

    /// <summary>Gets <c>soundIdSeed</c> of the <c>SoundCollectionAtom</c>: the identifier for the next sound that is added; 0 when there is no atom.</summary>
    internal uint SoundIdSeed { get; }

    /// <summary>Gets a value indicating whether the collection has a <c>SoundCollectionAtom</c> that could be read.</summary>
    internal bool HasSeed { get; }

    /// <summary>Gets the sounds in file order, including those whose identifier repeats an earlier one.</summary>
    internal IReadOnlyList<SoundEntry> Entries => _entries;

    /// <summary>Gets the number of sounds.</summary>
    internal int Count => _entries.Count;

    /// <summary>Resolves a sound identifier.</summary>
    /// <param name="soundId">The identifier.</param>
    /// <param name="sound">The sound, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the collection has the identifier.</returns>
    internal bool TryGet(uint soundId, [NotNullWhen(true)] out SoundEntry? sound)
    {
        return _byId.TryGetValue(soundId, out sound);
    }

    /// <summary>
    /// Registers the data of every sound in the blob store as a range of the stream, in the order of the file; sounds with equal content share
    /// one blob. A sound whose identifier repeats an earlier one is not registered.
    /// </summary>
    /// <param name="store">The blob store of the presentation.</param>
    /// <param name="openSource">Opens a new readable, seekable stream over the stream the collection was read from.</param>
    /// <returns>The blob id of each sound, by sound identifier.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> or <paramref name="openSource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    /// <exception cref="IOException">The stream cannot be opened or is shorter than a range.</exception>
    internal IReadOnlyList<RegisteredSound> RegisterBlobs(BlobStore store, Func<Stream> openSource)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(openSource);
        var registered = new List<RegisteredSound>(_byId.Count);
        foreach (SoundEntry entry in _entries)
        {
            if (_byId.TryGetValue(entry.SoundId, out SoundEntry? first) && ReferenceEquals(first, entry))
            {
                registered.Add(new RegisteredSound(entry.SoundId, entry.Register(store, openSource)));
            }
        }

        return registered;
    }
}

/// <summary>Reads the <c>SoundCollectionContainer</c> into a <see cref="SoundCollection"/> (FR-PPT-230).</summary>
internal static class SoundCollectionReader
{
    /// <summary>The size of a <c>SoundCollectionAtom</c> in bytes.</summary>
    internal const int CollectionAtomLength = 4;

    /// <summary>The <c>recInstance</c> of the <c>CString</c> that holds the name of a sound.</summary>
    internal const ushort NameInstance = 0;

    /// <summary>The <c>recInstance</c> of the <c>CString</c> that holds the extension of a sound.</summary>
    internal const ushort ExtensionInstance = 1;

    /// <summary>The <c>recInstance</c> of the <c>CString</c> that holds the sound identifier as decimal text.</summary>
    internal const ushort IdInstance = 2;

    /// <summary>Reads the sound collection of the document container.</summary>
    /// <param name="reader">The reader the collection came from.</param>
    /// <param name="collection">The <c>SoundCollectionContainer</c>.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <returns>The collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The collection exceeds a record limit.</exception>
    internal static SoundCollection Read(RecordReader reader, in RecordEntry collection, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(reporter);
        uint seed = 0;
        bool hasSeed = false;
        var entries = new List<SoundEntry>();
        var byId = new Dictionary<uint, SoundEntry>();
        foreach (RecordEntry child in reader.Children(collection))
        {
            switch (child.Header.Type)
            {
                case (ushort)RecordType.SoundCollectionAtom:
                    if (!hasSeed && reader.TryGetBody(child, CollectionAtomLength, out ReadOnlySequence<byte> body))
                    {
                        seed = DocumentReports.ReadUInt32(body, 0);
                        hasSeed = true;
                    }

                    break;
                case (ushort)RecordType.Sound when child.Header.IsContainer:
                    if (TryReadSound(reader, child, entries.Count, reporter, out SoundEntry? sound))
                    {
                        entries.Add(sound);
                        if (!byId.TryAdd(sound.SoundId, sound))
                        {
                            DocumentReports.Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, child.Offset, "duplicate sound id");
                        }
                    }

                    break;
                default:
                    break;
            }
        }

        return new SoundCollection(seed, hasSeed, entries, byId);
    }

    private static bool TryReadSound(RecordReader reader, in RecordEntry container, int ordinal, DiagnosticsReporter reporter, [NotNullWhen(true)] out SoundEntry? sound)
    {
        sound = null;
        string name = string.Empty;
        string extension = string.Empty;
        uint? id = null;
        PayloadRange? data = null;
        foreach (RecordEntry child in reader.Children(container))
        {
            switch (child.Header.Type)
            {
                case CStringAtom.RecordTypeValue:
                    switch (child.Header.Instance)
                    {
                        case NameInstance:
                            name = CStringAtom.Read(reader, child, out _);
                            break;
                        case ExtensionInstance:
                            extension = CStringAtom.Read(reader, child, out _);
                            break;
                        case IdInstance:
                            if (CStringAtom.TryParseDecimal(CStringAtom.Read(reader, child, out _), out uint parsed))
                            {
                                id = parsed;
                            }

                            break;
                        default:
                            break;
                    }

                    break;
                case (ushort)RecordType.SoundDataBlob when data is null:
                    data = new PayloadRange(PayloadKind.Sound, child.Header.Type, child.Header.Instance, child.Offset, child.BodyOffset, child.BodyLength);
                    break;
                default:
                    break;
            }
        }

        if (id is null && container.Header.Instance != 0)
        {
            id = container.Header.Instance;
            DocumentReports.Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, container.Offset, "sound id taken from recInstance");
        }

        if (id is not uint soundId || data is not { Length: > 0 } range)
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.RecordLengthExceedsItsParent, container.Offset, "sound without an identifier or data");
            return false;
        }

        sound = new SoundEntry(soundId, name, extension, range, container.Offset, ordinal);
        return true;
    }
}
