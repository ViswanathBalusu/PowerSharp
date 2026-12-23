// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>The style of an embedded font blob: the <c>recInstance</c> of its <c>FontEmbedDataBlob</c> (FR-PPT-043).</summary>
internal enum EmbeddedFontStyle : byte
{
    /// <summary>Regular, <c>recInstance</c> 0.</summary>
    Regular = 0,

    /// <summary>Bold, <c>recInstance</c> 1.</summary>
    Bold = 1,

    /// <summary>Italic, <c>recInstance</c> 2.</summary>
    Italic = 2,

    /// <summary>Bold italic, <c>recInstance</c> 3.</summary>
    BoldItalic = 3,
}

/// <summary>
/// One <c>FontEmbedDataBlob</c> of a font, registered by its range in the <c>PowerPoint Document</c> stream and never decoded (FR-PPT-043,
/// FR-PPT-016): the embedded-font codecs of spec 12 read the bytes when someone asks for the font.
/// </summary>
/// <param name="Style">The style, from <c>recInstance</c>.</param>
/// <param name="Range">The body of the record as a range of its stream; a range of any size, unlike the 64 KiB threshold of <see cref="PayloadRange.TryCreate"/>.</param>
internal sealed record EmbeddedFontBlob(EmbeddedFontStyle Style, PayloadRange Range)
{
    /// <summary>Registers the range in the blob store without copying it; the store reads the range once to compute the id of its content.</summary>
    /// <param name="store">The blob store of the presentation.</param>
    /// <param name="openSource">Opens a new readable, seekable stream over the <c>PowerPoint Document</c> stream.</param>
    /// <returns>The id of the content.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> or <paramref name="openSource"/> is <see langword="null"/>.</exception>
    internal BlobId Register(BlobStore store, Func<Stream> openSource)
    {
        return Range.Register(store, openSource);
    }

    /// <summary>Registers the range in the blob store under an id the caller knows; nothing is read until someone opens the blob.</summary>
    /// <param name="store">The blob store of the presentation.</param>
    /// <param name="id">The SHA-256 id of the content, which the store trusts.</param>
    /// <param name="openSource">Opens a new readable, seekable stream over the <c>PowerPoint Document</c> stream.</param>
    /// <returns><paramref name="id"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> or <paramref name="openSource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> is <c>default(BlobId)</c>.</exception>
    internal BlobId Register(BlobStore store, BlobId id, Func<Stream> openSource)
    {
        return Range.Register(store, id, openSource);
    }
}

/// <summary>The blob id that <see cref="FontTable.RegisterEmbeddedFonts"/> gave to the embedded font of an entry.</summary>
/// <param name="FontIndex">The index of the font in the table.</param>
/// <param name="Style">The style of the blob.</param>
/// <param name="Blob">The id of the blob in the blob store.</param>
internal sealed record RegisteredEmbeddedFont(int FontIndex, EmbeddedFontStyle Style, BlobId Blob);

/// <summary>
/// One <c>FontEntityAtom</c> ([MS-PPT] <c>RT_FontEntityAtom</c> 0x0FB7, 68 bytes) with the embedded blobs that follow it (FR-PPT-042,
/// FR-PPT-043, FR-PPT-113).
/// </summary>
/// <remarks>
/// <para>
/// UNVERIFIED LAYOUT. The repository holds no copy of [MS-PPT]; the layout is read as: bytes 0 to 63 <c>lfFaceName</c> (32 UTF-16 code
/// units, ended by the first NUL), byte 64 <c>lfCharSet</c>, byte 65 the embedding flags (bit 0 <c>fEmbedSubsetted</c>), byte 66 the font-type
/// flags (bit 0 raster, bit 1 device, bit 2 TrueType, bit 3 <c>fNoFontSubstitution</c>), byte 67 <c>lfPitchAndFamily</c>. The record instance
/// is the index of the font in the collection. All offsets are constants of <see cref="FontTable"/> so that a correction is one edit.
/// </para>
/// </remarks>
internal sealed class FontEntry
{
    private readonly List<EmbeddedFontBlob> _embedded = [];

