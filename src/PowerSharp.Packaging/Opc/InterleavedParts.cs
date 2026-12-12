// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// One ZIP item that is a piece of an interleaved part: the item name is <c>&lt;part&gt;/[n].piece</c> or <c>&lt;part&gt;/[n].last.piece</c>
/// (ECMA-376-2:2021 clause 9.1.3 and annex C; FR-PKG-189).
/// </summary>
/// <param name="EntryIndex">The index of the entry in the central directory.</param>
/// <param name="Part">The name of the part that the piece belongs to; <c>default</c> when <paramref name="IsContentTypes"/> is set.</param>
/// <param name="IsContentTypes">Whether the pieces are those of the content-types stream <c>[Content_Types].xml</c>, which is not a part.</param>
/// <param name="Number">The number <c>n</c> of the piece; a number that does not fit an <see cref="int"/> is the greatest <see cref="int"/>.</param>
/// <param name="IsLast">Whether the item is spelled <c>[n].last.piece</c>.</param>
internal readonly record struct PieceItem(int EntryIndex, PartName Part, bool IsContentTypes, int Number, bool IsLast);

/// <summary>An interleaved part that is complete: its pieces in numeric order and the size they add up to (FR-PKG-189).</summary>
internal sealed class InterleavedPart
{
    public InterleavedPart(PartName name, ImmutableArray<ZipEntryInfo> pieces, long length)
    {
        Name = name;
        Pieces = pieces;
        Length = length;
    }

    /// <summary>Gets the name of the part.</summary>
    public PartName Name { get; }

    /// <summary>Gets the entries of the pieces, from piece 0 to the last piece.</summary>
    public ImmutableArray<ZipEntryInfo> Pieces { get; }

    /// <summary>Gets the sum of the declared sizes of the pieces, which is the greatest <see cref="long"/> when it would not fit.</summary>
    public long Length { get; }
}

/// <summary>
/// Interleaved parts (ECMA-376-2:2021 clause 9.1.3; FR-PKG-189): a part that a ZIP archive stores as several items, the pieces
/// <c>&lt;part&gt;/[0].piece</c>, <c>&lt;part&gt;/[1].piece</c> and so on, ending with <c>&lt;part&gt;/[n].last.piece</c>.
/// </summary>
/// <remarks>
/// <para>
/// A part is reassembled, in the numeric order of its pieces and wherever the pieces are in the central directory, only when the pieces 0 to
/// <c>n</c> are all present once and exactly one of them is the last piece and has the number <c>n</c>. Otherwise the part is ignored, as are all
/// its pieces, and PS0637 is reported once for the part (spec 06 section 4.8). The reassembled part takes the place of its piece 0 in the package
/// order, and its content is the pieces one after another, read on demand like the content of any other part. Writers never interleave
/// (FR-PKG-189), so nothing here writes.
/// </para>
/// <para>
/// The OPC growth hint (FR-PKG-190) is padding that a writer puts into the extra field of a local file header (header id 0xA220, then the signature
/// 0xA028, the initial padding value and the padding) so that an item can grow without moving the items after it. It is ignored on read, because the
/// reader looks at the length of the extra field of a local header and nothing in it (FR-PKG-005), and the central directory reader skips the
/// extra fields that it does not know; and it is never written, because the ZIP writer writes no extra field into a local header but the Zip64
/// one. The tests of this task pin both.
/// </para>
/// <para>
/// Choices where the specification is silent: the suffixes <c>.piece</c> and <c>.last.piece</c> and the part name before the slash are compared
/// without regard to the case of ASCII letters, as part names are; the number is any run of ASCII digits, so <c>[00]</c> and <c>[0]</c> are the same
/// number and the second of them is a duplicate; an item that has a non-empty folder part that is not a part name is no piece (it is an invalid
/// name, PS0613); a part that a plain item and pieces both provide, or whose name clashes with another part as FR-PKG-106 says, is ignored
/// with PS0612 or PS0621 and the plain items win, since pieces are resolved after all plain items; interleaved relationships parts and an
/// interleaved content-types stream are not reassembled and are ignored with PS0637.
/// </para>
/// </remarks>
internal static class InterleavedParts
{
    private const string PieceSuffix = "].piece";
    private const string LastPieceSuffix = "].last.piece";

