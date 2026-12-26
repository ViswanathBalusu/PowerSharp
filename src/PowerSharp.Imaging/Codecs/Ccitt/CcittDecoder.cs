// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Ccitt;

/// <summary>How reading one row with <see cref="CcittDecoder.ReadRow"/> ended.</summary>
internal enum CcittRowStatus
{
    /// <summary>The row was decoded and is complete.</summary>
    Row = 0,

    /// <summary>
    /// There are no more rows: the row limit is reached, an end-of-block marker (RTC) was read, or the data is used up. The row buffer is
    /// untouched. <see cref="CcittDecoder.EndReason"/> says which.
    /// </summary>
    EndOfData = 1,

    /// <summary>
    /// The row is damaged (<see cref="CcittDecoder.Damage"/> says how). The row buffer holds the pixels decoded before the damage and white
    /// after them; the caller replaces it, for example with the previous row (FR-IMG-349). The decoder moved to the next EOL when the stream
    /// has EOLs, or to the end of the data when it has none (the next call then returns <see cref="EndOfData"/>).
    /// </summary>
    Damaged = 2,

    /// <summary>
    /// The data ends inside the row. The row buffer holds the pixels decoded so far and white after them; the next call returns
    /// <see cref="EndOfData"/>.
    /// </summary>
    Truncated = 3,

    /// <summary>
    /// The row uses the extension of ITU-T T.6 section 2.2.4 (the uncompressed mode, or a reserved extension code), which is not decoded
    /// (PS1404 for the caller to report). The row buffer holds the pixels decoded before the extension code and white after them;
    /// <see cref="CcittDecoder.DamageBitPosition"/> is the position of the code, and the next call returns <see cref="EndOfData"/> with
    /// <see cref="CcittEndReason.UnsupportedExtension"/>, since the data cannot be followed past the extension.
    /// </summary>
    UnsupportedExtension = 4,
}

/// <summary>Why a <see cref="CcittDecoder"/> stopped returning rows.</summary>
internal enum CcittEndReason
{
    /// <summary>It has not stopped.</summary>
    None = 0,

    /// <summary><see cref="CcittDecoderOptions.Rows"/> rows were read.</summary>
    RowLimit = 1,

    /// <summary>An end-of-block marker was read: RTC (consecutive EOLs) or, for Group 4, EOFB (two EOLs).</summary>
    EndOfBlock = 2,

    /// <summary>The data is used up (what is left is zero fill bits, or nothing).</summary>
    EndOfData = 3,

    /// <summary>The data uses the uncompressed-mode extension (<see cref="CcittRowStatus.UnsupportedExtension"/>).</summary>
    UnsupportedExtension = 4,
}

/// <summary>What was wrong with the last damaged row of a <see cref="CcittDecoder"/>.</summary>
internal enum CcittDamage
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>The bits are no code of the table of the current colour.</summary>
    InvalidCode = 1,

    /// <summary>A run reaches past the width of the row.</summary>
    RowTooLong = 2,

    /// <summary>An EOL (or fill bits) comes before the row is as wide as <see cref="CcittDecoderOptions.Columns"/>.</summary>
    RowTooShort = 3,

    /// <summary>An EOL is required before the row (<see cref="CcittDecoderOptions.EndOfLine"/>) and there is none.</summary>
    MissingEol = 4,
}