    internal FontEntry(
        int index,
        string faceName,
        byte charSet,
        byte embedFlags,
        byte typeFlags,
        byte pitchAndFamily,
        ushort recordInstance,
        long offset,
        bool fromCollection10)
    {
        Index = index;
        FaceName = faceName;
        CharSet = charSet;
        EmbedFlags = embedFlags;
        TypeFlags = typeFlags;
        PitchAndFamily = pitchAndFamily;
        RecordInstance = recordInstance;
        Offset = offset;
        FromCollection10 = fromCollection10;
    }

    /// <summary>Gets the index of the entry in the table: the value a <c>fontRef</c> of a text run names.</summary>
    internal int Index { get; }

    /// <summary>Gets <c>lfFaceName</c>: the typeface name, which may be empty.</summary>
    internal string FaceName { get; }

    /// <summary>Gets <c>lfCharSet</c>: the Windows character set value (0 ANSI, 1 default, 2 symbol, 128 Shift-JIS, 134 GB2312, and so on).</summary>
    internal byte CharSet { get; }

    /// <summary>Gets <c>lfPitchAndFamily</c> as stored: the low two bits are the pitch, the high four bits the family.</summary>
    internal byte PitchAndFamily { get; }

    /// <summary>Gets the pitch of <see cref="PitchAndFamily"/>: 0 default, 1 fixed, 2 variable.</summary>
    internal byte Pitch => (byte)(PitchAndFamily & 0x03);

    /// <summary>Gets the family of <see cref="PitchAndFamily"/>: 0x00 don't care, 0x10 roman, 0x20 swiss, 0x30 modern, 0x40 script, 0x50 decorative.</summary>
    internal byte Family => (byte)(PitchAndFamily & 0xF0);

    /// <summary>Gets the embedding flags byte as stored.</summary>
    internal byte EmbedFlags { get; }

    /// <summary>Gets the font-type flags byte as stored.</summary>
    internal byte TypeFlags { get; }

    /// <summary>Gets <c>fEmbedSubsetted</c>: the embedded font holds only the characters in use.</summary>
    internal bool EmbedSubsetted => (EmbedFlags & 0x01) != 0;

    /// <summary>Gets <c>fRasterFontType</c>.</summary>
    internal bool RasterFont => (TypeFlags & 0x01) != 0;

    /// <summary>Gets <c>fDeviceFontType</c>.</summary>
    internal bool DeviceFont => (TypeFlags & 0x02) != 0;

    /// <summary>Gets <c>fTrueTypeFontType</c>.</summary>
    internal bool TrueTypeFont => (TypeFlags & 0x04) != 0;

    /// <summary>Gets <c>fNoFontSubstitution</c>: the font must not be replaced when it is missing.</summary>
    internal bool NoFontSubstitution => (TypeFlags & 0x08) != 0;

    /// <summary>Gets the <c>recInstance</c> of the atom, which [MS-PPT] defines as the index of the font in its collection.</summary>
    internal ushort RecordInstance { get; }

    /// <summary>Gets the offset of the atom in the stream.</summary>
    internal long Offset { get; }

    /// <summary>Gets a value indicating whether the entry came from a <c>FontCollection10Container</c>, which extends the table.</summary>
    internal bool FromCollection10 { get; }

    /// <summary>Gets the embedded font blobs of the entry in the order of the file, at most one per style; none of them was read.</summary>
    internal IReadOnlyList<EmbeddedFontBlob> EmbeddedBlobs => _embedded;

    /// <summary>Finds the embedded blob of a style.</summary>
    /// <param name="style">The style.</param>
    /// <param name="blob">The blob, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the entry has a blob of the style.</returns>
    internal bool TryGetEmbedded(EmbeddedFontStyle style, out EmbeddedFontBlob? blob)
    {
        foreach (EmbeddedFontBlob candidate in _embedded)
        {
            if (candidate.Style == style)
            {
                blob = candidate;
                return true;
            }
        }

        blob = null;
        return false;
    }