    /// <summary>
    /// Tells whether the name of a ZIP item is the name of a piece: a folder that is a part name (or the content-types stream), a slash, and
    /// <c>[n].piece</c> or <c>[n].last.piece</c> with a number of decimal digits.
    /// </summary>
    /// <param name="itemName">The decoded item name.</param>
    /// <param name="entryIndex">The index of the entry, which is kept in the result.</param>
    /// <param name="piece">The piece, or <c>default</c> when the name is not a piece name.</param>
    /// <returns><see langword="true"/> when the name is a piece name.</returns>
    public static bool TryParse(string itemName, int entryIndex, out PieceItem piece)
    {
        piece = default;
        int slash = itemName.LastIndexOf('/');
        if (slash <= 0)
        {
            return false;
        }

        ReadOnlySpan<char> segment = itemName.AsSpan(slash + 1);
        if (segment.Length < 2 + PieceSuffix.Length || segment[0] != '[')
        {
            return false;
        }

        int digits = 0;
        long number = 0;
        while (1 + digits < segment.Length && char.IsAsciiDigit(segment[1 + digits]))
        {
            number = Math.Min((number * 10) + (segment[1 + digits] - '0'), int.MaxValue);
            digits++;
        }

        if (digits == 0)
        {
            return false;
        }

        ReadOnlySpan<char> rest = segment[(1 + digits)..];
        bool isLast;
        if (EqualsIgnoringAsciiCase(rest, PieceSuffix))
        {
            isLast = false;
        }
        else if (EqualsIgnoringAsciiCase(rest, LastPieceSuffix))
        {
            isLast = true;
        }
        else
        {
            return false;
        }

        string folder = itemName[..slash];
        if (ZipPartMapper.IsContentTypesItem(folder))
        {
            piece = new PieceItem(entryIndex, default, IsContentTypes: true, (int)number, isLast);
            return true;
        }

        if (!PartName.TryFromZipItemName(folder, out PartName name, out _))
        {
            return false;
        }

        piece = new PieceItem(entryIndex, name, IsContentTypes: false, (int)number, isLast);
        return true;
    }

    /// <summary>
    /// Groups the pieces by part, reassembles the parts that are complete (FR-PKG-189) and reports the others with PS0637 (or PS0612 and PS0621 for
    /// a clash of names). A part that is complete takes the verdict <see cref="ZipItemKind.Part"/> at the position of its piece 0 in
    /// <paramref name="mappings"/>; every other piece keeps <see cref="ZipItemKind.PieceItem"/> and is no part.
    /// </summary>
    /// <param name="pieces">The pieces, in central directory order.</param>
    /// <param name="entries">The entries of the central directory.</param>
    /// <param name="validity">The verdicts for the entries; a piece that cannot be read makes its part incomplete. <see langword="null"/> when every entry can be read.</param>
    /// <param name="mappings">The verdicts of the mapping, which receive the representative of every reassembled part.</param>
    /// <param name="tree">The part names in use; the reassembled names are added to it.</param>
    /// <param name="scope">The operation scope: diagnostics and cancellation.</param>
    /// <returns>The reassembled parts by the index of the entry of their piece 0.</returns>
    public static Dictionary<int, InterleavedPart> Resolve(
        List<PieceItem> pieces,
        ImmutableArray<ZipEntryInfo> entries,
        ZipEntryValidity? validity,
        ZipItemMapping[] mappings,
        ZipPartMapper.PartTree tree,
        OperationScope scope)
    {
        var result = new Dictionary<int, InterleavedPart>();
        if (pieces.Count == 0)
        {
            return result;
        }

        CancellationCheckpoint checkpoint = scope.Budget.CreateCheckpoint();
        var groups = new List<List<PieceItem>>();
        var byName = new Dictionary<PartName, int>();
        int contentTypesGroup = -1;
        foreach (PieceItem piece in pieces)
        {
            checkpoint.Tick();
            int group;
            if (piece.IsContentTypes)
            {
                if (contentTypesGroup < 0)
                {
                    contentTypesGroup = groups.Count;
                    groups.Add([]);
                }

                group = contentTypesGroup;
            }
            else if (!byName.TryGetValue(piece.Part, out group))
            {
                group = groups.Count;
                byName.Add(piece.Part, group);
                groups.Add([]);
            }

            groups[group].Add(piece);
        }

        foreach (List<PieceItem> group in groups)
        {
            checkpoint.Tick();
            PieceItem first = group[0];
            string display = first.IsContentTypes ? ZipPartMapper.ContentTypesItemName : first.Part.Value;
            var location = new DiagnosticLocation(PartName: MessageText.Sanitize(display), ByteOffset: entries[first.EntryIndex].CentralHeaderOffset);
            if (first.IsContentTypes || first.Part.IsRelationshipsPart || !TryOrder(group, validity, out PieceItem[]? ordered))
            {
                scope.Diagnostics.Report(DiagnosticDescriptors.InvalidInterleavedPart, location);
                continue;
            }

            ZipItemKind verdict = tree.Classify(first.Part.Value);
            if (verdict != ZipItemKind.Part)
            {
                scope.Diagnostics.Report(verdict == ZipItemKind.DuplicateName ? DiagnosticDescriptors.DuplicatePartName : DiagnosticDescriptors.PartNamePrefixConflict, location);
                continue;
            }

            tree.Add(first.Part.Value);
            ImmutableArray<ZipEntryInfo>.Builder items = ImmutableArray.CreateBuilder<ZipEntryInfo>(ordered.Length);
            long length = 0;
            foreach (PieceItem piece in ordered)
            {
                ZipEntryInfo entry = entries[piece.EntryIndex];
                items.Add(entry);
                length = entry.UncompressedSize > long.MaxValue - length ? long.MaxValue : length + entry.UncompressedSize;
            }

            mappings[ordered[0].EntryIndex] = new ZipItemMapping(ZipItemKind.Part, first.Part, PartNameError.None);
            result.Add(ordered[0].EntryIndex, new InterleavedPart(first.Part, items.MoveToImmutable(), length));
        }

        return result;
    }