/// <summary>
/// The parameters of a CCITT stream for <see cref="CcittDecoder"/>, with the meaning of the ISO 32000-2 section 7.4.6
/// <c>CCITTFaxDecode</c> filter parameters of the same names (FR-IMG-345 to FR-IMG-347) and the defaults that the filter has.
/// </summary>
/// <param name="K">Negative: Group 4 (T.6); 0: Group 3 one-dimensional (T.4 MH); positive: Group 3 mixed one- and two-dimensional (T.4 MR).</param>
/// <param name="Columns">The width of a row in pixels, at least 1.</param>
/// <param name="Rows">The number of rows to read; 0 reads until the end of the data or of the block.</param>
/// <param name="EncodedByteAlign">True when every row starts on a byte boundary (after its EOL and tag bit, if it has them).</param>
/// <param name="EndOfLine">True when an EOL must come before every row (Group 3; ignored for Group 4); false accepts one but does not need one.</param>
/// <param name="EndOfBlock">True when RTC ends the Group 3 data; false reads exactly <paramref name="Rows"/> rows. A Group 4 stream always ends at its EOFB.</param>
/// <param name="ByteAlignedRowsWithoutEol">True for modified Huffman rows (TIFF compression 2): each row starts on a byte boundary and no EOL or RTC exists.</param>
/// <param name="LeastSignificantBitFirst">True when the bits of each byte are read from the least significant end (TIFF FillOrder 2).</param>
internal readonly record struct CcittDecoderOptions(
    int K = 0,
    int Columns = 1728,
    int Rows = 0,
    bool EncodedByteAlign = false,
    bool EndOfLine = false,
    bool EndOfBlock = true,
    bool ByteAlignedRowsWithoutEol = false,
    bool LeastSignificantBitFirst = false);