    /// <summary>
    /// Gets the typeface the entry maps to, with the character set and the pitch and family as font-selection hints (FR-PPT-113). The
    /// hints are carried as stored, also when they are 0.
    /// </summary>
    /// <returns>The font reference.</returns>
    internal TextFont ToTextFont()
    {
        return new TextFont(FaceName, panose: null, pitchFamily: PitchAndFamily, charset: CharSet);
    }

    internal bool AddEmbedded(EmbeddedFontBlob blob)
    {
        if (TryGetEmbedded(blob.Style, out _))
        {
            return false;
        }

        _embedded.Add(blob);
        return true;
    }
}

/// <summary>
/// The font table of a presentation: the entries of the <c>FontCollectionContainer</c> in file order, extended by those of a
/// <c>FontCollection10Container</c> (FR-PPT-042), with the embedded-font blobs registered by range (FR-PPT-043) and the hints that
/// FR-PPT-113 carries to the mapped typefaces.
/// </summary>
/// <remarks>
/// <para>
/// The index of an entry is its position in the table: the entries of the first <c>FontCollectionContainer</c> keep the positions the file
/// gives them, and the entries of a <c>FontCollection10Container</c> follow them. <c>fontRef</c> of a text run is such an index
/// (<see cref="TryGet"/>, <see cref="GetTypeface"/>). A second <c>FontCollectionContainer</c> is ignored and reported as PS2206, a
/// <c>FontEntityAtom</c> shorter than 68 bytes is skipped with PS2204, and a <c>FontEmbedDataBlob</c> that follows no entity atom, has a
/// <c>recInstance</c> outside 0 to 3, repeats a style of its font or is empty is skipped with PS2204 or PS2206.
/// </para>
/// <para>
/// No blob is read or copied while the table is built: an <see cref="EmbeddedFontBlob"/> holds the offset and length of the body. The
/// offsets are those of the reader the collection came from, so for a document container that a decryptor handed over they are offsets in the
/// plaintext of that persist object, and the caller opens that plaintext in <see cref="RegisterEmbeddedFonts"/>. <see cref="FontEntry.FromCollection10"/>
/// records which collection a font came from.
/// </para>
/// </remarks>
internal sealed class FontTable
{
    /// <summary>The size of a <c>FontEntityAtom</c> in bytes (<c>recLen</c> 0x44).</summary>
    internal const int EntityAtomLength = 68;

    /// <summary>The name of the programmable tag of the document that holds the <c>FontCollection10Container</c>.</summary>
    internal const string Collection10TagName = "___PPT10";

    /// <summary>The number of UTF-16 code units of <c>lfFaceName</c>.</summary>
    internal const int FaceNameCharacters = 32;

    private const int CharSetOffset = 64;
    private const int EmbedFlagsOffset = 65;
    private const int TypeFlagsOffset = 66;
    private const int PitchAndFamilyOffset = 67;
    private const int MaxEmbeddedStyle = (int)EmbeddedFontStyle.BoldItalic;

    private readonly List<FontEntry> _entries = [];
    private bool _hasCollection;
    private bool _hasCollection10;

    /// <summary>Gets the entries in index order.</summary>
    internal IReadOnlyList<FontEntry> Entries => _entries;

    /// <summary>Gets the number of entries.</summary>
    internal int Count => _entries.Count;

    /// <summary>Gets the entry of an index, which is what a <c>fontRef</c> of a text run names.</summary>
    /// <param name="index">The index.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an index of the table.</exception>
    internal FontEntry this[int index] => _entries[index];

    /// <summary>Reads the font collections among the children of a container.</summary>
    /// <param name="reader">The reader the container came from.</param>
    /// <param name="parent">The environment container (<c>DocumentTextInfoContainer</c>) or the document container.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <returns>The table; empty when the container has no font collection.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The container exceeds a record limit.</exception>
    internal static FontTable Read(RecordReader reader, in RecordEntry parent, DiagnosticsReporter reporter)
    {
        var table = new FontTable();
        table.AddCollections(reader, parent, reporter);
        return table;
    }