    // The pieces are complete when their numbers are 0 to n with no gap and no repeat, exactly one of them is a last piece, and that is piece n.
    private static bool TryOrder(List<PieceItem> group, ZipEntryValidity? validity, out PieceItem[] ordered)
    {
        ordered = [.. group];
        Array.Sort(ordered, static (a, b) => a.Number != b.Number ? a.Number.CompareTo(b.Number) : a.EntryIndex.CompareTo(b.EntryIndex));
        for (int i = 0; i < ordered.Length; i++)
        {
            PieceItem piece = ordered[i];
            if (piece.Number != i || piece.IsLast != (i == ordered.Length - 1) || (validity is not null && !validity.Entries[piece.EntryIndex].IsReadable))
            {
                return false;
            }
        }

        return true;
    }

    private static bool EqualsIgnoringAsciiCase(ReadOnlySpan<char> text, string lowerCase)
    {
        if (text.Length != lowerCase.Length)
        {
            return false;
        }

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is >= 'A' and <= 'Z')
            {
                c = (char)(c + ('a' - 'A'));
            }

            if (c != lowerCase[i])
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// The content of a part that the package stores as interleaved pieces: the pieces one after another (FR-PKG-189). Nothing is held in memory,
/// and every open reads the pieces again.
/// </summary>
internal sealed class InterleavedContent : PartContent
{
    private readonly OpcPackage _package;
    private readonly InterleavedPart _part;

    public InterleavedContent(OpcPackage package, InterleavedPart part)
    {
        _package = package;
        _part = part;
    }

    /// <summary>Gets the interleaved part, whose pieces tell the stored size and the methods without opening the content (FR-PKG-460).</summary>
    public InterleavedPart Part => _part;

    /// <inheritdoc/>
    public override long? Length => _part.Length;

    /// <inheritdoc/>
    public override Stream OpenRead()
    {
        return _package.OpenInterleaved(_part);
    }
}

/// <summary>
/// A forward-only stream over the decompressed bytes of several entries, one after another: the content of an interleaved part. A piece is
/// opened when the bytes before it have been read, and closed when its bytes have been read.
/// </summary>
internal sealed class PieceChainStream : Stream
{
    private readonly ImmutableArray<ZipEntryInfo> _pieces;
    private readonly Func<ZipEntryInfo, Stream> _open;
    private Stream? _current;
    private int _next;

    /// <summary>Initializes the stream and opens the first piece.</summary>
    /// <param name="pieces">The entries, in the order of their bytes; at least one.</param>
    /// <param name="open">Opens the decompressed bytes of an entry; the stream disposes what it gets.</param>
    public PieceChainStream(ImmutableArray<ZipEntryInfo> pieces, Func<ZipEntryInfo, Stream> open)
    {
        _pieces = pieces;
        _open = open;
        _current = open(pieces[0]);
        _next = 1;
    }

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        if (buffer.IsEmpty)
        {
            return 0;
        }

        while (_current is not null)
        {
            int read = _current.Read(buffer);
            if (read > 0)
            {
                return read;
            }

            _current.Dispose();
            _current = _next < _pieces.Length ? _open(_pieces[_next++]) : null;
        }

        return 0;
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _current?.Dispose();
            _current = null;
            _next = _pieces.Length;
        }

        base.Dispose(disposing);
    }
}