/// <summary>
/// Decodes the rows of a bare CCITT stream, one row at a time, into a row buffer of one bit per pixel (1 = black, most significant bit
/// first, bits past the width zero). It decodes the one-dimensional modes (K = 0, ITU-T T.4 modified Huffman): the run lengths of
/// alternating white and black runs of each row (<see cref="CcittCodes.TryReadRun"/>), the EOL before a row with its fill bits, RTC,
/// <see cref="CcittDecoderOptions.EncodedByteAlign"/> and rows without EOL (FR-IMG-345 to FR-IMG-347), and the two-dimensional modes:
/// Group 3 mixed rows (K &gt; 0, T.4 MR) and Group 4 (K &lt; 0, T.6 MMR) through <see cref="CcittTwoDimensional"/>.
/// </summary>
/// <remarks>
/// <para>
/// Row start. With <see cref="CcittDecoderOptions.EndOfLine"/> an EOL, with any number of fill zero bits before it, must stand before every
/// row (<see cref="CcittDamage.MissingEol"/> otherwise); without it an EOL is accepted but not needed. When the rows are byte aligned and the
/// EOL is optional, the reader moves to the next byte boundary first and an EOL is looked for there; a stream that pads <i>before</i> its
/// EOLs to make them end on a byte boundary (TIFF Group3Options bit 2) needs <see cref="CcittDecoderOptions.EndOfLine"/> set, because a
/// byte-aligned row that starts with a run of 1792 or more white pixels cannot be told from fill bits and an EOL. After an EOL the reader
/// moves to a byte boundary when rows are aligned. An EOL straight after an EOL ends the block (RTC, when
/// <see cref="CcittDecoderOptions.EndOfBlock"/>); so does an EOL with nothing after it, and a rest of zero bits is the end of the data.
/// </para>
/// <para>
/// Rows. A row is a white run first (it may be 0 pixels), then black, then white and so on, until the runs add up to the width. Runs
/// beyond the width (<see cref="CcittDamage.RowTooLong"/>), an EOL before the width is reached (<see cref="CcittDamage.RowTooShort"/>) and
/// codes that are none (<see cref="CcittDamage.InvalidCode"/>) damage the row. The decoder then looks for the next EOL, so that the next
/// row can be read, when the stream has EOLs (<see cref="CcittDecoderOptions.EndOfLine"/> or one was seen); without any EOL there is no
/// way to find the next row and the rest of the data is dropped. Data that ends inside a row gives <see cref="CcittRowStatus.Truncated"/>.
/// What to do with damaged rows (repair from the previous row, count them against <c>DamagedRowsBeforeError</c>, report PS1402) is the
/// caller's decision (FR-IMG-349).
/// </para>
/// <para>
/// Group 3 two-dimensional (K &gt; 0). Every row starts with the tag bit that follows its EOL (1: a one-dimensional row, 0: a
/// two-dimensional row coded against the row before); a stream without EOLs has the tag bit alone before each row. RTC is six EOLs with
/// their tag bits. With <see cref="CcittDecoderOptions.EncodedByteAlign"/> the first EOL tells where the fill bits are. When it ends on a
/// byte boundary they stand before every EOL, and the row follows its tag bit at once (measured: Ghostscript writes aligned rows of a PDF
/// file and libtiff those of TIFF Group3Options bit 2 this way); otherwise the reader moves to a byte boundary after the tag bit. Ghostscript leaves out the tag bit where it leaves out the EOL,
/// and codes every K-th row one-dimensionally; a first row without an EOL that starts with the bit 0 is such a stream, because the first row
/// is one-dimensional and would have the tag bit 1.
/// A damaged row leaves the reference line as it was, which is what the caller's repair from the previous row gives (FR-IMG-349).
/// </para>
/// <para>
/// Group 4 (K &lt; 0). T.6 has no EOLs and no tag bits, but a PDF file may have an EOL before every row when it says so with
/// <see cref="CcittDecoderOptions.EndOfLine"/> (Ghostscript writes them); they are skipped when the first row has one. Every row is coded against the row before it, the first against an imaginary white
/// line, and any other EOL at the start of a row is the first half of EOFB, which ends the data (without checking <see cref="CcittDecoderOptions.EndOfBlock"/>,
/// since T.6 data can only continue after it with padding). With <see cref="CcittDecoderOptions.EncodedByteAlign"/> every row starts on a byte
/// boundary: the reader aligns before it looks for the EOL, except that a complete EOFB (24 bits) is found at any position, because a row
/// may start with a mode of four zeros after seven padding bits, which looks like an EOL; so an EOFB cut short by the end of the data
/// behind aligned rows can come out as one more damaged row. Nothing tells where the next row starts after a damaged row, so the rest
/// of the data is dropped. The uncompressed-mode
/// extension of T.6 section 2.2.4 is not decoded (<see cref="CcittRowStatus.UnsupportedExtension"/>).
/// </para>
/// <para>
/// Bounds. The decoder never reads outside the data. Every call consumes at least one bit or ends the data, and every code consumes at
/// least one bit, so the work is linear in the size of the data whatever it contains. The one-dimensional modes allocate nothing; the
/// two-dimensional modes keep two lists of changing elements (the current and the reference line) that grow with the changes decoded and
/// so never beyond what the data holds. The caller supplies the row buffer, so it sizes the image against the limits before it allocates,
/// and it checks cancellation between rows. This is a <c>ref struct</c> over a <see cref="ReadOnlySpan{T}"/>: pass it by <c>ref</c> and
/// do not copy it.
/// </para>
/// </remarks>
internal ref struct CcittDecoder
{
    // The one bit that ends an EOL comes after eleven zero bits (T.4 section 4.1.3).
    private const int EolZeroBits = CcittCodes.EolZeroBits;

    // EOFB, two EOLs (000000000001 000000000001), as the 24 bits that Peek returns.
    private const uint EofbBits = 0x001001;

    private readonly CcittDecoderOptions _options;

    private readonly int _rowBytes;

    // Rows without EOL exist for the one-dimensional mode only (TIFF compression 2).
    private readonly bool _withoutEol;

    private CcittBitReader _reader;

    private CcittChangingElements? _reference;

    private CcittChangingElements? _current;

    private int _rowsRead;

    private bool _eolSeen;

    private bool _finished;

    // Whether a stream with K > 0 has neither EOLs nor tag bits, so that K tells which rows are one-dimensional.
    private bool _withoutTags;

    // Whether the fill bits of aligned rows with K > 0 stand before the EOL only, so that nothing separates the tag bit from its row.
    private bool _fillBeforeEol;

    // Whether the row that starts next is one-dimensional (always for K = 0, the tag bit for K > 0).
    private bool _rowIs1D;

    /// <summary>Starts decoding at the first bit of <paramref name="data"/>.</summary>
    /// <param name="data">The encoded bytes; they must stay unchanged while the decoder is used.</param>
    /// <param name="options">The parameters of the stream.</param>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="CcittDecoderOptions.Columns"/> is below 1 or <see cref="CcittDecoderOptions.Rows"/> is negative.</exception>
    internal CcittDecoder(ReadOnlySpan<byte> data, CcittDecoderOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Columns, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(options.Rows);
        _options = options;
        _reader = new CcittBitReader(data, options.LeastSignificantBitFirst);
        _rowBytes = (int)(((long)options.Columns + 7) / 8);
        _withoutEol = options.ByteAlignedRowsWithoutEol && options.K == 0;

        // The reference line before the first row is the imaginary white line: no changing elements.
        _reference = options.K != 0 ? new CcittChangingElements() : null;
        _current = options.K != 0 ? new CcittChangingElements() : null;

        _rowsRead = 0;
        _eolSeen = false;
        _finished = false;
        _withoutTags = false;
        _fillBeforeEol = false;
        _rowIs1D = true;
        EndReason = CcittEndReason.None;
        Damage = CcittDamage.None;
        DamageBitPosition = 0;
    }

    /// <summary>Gets the number of bytes of a row buffer: <c>(Columns + 7) / 8</c>.</summary>
    internal readonly int RowBytes => _rowBytes;

    /// <summary>Gets the number of rows that were returned, damaged and truncated rows included.</summary>
    internal readonly int RowsRead => _rowsRead;

    /// <summary>Gets the index of the next bit to read in the data.</summary>
    internal readonly long BitPosition => _reader.Position;

    /// <summary>Gets why the decoder returns no more rows, or <see cref="CcittEndReason.None"/> while it does.</summary>
    internal CcittEndReason EndReason { get; private set; }

    /// <summary>Gets what was wrong with the last row that returned <see cref="CcittRowStatus.Damaged"/>.</summary>
    internal CcittDamage Damage { get; private set; }

    /// <summary>Gets the index of the bit where the last damage was detected, for diagnostics (divide by 8 for the byte offset).</summary>
    internal long DamageBitPosition { get; private set; }

    /// <summary>Sets the bits of a black run in a row buffer.</summary>
    /// <param name="row">The row buffer; the bits of the run must lie inside it.</param>
    /// <param name="start">The index of the first black pixel.</param>
    /// <param name="length">The number of black pixels; 0 sets nothing.</param>
    internal static void SetBlackRun(Span<byte> row, int start, int length)
    {
        if (length <= 0)
        {
            return;
        }

        int last = start + length - 1;
        int firstByte = start >> 3;
        int lastByte = last >> 3;
        int firstMask = 0xFF >> (start & 7);
        int lastMask = (0xFF << (7 - (last & 7))) & 0xFF;
        if (firstByte == lastByte)
        {
            row[firstByte] |= (byte)(firstMask & lastMask);
            return;
        }

        row[firstByte] |= (byte)firstMask;
        row.Slice(firstByte + 1, lastByte - firstByte - 1).Fill(0xFF);
        row[lastByte] |= (byte)lastMask;
    }

    /// <summary>Reads the next row.</summary>
    /// <param name="row">
    /// The buffer for the row, at least <see cref="RowBytes"/> long; its first <see cref="RowBytes"/> bytes are cleared and then hold the
    /// row (1 = black, most significant bit first). Not touched when the result is <see cref="CcittRowStatus.EndOfData"/>.
    /// </param>
    /// <returns>How the row ended.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is shorter than <see cref="RowBytes"/>.</exception>
    internal CcittRowStatus ReadRow(Span<byte> row)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(row.Length, _rowBytes);
        if (_finished)
        {
            return CcittRowStatus.EndOfData;
        }

        if (_options.Rows > 0 && _rowsRead >= _options.Rows)
        {
            return Finish(CcittEndReason.RowLimit);
        }

        long rowStart = _reader.Position;
        RowStart start = _options.K < 0 ? BeginGroup4Row() : BeginRow();
        if (start == RowStart.End)
        {
            return CcittRowStatus.EndOfData;
        }

        row = row[.._rowBytes];
        row.Clear();
        if (start == RowStart.MissingEol)
        {
            return FailRow(CcittDamage.MissingEol, rowStart);
        }

        return _rowIs1D ? DecodeRuns(row, rowStart) : DecodeTwoDimensional(row, rowStart);
    }

    private CcittRowStatus DecodeTwoDimensional(Span<byte> row, long rowStart)
    {
        CcittChangingElements reference = _reference!;
        CcittChangingElements current = _current!;
        CcittTwoDimensionalResult result = CcittTwoDimensional.DecodeRow(ref _reader, _options.Columns, reference, current, out int decoded);
        CcittTwoDimensional.Render(row, current, decoded);
        switch (result)
        {
            case CcittTwoDimensionalResult.Complete:
                _reference = current;
                _current = reference;
                _rowsRead++;
                return CcittRowStatus.Row;

            case CcittTwoDimensionalResult.Truncated:
                _ = _reader.TrySeek(_reader.BitLength);
                _rowsRead++;
                _ = Finish(CcittEndReason.EndOfData);
                return CcittRowStatus.Truncated;

            case CcittTwoDimensionalResult.UnsupportedExtension:
                DamageBitPosition = _reader.Position;
                _ = _reader.TrySeek(_reader.BitLength);
                _rowsRead++;
                _ = Finish(CcittEndReason.UnsupportedExtension);
                return CcittRowStatus.UnsupportedExtension;

            case CcittTwoDimensionalResult.RowTooLong:
                return FailRow(CcittDamage.RowTooLong, rowStart);

            case CcittTwoDimensionalResult.RowTooShort:
                return FailRow(CcittDamage.RowTooShort, rowStart);

            default:
                return FailRow(CcittDamage.InvalidCode, rowStart);
        }
    }

    private CcittRowStatus DecodeRuns(Span<byte> row, long rowStart)
    {
        int columns = _options.Columns;
        int position = 0;
        bool black = false;

        // Group 3 two-dimensional streams use the changing elements of this row as the reference line of the next one.
        CcittChangingElements? changes = _current;
        changes?.Clear();
        while (position < columns)
        {
            CcittCodeStatus status = CcittCodes.TryReadRun(ref _reader, black, columns - position, out int run);
            if (status == CcittCodeStatus.EndOfData)
            {
                _ = _reader.TrySeek(_reader.BitLength);
                _rowsRead++;
                _ = Finish(CcittEndReason.EndOfData);
                return CcittRowStatus.Truncated;
            }

            if (status != CcittCodeStatus.Ok)
            {
                return FailRow(Classify(black), rowStart);
            }

            if (black)
            {
                SetBlackRun(row, position, run);
            }

            position += run;
            black = !black;
            if (changes is not null && position < columns && !changes.Add(position))
            {
                return FailRow(CcittDamage.InvalidCode, rowStart);
            }
        }

        if (changes is not null)
        {
            _current = _reference;
            _reference = changes;
        }

        _rowsRead++;
        return CcittRowStatus.Row;
    }

    private CcittDamage Classify(bool black)
    {
        // The reader stands on the bits that are no code of the run table within the width of the row.
        if (_reader.Peek(EolZeroBits) == 0)
        {
            return CcittDamage.RowTooShort;
        }

        long at = _reader.Position;
        CcittCodeStatus unbounded = CcittCodes.TryReadRun(ref _reader, black, int.MaxValue, out _);
        _ = _reader.TrySeek(at);
        return unbounded == CcittCodeStatus.Ok ? CcittDamage.RowTooLong : CcittDamage.InvalidCode;
    }

    private CcittRowStatus FailRow(CcittDamage damage, long rowStart)
    {
        Damage = damage;
        DamageBitPosition = _reader.Position;
        _rowsRead++;
        if (_withoutEol || _options.K < 0 || !(_options.EndOfLine || _eolSeen) || !SeekNextEol())
        {
            // Without EOLs there is no telling where the next row starts; with them, none was found before the data ended.
            _ = _reader.TrySeek(_reader.BitLength);
        }
        else if (_reader.Position <= rowStart)
        {
            // Unreachable by the way the row start works; a decoder that always moves forward is easier to reason about than one that
            // is proven to.
            _ = _reader.TrySkip(1);
        }

        return CcittRowStatus.Damaged;
    }

    private RowStart BeginRow()
    {
        bool withoutEol = _withoutEol;
        if (_reader.IsAtEnd)
        {
            _ = Finish(CcittEndReason.EndOfData);
            return RowStart.End;
        }

        // The rows begin on a byte boundary, so the bits up to it are padding. (Rows with required EOLs pad before the EOL instead.)
        if (withoutEol || (_options.EncodedByteAlign && !_options.EndOfLine))
        {
            _ = _reader.AlignToByte();
        }

        long start = _reader.Position;
        long zeros = _reader.SkipZeroBits();
        if (_reader.IsAtEnd)
        {
            // Nothing but zero bits is left: padding, or fill at the end of the data.
            _ = Finish(CcittEndReason.EndOfData);
            return RowStart.End;
        }

        if (withoutEol || zeros < EolZeroBits)
        {
            _ = _reader.TrySeek(start);
            if (!withoutEol && _options.EndOfLine)
            {
                return RowStart.MissingEol;
            }

            // Without an EOL, a two-dimensional stream has the tag bit alone before the row, or none at all.
            _withoutTags |= _options.K > 0 && _rowsRead == 0 && _reader.Peek(1) == 0;
            if (_withoutTags)
            {
                _rowIs1D = _rowsRead % _options.K == 0;
                return RowStart.Data;
            }

            return ReadTagBit();
        }

        // An EOL: eleven or more zero bits and the one bit that ends them, then the tag bit of Group 3 two-dimensional streams.
        _ = _reader.TrySkip(1);
        if (!_eolSeen)
        {
            _fillBeforeEol = _options.K > 0 && _reader.Position % 8 == 0;
            _eolSeen = true;
        }

        if (ReadTagBit() == RowStart.End)
        {
            return RowStart.End;
        }

        if (_options.EncodedByteAlign && !_fillBeforeEol)
        {
            _ = _reader.AlignToByte();
        }

        return AfterEol();
    }

    // Reads the bit after the EOL that tells a one-dimensional row (1) from a two-dimensional one (0); K = 0 has none.
    private RowStart ReadTagBit()
    {
        if (_options.K <= 0)
        {
            _rowIs1D = true;
            return RowStart.Data;
        }

        if (!_reader.TryRead(1, out uint tag))
        {
            _ = Finish(CcittEndReason.EndOfData);
            return RowStart.End;
        }

        _rowIs1D = tag == 1;
        return RowStart.Data;
    }

    // Group 4: no EOLs and no tag bits. An EOL where a row should start is (the first half of) EOFB and ends the data.
    private RowStart BeginGroup4Row()
    {
        if (_reader.IsAtEnd)
        {
            _ = Finish(CcittEndReason.EndOfData);
            return RowStart.End;
        }

        // EOFB may follow the last row at once, whatever the alignment; a complete one is recognized wherever it stands.
        if (_reader.BitsRemaining >= 2 * CcittCodes.EolLength && _reader.Peek(2 * CcittCodes.EolLength) == EofbBits)
        {
            _ = _reader.TrySkip(2 * CcittCodes.EolLength);
            return EndOfBlock();
        }

        // An EOL before every row, with the fill bits that align the row before the EOL. Without one before the first row there is none:
        // seven padding bits and a mode of four zeros would look like it.
        if (_options.EndOfLine && (_rowsRead == 0 || _eolSeen) && TrySkipEol())
        {
            if (_reader.IsAtEnd || TrySkipEol())
            {
                return EndOfBlock();
            }

            _eolSeen = true;
            _rowIs1D = false;
            return RowStart.Data;
        }

        if (_options.EncodedByteAlign)
        {
            _ = _reader.AlignToByte();
        }

        long start = _reader.Position;
        long zeros = _reader.SkipZeroBits();
        if (_reader.IsAtEnd)
        {
            // Nothing but zero bits is left: padding, or fill at the end of the data.
            _ = Finish(CcittEndReason.EndOfData);
            return RowStart.End;
        }

        if (zeros < EolZeroBits)
        {
            _ = _reader.TrySeek(start);
            _rowIs1D = false;
            return RowStart.Data;
        }

        // An EOL, with or without the second EOL of EOFB, and fill bits: the block ends.
        _ = _reader.TrySkip(1);
        long afterEol = _reader.Position;
        long more = _reader.SkipZeroBits();
        if (more >= EolZeroBits && !_reader.IsAtEnd)
        {
            _ = _reader.TrySkip(1);
        }
        else
        {
            _ = _reader.TrySeek(afterEol);
        }

        return EndOfBlock();
    }

    // Moves past an EOL and the fill bits before it, or stays.
    private bool TrySkipEol()
    {
        long start = _reader.Position;
        if (_reader.SkipZeroBits() >= EolZeroBits && !_reader.IsAtEnd)
        {
            return _reader.TrySkip(1);
        }

        _ = _reader.TrySeek(start);
        return false;
    }

    private RowStart EndOfBlock()
    {
        _ = Finish(CcittEndReason.EndOfBlock);
        return RowStart.End;
    }

    private RowStart AfterEol()
    {
        long afterEol = _reader.Position;
        long zeros = _reader.SkipZeroBits();
        if (_reader.IsAtEnd)
        {
            _ = Finish(CcittEndReason.EndOfData);
            return RowStart.End;
        }

        if (zeros < EolZeroBits || !_options.EndOfBlock)
        {
            _ = _reader.TrySeek(afterEol);
            return RowStart.Data;
        }

        // An EOL straight after an EOL has no row between them: the RTC of T.4 section 4.1.4 (six EOLs, each with its tag bit in the
        // two-dimensional mode). Skip what is left of it.
        while (true)
        {
            _ = _reader.TrySkip(1);
            if (_options.K > 0)
            {
                _ = _reader.TrySkip(1);
            }

            long next = _reader.Position;
            zeros = _reader.SkipZeroBits();
            if (zeros < EolZeroBits || _reader.IsAtEnd)
            {
                _ = _reader.TrySeek(next);
                break;
            }
        }

        _ = Finish(CcittEndReason.EndOfBlock);
        return RowStart.End;
    }

    private bool SeekNextEol()
    {
        while (true)
        {
            long runStart = _reader.Position;
            long zeros = _reader.SkipZeroBits();
            if (_reader.IsAtEnd)
            {
                return false;
            }

            if (zeros >= EolZeroBits)
            {
                _ = _reader.TrySeek(runStart);
                return true;
            }

            _ = _reader.TrySkip(1);
        }
    }

    private CcittRowStatus Finish(CcittEndReason reason)
    {
        _finished = true;
        EndReason = reason;
        return CcittRowStatus.EndOfData;
    }

    private enum RowStart
    {
        Data = 0,
        End = 1,
        MissingEol = 2,
    }
}