    /// <summary>
    /// Adds the entries of the <c>FontCollectionContainer</c> (0x07D5) and of the <c>FontCollection10Container</c> (0x07D6) children of a
    /// container; the second kind extends the table (FR-PPT-042).
    /// </summary>
    /// <param name="reader">The reader the container came from.</param>
    /// <param name="parent">The environment container or the document container.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The container exceeds a record limit.</exception>
    internal void AddCollections(RecordReader reader, in RecordEntry parent, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(reporter);
        foreach (RecordEntry child in reader.Children(parent))
        {
            AddCollection(reader, child, reporter);
        }
    }

    /// <summary>
    /// Adds the entries of one record when it is a <c>FontCollectionContainer</c> (0x07D5) or a <c>FontCollection10Container</c> (0x07D6); any
    /// other record is ignored.
    /// </summary>
    /// <param name="reader">The reader the record came from.</param>
    /// <param name="record">A child of the environment container or of the document container.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The collection exceeds a record limit.</exception>
    internal void AddCollection(RecordReader reader, in RecordEntry record, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(reporter);
        if (!record.Header.IsContainer)
        {
            return;
        }

        switch (record.Header.Type)
        {
            case (ushort)RecordType.FontCollection:
                if (_hasCollection)
                {
                    DocumentReports.Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, record.Offset, "duplicate FontCollectionContainer");
                    break;
                }

                _hasCollection = true;
                ReadCollection(reader, record, fromCollection10: false, reporter);
                break;
            case (ushort)RecordType.FontCollection10:
                if (_hasCollection10)
                {
                    DocumentReports.Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, record.Offset, "duplicate FontCollection10Container");
                    break;
                }

