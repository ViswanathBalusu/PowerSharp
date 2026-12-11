// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Ppt.Records;

/// <summary>The kind of payload that a payload-bearing record holds (FR-PPT-016).</summary>
internal enum PayloadKind : byte
{
    /// <summary>The bytes of a picture: an <c>OfficeArtBlip*</c> record of [MS-ODRAW] (record types 0xF018 to 0xF117).</summary>
    Blip = 0,

    /// <summary>The bytes of a sound: <c>RT_SoundDataBlob</c>.</summary>
    Sound = 1,

    /// <summary>
    /// A compound file that is stored as it is or ZLIB-compressed: <c>ExOleObjStg</c>, <c>VbaProjectStg</c> and <c>ExControlStg</c>, which
    /// share the record type <c>RT_ExternalOleObjectStg</c>.
    /// </summary>
    Storage = 2,

    /// <summary>The bytes of an embedded font: <c>RT_FontEmbedDataBlob</c>.</summary>
    FontData = 3,

    /// <summary>The bytes of a binary tag: <c>RT_BinaryTagDataBlob</c>.</summary>
    BinaryTagData = 4,
}

/// <summary>
/// The body of a payload-bearing record as a range of its source stream (FR-PPT-016): the bytes stay where they are, and the blob store
/// holds the range, not a copy, so loading a presentation allocates nothing for pictures, sounds, OLE storages, fonts or binary tags.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TryCreate"/> finds the records that qualify: the type must be one of the payload-bearing types, and the body must be larger
/// than <see cref="MinimumLength"/> (64 KiB). Smaller payloads are not ranges; the caller reads them with the rest of the record, which costs
/// at most 64 KiB each. The length is the length that lies inside the parent (<see cref="RecordEntry.BodyLength"/>), never the stated
/// <c>recLen</c> of a damaged record, so a range never reaches beyond the stream (FR-PPT-431).
/// </para>
/// <para>
/// The offsets are relative to the stream the <see cref="RecordReader"/> read: the <c>PowerPoint Document</c> stream for sounds, storages,
/// fonts and binary tags, and either that stream or the <c>Pictures</c> stream for blips. The caller therefore passes the factory of the
/// right stream to <see cref="Register(BlobStore, Func{Stream})"/>, for example the <c>OpenRead</c> method of the stream entry of the
/// compound file; the store opens a new stream for every read and disposes it.
/// </para>
/// <para>
/// A blob id is the SHA-256 digest of the content, so <see cref="Register(BlobStore, Func{Stream})"/> streams the range through the hash once
/// and keeps nothing: memory and temporary-file counters of the store stay at zero, and the bytes are counted as <c>PackageRange</c> reads
/// (<see cref="BlobStoreMetrics"/>). A caller that already knows the digest uses <see cref="Register(BlobStore, BlobId, Func{Stream})"/>,
/// which reads nothing. The payload is decoded only when someone opens the blob.
/// </para>
/// </remarks>
/// <param name="Kind">The kind of payload.</param>
/// <param name="Type">The <c>recType</c> of the record.</param>
/// <param name="Instance">The <c>recInstance</c> of the record, which tells for example the picture format or the compression of a storage.</param>
/// <param name="HeaderOffset">The offset of the record header from the start of the stream.</param>
/// <param name="Offset">The offset of the first body byte from the start of the stream.</param>
/// <param name="Length">The number of body bytes that lie inside the parent.</param>
internal readonly record struct PayloadRange(PayloadKind Kind, ushort Type, ushort Instance, long HeaderOffset, long Offset, long Length)
{
    /// <summary>The length above which the body of a payload-bearing record is a range: 64 KiB. A body of exactly this length is copied.</summary>
    internal const long MinimumLength = 64 * 1024;

    // [MS-ODRAW] 2.2.23: the OfficeArtBlip records have the record types 0xF018 + the BLIP type, which is at most 0xFF.
    private const ushort FirstBlipType = 0xF018;
    private const ushort LastBlipType = 0xF117;

    /// <summary>Gets the offset after the last body byte.</summary>
    internal long EndOffset => Offset + Length;

    /// <summary>Tells whether a record type is one of the payload-bearing types of FR-PPT-016.</summary>
    /// <param name="recordType">The <c>recType</c> of a record.</param>
    /// <param name="kind">The kind of payload; meaningful only when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when a record of this type carries a payload.</returns>
    internal static bool TryGetKind(ushort recordType, out PayloadKind kind)
    {
        switch (recordType)
        {
            case (ushort)RecordType.SoundDataBlob:
                kind = PayloadKind.Sound;
                return true;
            case (ushort)RecordType.ExternalOleObjectStg:
                kind = PayloadKind.Storage;
                return true;
            case (ushort)RecordType.FontEmbedDataBlob:
                kind = PayloadKind.FontData;
                return true;
            case (ushort)RecordType.BinaryTagDataBlob:
                kind = PayloadKind.BinaryTagData;
                return true;
            case >= FirstBlipType and <= LastBlipType:
                kind = PayloadKind.Blip;
                return true;
            default:
                kind = default;
                return false;
        }
    }

    /// <summary>
    /// Makes the range of a record that carries a payload larger than <see cref="MinimumLength"/> (FR-PPT-016).
    /// </summary>
    /// <param name="record">A record returned by a walk of a <see cref="RecordReader"/>.</param>
    /// <param name="range">The range, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the record is payload-bearing and its body is larger than <see cref="MinimumLength"/>; otherwise the
    /// caller reads the body in memory (a small payload) or the record is no payload at all.
    /// </returns>
    internal static bool TryCreate(in RecordEntry record, out PayloadRange range)
    {
        if (record.BodyLength > MinimumLength && TryGetKind(record.Header.Type, out PayloadKind kind))
        {
            range = new PayloadRange(kind, record.Header.Type, record.Header.Instance, record.Offset, record.BodyOffset, record.BodyLength);
            return true;
        }

        range = default;
        return false;
    }

    /// <summary>
    /// Registers the range in a blob store without copying it, reading the range once to compute the id of its content (a SHA-256 digest).
    /// </summary>
    /// <param name="store">The blob store of the presentation.</param>
    /// <param name="openSource">
    /// Opens a new readable, seekable stream over the whole stream that <see cref="Offset"/> refers to. The store calls it for every read
    /// and disposes the stream it returned, so it must be safe to call from several threads.
    /// </param>
    /// <returns>The id of the content; the same id as before when the store already had it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> or <paramref name="openSource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    /// <exception cref="IOException">The source cannot be opened or is shorter than the range.</exception>
    internal BlobId Register(BlobStore store, Func<Stream> openSource)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(openSource);
        return store.AddRange(openSource, Offset, Length);
    }

    /// <summary>Registers the range in a blob store under an id that the caller knows; nothing is read.</summary>
    /// <param name="store">The blob store of the presentation.</param>
    /// <param name="id">The SHA-256 id of the content. The store trusts it.</param>
    /// <param name="openSource">Opens a new readable, seekable stream over the whole stream that <see cref="Offset"/> refers to.</param>
    /// <returns><paramref name="id"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> or <paramref name="openSource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> is <c>default(BlobId)</c>.</exception>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    internal BlobId Register(BlobStore store, BlobId id, Func<Stream> openSource)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(openSource);
        return store.AddRange(id, openSource, Offset, Length);
    }
}