                _hasCollection10 = true;
                ReadCollection(reader, record, fromCollection10: true, reporter);
                break;
            default:
                break;
        }
    }
    /// <summary>Gets the entry that a <c>fontRef</c> names.</summary>
    /// <param name="index">The index.</param>
    /// <param name="entry">The entry, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the index is in the table.</returns>
    internal bool TryGet(int index, out FontEntry? entry)
    {
        if ((uint)index < (uint)_entries.Count)
        {
            entry = _entries[index];
            return true;
        }

        entry = null;
        return false;
    }

    /// <summary>Finds the first entry whose face name is a name, compared without regard to case.</summary>
    /// <param name="faceName">The name.</param>
    /// <param name="entry">The entry, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the table has the name.</returns>
    internal bool TryFind(string faceName, out FontEntry? entry)
    {
        ArgumentNullException.ThrowIfNull(faceName);
        foreach (FontEntry candidate in _entries)
        {
            if (string.Equals(candidate.FaceName, faceName, StringComparison.OrdinalIgnoreCase))
            {
                entry = candidate;
                return true;
            }
        }

        entry = null;
        return false;
    }

    /// <summary>Gets the typeface that a <c>fontRef</c> maps to, with the hints of the entry (FR-PPT-113).</summary>
    /// <param name="index">The index.</param>
    /// <returns>The font reference, or <see langword="null"/> when the index is not in the table.</returns>
    internal TextFont? GetTypeface(int index)
    {
        return TryGet(index, out FontEntry? entry) ? entry!.ToTextFont() : null;
    }

    /// <summary>Gets the typeface of a <c>FontIndexRef10</c>, which counts the entries of the <c>FontCollection10Container</c> only.</summary>
    /// <param name="index">The index in that collection.</param>
    /// <returns>The typeface, or <see langword="null"/> when the file has no such entry.</returns>
    internal TextFont? GetTypeface10(int index)
    {
        foreach (FontEntry entry in _entries)
        {
            if (entry.FromCollection10 && index-- == 0)
            {
                return entry.ToTextFont();
            }
        }

        return null;
    }

    /// <summary>
    /// Registers the embedded font blobs of every entry in the blob store as ranges of the stream, in the order of the table and of the file.
    /// The store reads each range once to compute the id of its content and keeps nothing in memory (FR-PPT-043, FR-PPT-016).
    /// </summary>
    /// <param name="store">The blob store of the presentation.</param>
    /// <param name="openSource">Opens a new readable, seekable stream over the stream the table was read from.</param>
    /// <returns>The ids of the registered blobs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> or <paramref name="openSource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    /// <exception cref="IOException">The stream cannot be opened or is shorter than a range.</exception>
    internal IReadOnlyList<RegisteredEmbeddedFont> RegisterEmbeddedFonts(BlobStore store, Func<Stream> openSource)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(openSource);
        var registered = new List<RegisteredEmbeddedFont>();
        foreach (FontEntry entry in _entries)
        {
            foreach (EmbeddedFontBlob blob in entry.EmbeddedBlobs)
            {
                registered.Add(new RegisteredEmbeddedFont(entry.Index, blob.Style, blob.Register(store, openSource)));
            }
        }

        return registered;
    }

    private void ReadCollection(RecordReader reader, in RecordEntry collection, bool fromCollection10, DiagnosticsReporter reporter)
    {
        FontEntry? current = null;
        foreach (RecordEntry child in reader.Children(collection))
        {
            switch (child.Header.Type)
            {
                case (ushort)RecordType.FontEntityAtom:
                    current = ReadEntity(reader, child, fromCollection10);
                    break;
                case (ushort)RecordType.FontEmbedDataBlob:
                    ReadEmbedded(child, current, reporter);
                    break;
                default:
                    break;
            }
        }
    }

    private FontEntry? ReadEntity(RecordReader reader, in RecordEntry record, bool fromCollection10)
    {
        if (!reader.TryGetBody(record, EntityAtomLength, out ReadOnlySequence<byte> body))
        {
            return null;
        }

        _ = reader.CheckVersionAndInstance(record, 0);
        Span<byte> data = stackalloc byte[EntityAtomLength];
        body.Slice(0, EntityAtomLength).CopyTo(data);
        var entry = new FontEntry(
            _entries.Count,
            ReadFaceName(data),
            data[CharSetOffset],
            data[EmbedFlagsOffset],
            data[TypeFlagsOffset],
            data[PitchAndFamilyOffset],
            record.Header.Instance,
            record.Offset,
            fromCollection10);
        _entries.Add(entry);
        return entry;
    }

    // lfFaceName: 32 UTF-16 code units up to the first NUL; a name that fills all 32 has no terminator.
    private static string ReadFaceName(ReadOnlySpan<byte> data)
    {
        int length = 0;
        while (length < FaceNameCharacters && BinaryPrimitives.ReadUInt16LittleEndian(data[(length * 2)..]) != 0)
        {
            length++;
        }

        return Encoding.Unicode.GetString(data[..(length * 2)]);
    }

    private static void ReadEmbedded(in RecordEntry record, FontEntry? current, DiagnosticsReporter reporter)
    {
        if (current is null)
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.RecordLengthExceedsItsParent, record.Offset, "FontEmbedDataBlob without a FontEntityAtom");
            return;
        }

        if (record.Header.Instance > MaxEmbeddedStyle)
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, record.Offset, "FontEmbedDataBlob style");
            return;
        }

        if (record.BodyLength == 0)
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.RecordLengthExceedsItsParent, record.Offset, "FontEmbedDataBlob empty");
            return;
        }

        var style = (EmbeddedFontStyle)record.Header.Instance;
        var range = new PayloadRange(
            PayloadKind.FontData,
            record.Header.Type,
            record.Header.Instance,
            record.Offset,
            record.BodyOffset,
            record.BodyLength);
        if (!current.AddEmbedded(new EmbeddedFontBlob(style, range)))
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, record.Offset, "duplicate FontEmbedDataBlob style");
        }
    }
}
