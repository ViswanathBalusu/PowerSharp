// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>The marker codes of ITU-T T.81 table B.1 that the parser knows. A marker is 0xFF followed by its code.</summary>
internal static class JpegMarker
{
    /// <summary>TEM: temporary private use, without a length.</summary>
    internal const byte Tem = 0x01;

    /// <summary>SOF0: baseline DCT, Huffman.</summary>
    internal const byte Sof0 = 0xC0;

    /// <summary>SOF1: extended sequential DCT, Huffman.</summary>
    internal const byte Sof1 = 0xC1;

    /// <summary>SOF2: progressive DCT, Huffman.</summary>
    internal const byte Sof2 = 0xC2;

    /// <summary>SOF3: lossless, Huffman.</summary>
    internal const byte Sof3 = 0xC3;

    /// <summary>DHT: define Huffman tables.</summary>
    internal const byte Dht = 0xC4;

    /// <summary>SOF5: differential sequential DCT, Huffman.</summary>
    internal const byte Sof5 = 0xC5;

    /// <summary>SOF6: differential progressive DCT, Huffman.</summary>
    internal const byte Sof6 = 0xC6;

    /// <summary>SOF7: differential lossless, Huffman.</summary>
    internal const byte Sof7 = 0xC7;

    /// <summary>JPG: reserved for JPEG extensions.</summary>
    internal const byte Jpg = 0xC8;

    /// <summary>SOF9: extended sequential DCT, arithmetic.</summary>
    internal const byte Sof9 = 0xC9;

    /// <summary>SOF10: progressive DCT, arithmetic.</summary>
    internal const byte Sof10 = 0xCA;

    /// <summary>SOF11: lossless, arithmetic.</summary>
    internal const byte Sof11 = 0xCB;

    /// <summary>DAC: define arithmetic coding conditioning.</summary>
    internal const byte Dac = 0xCC;

    /// <summary>SOF13: differential sequential DCT, arithmetic.</summary>
    internal const byte Sof13 = 0xCD;

    /// <summary>SOF14: differential progressive DCT, arithmetic.</summary>
    internal const byte Sof14 = 0xCE;

    /// <summary>SOF15: differential lossless, arithmetic.</summary>
    internal const byte Sof15 = 0xCF;

    /// <summary>RST0: the first restart marker; RST0 to RST7 are 0xD0 to 0xD7.</summary>
    internal const byte Rst0 = 0xD0;

    /// <summary>RST7: the last restart marker.</summary>
    internal const byte Rst7 = 0xD7;

    /// <summary>SOI: start of image.</summary>
    internal const byte Soi = 0xD8;

    /// <summary>EOI: end of image.</summary>
    internal const byte Eoi = 0xD9;

    /// <summary>SOS: start of scan.</summary>
    internal const byte Sos = 0xDA;

    /// <summary>DQT: define quantization tables.</summary>
    internal const byte Dqt = 0xDB;

    /// <summary>DNL: define number of lines.</summary>
    internal const byte Dnl = 0xDC;

    /// <summary>DRI: define restart interval.</summary>
    internal const byte Dri = 0xDD;

    /// <summary>DHP: define hierarchical progression.</summary>
    internal const byte Dhp = 0xDE;

    /// <summary>APP0: JFIF.</summary>
    internal const byte App0 = 0xE0;

    /// <summary>APP1: Exif and XMP.</summary>
    internal const byte App1 = 0xE1;

    /// <summary>APP2: ICC profile.</summary>
    internal const byte App2 = 0xE2;

    /// <summary>APP14: Adobe.</summary>
    internal const byte App14 = 0xEE;

    /// <summary>COM: comment.</summary>
    internal const byte Com = 0xFE;

    /// <summary>Tells whether a marker code starts a frame header: SOF0 to SOF15 except DHT, JPG and DAC.</summary>
    /// <param name="marker">The marker code.</param>
    /// <returns><see langword="true"/> for an SOFn marker.</returns>
    internal static bool IsStartOfFrame(byte marker)
    {
        return marker is >= Sof0 and <= Sof15 and not (Dht or Jpg or Dac);
    }

    /// <summary>Tells whether a marker has no length field and no segment: TEM, SOI, EOI and RST0 to RST7.</summary>
    /// <param name="marker">The marker code.</param>
    /// <returns><see langword="true"/> for a marker without a segment.</returns>
    internal static bool IsStandalone(byte marker)
    {
        return marker is Tem or Soi or Eoi or (>= Rst0 and <= Rst7);
    }
}

/// <summary>Why a <see cref="JpegMarkerReader"/> stopped delivering scans.</summary>
internal enum JpegReadEnd
{
    /// <summary>The reader still has data to read.</summary>
    None,

    /// <summary>The EOI marker was read; whatever follows it is ignored.</summary>
    Complete,

    /// <summary>The data ends before EOI, inside a segment or between two segments.</summary>
    Truncated,

    /// <summary>The structure is invalid after the frame header: a bad length, table or scan header. The rest of the data cannot be trusted.</summary>
    Corrupt,
}

/// <summary>
/// The arithmetic coding conditioning of a stream (DAC segments, ITU-T T.81 B.2.4.3): per table 0 to 3 the lower and upper bounds of the
/// DC conditioning and the AC conditioning threshold <c>Kx</c>, with the defaults of the standard. Kept for the arithmetic decoder.
/// </summary>
internal sealed class JpegArithmeticConditioning
{
    /// <summary>Gets the lower DC conditioning bound <c>L</c> of each of the four tables; 0 by default.</summary>
    internal byte[] DcLower { get; } = new byte[4];

    /// <summary>Gets the upper DC conditioning bound <c>U</c> of each of the four tables; 1 by default.</summary>
    internal byte[] DcUpper { get; } = [1, 1, 1, 1];

    /// <summary>Gets the AC conditioning threshold <c>Kx</c> of each of the four tables, 1 to 63; 5 by default.</summary>
    internal byte[] AcKx { get; } = [5, 5, 5, 5];
}

/// <summary>
/// Walks the marker structure of a JPEG stream held in memory (ITU-T T.81 annex B; FR-IMG-250): finds the markers through fill bytes,
/// reads and validates the frame header, the quantization and Huffman tables, the restart interval, the arithmetic conditioning and the
/// application and comment segments, skips unknown markers by their length, and delivers the scans with the entropy-coded data located.
/// It does no entropy decoding.
/// </summary>
/// <remarks>
/// <para>
/// The constructor checks SOI and reads up to and including the frame header (SOFn); it fails with <see cref="ImageDecodeException"/>
/// (PS1402) when the data is not a JPEG stream or ends or is invalid before the frame header, and with PS1404 for hierarchical streams
/// (DHP) and frames of 2 or more than 4 components. After that <see cref="TryReadScan"/> delivers the scans in stream order, until EOI,
/// the end of the data or a structure that cannot be followed (<see cref="End"/>, <see cref="EndReason"/>, <see cref="EndOffset"/>),
/// which keeps the scans already delivered usable (FR-IMG-193). It never throws on data that is damaged after the frame header.
/// </para>
/// <para>
/// <b>Markers.</b> A marker is 0xFF and a code that is neither 0x00 nor 0xFF; any number of 0xFF fill bytes may precede it. Bytes
/// between segments that are not a marker are skipped and recorded as damage (<see cref="DamageReason"/>), as libjpeg does. Markers
/// without a segment (TEM, SOI, RSTn) are skipped; the others carry a length (2 to 65,535, counting the length field) that is checked
/// against the remaining data before the segment is read, so a length never moves the reader past the end. Unknown markers, reserved
/// markers, JPGn and EXP are skipped by their length. DNL is skipped; a frame header with a height of 0 takes the height from the DNL
/// segment that follows the first scan, which the constructor looks for before it returns (FR-IMG-250), so <see cref="JpegFrame.Height"/>
/// is always at least 1.
/// </para>
/// <para>
/// <b>Tables.</b> Tables are kept per selector 0 to 3. A scan gets the tables in effect at its SOS marker (the table objects are
/// immutable); a later DQT or DHT segment replaces the slot for the scans after it. A scan whose components need a table that was never
/// defined ends the read as corrupt. Sequential frames need the DC and AC Huffman table of every component; a progressive DC scan with
/// <c>Ah = 0</c> needs the DC table, a DC refinement scan none, and an AC scan the AC table; arithmetic frames need no Huffman table.
/// </para>
/// <para>
/// <b>Scan headers.</b> Sequential scans are normalized to <c>Ss = 0, Se = 63, Ah = Al = 0</c>, whatever the file says, as decoders do.
/// Progressive scans are validated as annex G requires: <c>Ss = 0</c> needs <c>Se = 0</c>, an AC scan has one component and
/// <c>Ss ≤ Se ≤ 63</c>, <c>Al ≤ 13</c>, and a refinement scan has <c>Ah = Al + 1</c>. Interleaved scans have at most 4 components whose
/// sampling factors add up to at most 10. Scans are not counted against a limit; a decoder that wants one stops reading scans.
/// </para>
/// <para>
/// It is a <see langword="ref struct"/> over the input: its only allocations are the tables, the scan objects and the metadata, each
/// bounded by the file format (at most 8 tables of at most 64 or 256 entries, 4 components per scan) or by the limits of the request
/// (<see cref="JpegMetadata"/>). The work is linear in the input; cancellation is looked at every 1,024 segments.
/// </para>
/// </remarks>
internal ref struct JpegMarkerReader
{
    private const int LengthBytes = 2;
    private const int MarkerBytes = 2;
    private const int TableSlots = 4;
    private const int HuffmanCountBytes = 16;
    private const int CancellationInterval = 1024;
    private const int MaxInterleavedSamplingProduct = 10;
    private const int MaxProgressiveShift = 13;
    private const int MaxLosslessPredictor = 7;
    private const int LastCoefficient = 63;

    private readonly ReadOnlySpan<byte> _data;
    private readonly DecodeRequest _request;
    private readonly QuantizationTable?[] _quantization;
    private readonly HuffmanTable?[] _dcTables;
    private readonly HuffmanTable?[] _acTables;
    private int _position;
    private int _segments;
    private int _scanCount;
    private int _restartInterval;
    private JpegFrame? _frame;

    /// <summary>
    /// Checks the SOI marker and reads the segments up to the frame header (FR-IMG-250).
    /// </summary>
    /// <param name="data">The whole stream.</param>
    /// <param name="request">The request of the decode, which reports diagnostics and failures and whose limits apply to the metadata.</param>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="ImageDecodeException">
    /// The data does not start with SOI, or ends, or is invalid before the frame header, or has no frame header (PS1402); the stream is
    /// hierarchical or its frame has a number of components that is not 1, 3 or 4 (PS1404).
    /// </exception>
    internal JpegMarkerReader(ReadOnlySpan<byte> data, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _data = data;
        _request = request;
        _quantization = new QuantizationTable?[TableSlots];
        _dcTables = new HuffmanTable?[TableSlots];
        _acTables = new HuffmanTable?[TableSlots];
        _position = 0;
        _segments = 0;
        _scanCount = 0;
        _restartInterval = 0;
        _frame = null;
        Metadata = new JpegMetadata(request);
        ArithmeticConditioning = new JpegArithmeticConditioning();
        End = JpegReadEnd.None;
        EndReason = null;
        EndOffset = null;
        DamageReason = null;
        DamageOffset = null;

        if (data.Length < MarkerBytes || data[0] != 0xFF || data[1] != JpegMarker.Soi)
        {
            request.Fail(ImageFormat.Jpeg, "The data does not start with the SOI marker.", 0);
        }

        _position = MarkerBytes;
        if (!Advance(untilFrame: true, out _) || _frame is null)
        {
            request.Fail(ImageFormat.Jpeg, "The data has no frame header.", data.Length);
        }
    }

    /// <summary>Gets the validated frame header.</summary>
    internal readonly JpegFrame Frame => _frame!;

    /// <summary>Gets the application and comment data of the stream, which grows as <see cref="TryReadScan"/> reads further segments.</summary>
    internal JpegMetadata Metadata { get; }

    /// <summary>Gets the arithmetic coding conditioning that DAC segments set; the defaults without one.</summary>
    internal JpegArithmeticConditioning ArithmeticConditioning { get; }

    /// <summary>Gets why <see cref="TryReadScan"/> stopped delivering scans; <see cref="JpegReadEnd.None"/> while it has not.</summary>
    internal JpegReadEnd End { get; private set; }

    /// <summary>Gets what was wrong when <see cref="End"/> is <see cref="JpegReadEnd.Truncated"/> or <see cref="JpegReadEnd.Corrupt"/>, in one sentence; otherwise <see langword="null"/>.</summary>
    internal string? EndReason { get; private set; }

    /// <summary>Gets the byte offset where the reader stopped when <see cref="End"/> is <see cref="JpegReadEnd.Truncated"/> or <see cref="JpegReadEnd.Corrupt"/>; otherwise <see langword="null"/>.</summary>
    internal long? EndOffset { get; private set; }

    /// <summary>
    /// Gets the first irregularity that the reader skipped over without stopping (bytes between segments that are not a marker, a stray SOI),
    /// in one sentence; <see langword="null"/> when there was none. A decoder passes it to <c>DecodeContext.Damaged</c>.
    /// </summary>
    internal string? DamageReason { get; private set; }

    /// <summary>Gets the byte offset of <see cref="DamageReason"/>, or <see langword="null"/>.</summary>
    internal long? DamageOffset { get; private set; }

    /// <summary>Gets the byte offset of the next marker to read.</summary>
    internal readonly int Position => _position;

    /// <summary>Gets the number of scans delivered so far.</summary>
    internal readonly int ScanCount => _scanCount;

    /// <summary>Gets the restart interval in MCUs that is in effect now: that of the last DRI segment read, 0 for none.</summary>
    internal readonly int RestartInterval => _restartInterval;

    /// <summary>Gets the quantization table of a slot as defined so far.</summary>
    /// <param name="index">The slot, 0 to 3.</param>
    /// <returns>The table, or <see langword="null"/> when none was defined.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside 0 to 3.</exception>
    internal readonly QuantizationTable? GetQuantizationTable(int index)
    {
        return _quantization[index];
    }

    /// <summary>Gets a Huffman table of a slot as defined so far.</summary>
    /// <param name="isAc"><see langword="true"/> for the AC tables, <see langword="false"/> for the DC tables.</param>
    /// <param name="index">The slot, 0 to 3.</param>
    /// <returns>The table, or <see langword="null"/> when none was defined.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside 0 to 3.</exception>
    internal readonly HuffmanTable? GetHuffmanTable(bool isAc, int index)
    {
        return (isAc ? _acTables : _dcTables)[index];
    }

    /// <summary>
    /// Reads up to the next scan: the segments between the scans are consumed and their tables take effect, and the scan header is
    /// validated. The entropy-coded data of the scan is located, not decoded; the next call continues after it.
    /// </summary>
    /// <param name="scan">The scan, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> with a scan; <see langword="false"/> when the reader stopped, and <see cref="End"/> says why.</returns>
    internal bool TryReadScan(out JpegScan? scan)
    {
        return Advance(untilFrame: false, out scan);
    }

    /// <summary>
    /// Finds the end of an entropy-coded segment: the first marker after <paramref name="from"/> that is neither a stuffed zero byte
    /// (0xFF 0x00) nor a restart marker (T.81 B.1.1.2, F.1.2.3), including the fill bytes that precede that marker.
    /// </summary>
    /// <param name="data">The stream.</param>
    /// <param name="from">The offset of the first byte of entropy-coded data.</param>
    /// <returns>The offset of the first 0xFF of the marker that ends the data, or the length of the data when it holds no such marker (a trailing lone 0xFF is not counted).</returns>
    internal static int FindEntropyEnd(ReadOnlySpan<byte> data, int from)
    {
        int position = from;
        while (position < data.Length)
        {
            int next = data[position..].IndexOf((byte)0xFF);
            if (next < 0)
            {
                return data.Length;
            }

            position += next;
            int last = position;
            while (last + 1 < data.Length && data[last + 1] == 0xFF)
            {
                last++;
            }

            if (last + 1 >= data.Length)
            {
                return position;
            }

            byte code = data[last + 1];
            if (code == 0 || (code >= JpegMarker.Rst0 && code <= JpegMarker.Rst7))
            {
                position = last + 2;
                continue;
            }

            return position;
        }

        return data.Length;
    }

    private bool Advance(bool untilFrame, out JpegScan? scan)
    {
        scan = null;
        while (End == JpegReadEnd.None)
        {
            if (++_segments % CancellationInterval == 0)
            {
                _request.CancellationToken.ThrowIfCancellationRequested();
            }

            if (!TryFindMarker(_position, out int markerOffset, out byte marker, out bool skipped))
            {
                if (skipped)
                {
                    NoteDamage("Bytes outside any segment were skipped.", _position);
                }

                return Reject(JpegReadEnd.Truncated, "The data ends before the EOI marker.", _data.Length);
            }

            if (skipped)
            {
                NoteDamage("Bytes outside any segment were skipped.", _position);
            }

            int afterMarker = markerOffset + MarkerBytes;
            if (marker == JpegMarker.Eoi)
            {
                _position = afterMarker;
                if (_frame is null)
                {
                    return Reject(JpegReadEnd.Corrupt, "The EOI marker comes before any frame header.", markerOffset);
                }

                Finish(JpegReadEnd.Complete, null, null);
                return false;
            }

            if (JpegMarker.IsStandalone(marker))
            {
                _position = afterMarker;
                if (marker == JpegMarker.Soi)
                {
                    NoteDamage("A second SOI marker is skipped.", markerOffset);
                }

                continue;
            }

            if (marker == JpegMarker.Dhp)
            {
                _request.FailUnsupported(ImageFormat.Jpeg, "Hierarchical JPEG streams are not supported.", markerOffset);
            }

            if (afterMarker + LengthBytes > _data.Length)
            {
                return Reject(JpegReadEnd.Truncated, "The data ends inside a segment header.", _data.Length);
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(_data[afterMarker..]);
            if (length < LengthBytes)
            {
                return Reject(JpegReadEnd.Corrupt, "A segment declares a length below 2.", afterMarker);
            }

            if (length > _data.Length - afterMarker)
            {
                return Reject(JpegReadEnd.Truncated, "The data ends inside a segment.", _data.Length);
            }

            ReadOnlySpan<byte> body = _data.Slice(afterMarker + LengthBytes, length - LengthBytes);
            int next = afterMarker + length;
            bool ok;
            if (JpegMarker.IsStartOfFrame(marker))
            {
                ok = ReadFrameHeader(marker, body, markerOffset, next);
                if (ok && untilFrame)
                {
                    return true;
                }
            }
            else if (marker == JpegMarker.Sos)
            {
                // Before the frame header ReadScanHeader rejects the scan, which fails the decode.
                ok = ReadScanHeader(body, markerOffset, next, out scan);
                if (ok)
                {
                    return true;
                }
            }
            else
            {
                _position = next;
                ok = ReadOther(marker, body, markerOffset);
            }

            if (!ok)
            {
                return false;
            }
        }

        scan = null;
        return false;
    }

    private bool ReadOther(byte marker, ReadOnlySpan<byte> body, int markerOffset)
    {
        switch (marker)
        {
            case JpegMarker.Dqt:
                return ReadQuantizationTables(body, markerOffset);
            case JpegMarker.Dht:
                return ReadHuffmanTables(body, markerOffset);
            case JpegMarker.Dri:
                if (body.Length != 2)
                {
                    return Reject(JpegReadEnd.Corrupt, "A DRI segment does not have 2 bytes of data.", markerOffset);
                }

                _restartInterval = BinaryPrimitives.ReadUInt16BigEndian(body);
                return true;
            case JpegMarker.Dac:
                return ReadArithmeticConditioning(body, markerOffset);
            case JpegMarker.Dnl:
                return body.Length == 2 || Reject(JpegReadEnd.Corrupt, "A DNL segment does not have 2 bytes of data.", markerOffset);
            case >= JpegMarker.App0 and <= 0xEF:
            case JpegMarker.Com:
                Metadata.ReadSegment(marker, body, markerOffset);
                return true;
            default:
                // Unknown, reserved, JPGn and EXP segments: skipped by their length.
                return true;
        }
    }

    private bool ReadQuantizationTables(ReadOnlySpan<byte> body, int markerOffset)
    {
        Span<ushort> values = stackalloc ushort[JpegZigzag.BlockLength];
        while (!body.IsEmpty)
        {
            int precisionCode = body[0] >> 4;
            int slot = body[0] & 15;
            if (precisionCode > 1 || slot >= TableSlots)
            {
                return Reject(JpegReadEnd.Corrupt, "A DQT segment names a precision or a table that does not exist.", markerOffset);
            }

            int valueBytes = precisionCode == 0 ? 1 : 2;
            int tableBytes = 1 + (JpegZigzag.BlockLength * valueBytes);
            if (body.Length < tableBytes)
            {
                return Reject(JpegReadEnd.Corrupt, "A DQT segment ends inside a table.", markerOffset);
            }

            for (int i = 0; i < JpegZigzag.BlockLength; i++)
            {
                values[i] = valueBytes == 1 ? body[1 + i] : BinaryPrimitives.ReadUInt16BigEndian(body[(1 + (2 * i))..]);
            }

            _quantization[slot] = new QuantizationTable(precisionCode == 0 ? 8 : 16, values);
            body = body[tableBytes..];
        }

        return true;
    }

    private bool ReadHuffmanTables(ReadOnlySpan<byte> body, int markerOffset)
    {
        while (!body.IsEmpty)
        {
            if (body.Length < 1 + HuffmanCountBytes)
            {
                return Reject(JpegReadEnd.Corrupt, "A DHT segment ends inside a table header.", markerOffset);
            }

            int tableClass = body[0] >> 4;
            int slot = body[0] & 15;
            if (tableClass > 1 || slot >= TableSlots)
            {
                return Reject(JpegReadEnd.Corrupt, "A DHT segment names a table class or a table that does not exist.", markerOffset);
            }

            ReadOnlySpan<byte> counts = body.Slice(1, HuffmanCountBytes);
            int total = 0;
            foreach (byte count in counts)
            {
                total += count;
            }

            if (total > HuffmanTable.MaxSymbols || body.Length < 1 + HuffmanCountBytes + total)
            {
                return Reject(JpegReadEnd.Corrupt, "A DHT segment has more symbols than the table or the segment can hold.", markerOffset);
            }

            ReadOnlySpan<byte> symbols = body.Slice(1 + HuffmanCountBytes, total);
            bool isAc = tableClass == 1;
            if (!HuffmanTable.TryCreate(counts, symbols, isAc ? HuffmanTable.MaxAcSymbol : HuffmanTable.MaxDcSymbol, out HuffmanTable? table, out string? problem))
            {
                return Reject(JpegReadEnd.Corrupt, problem, markerOffset);
            }

            (isAc ? _acTables : _dcTables)[slot] = table;
            body = body[(1 + HuffmanCountBytes + total)..];
        }

        return true;
    }

    private bool ReadArithmeticConditioning(ReadOnlySpan<byte> body, int markerOffset)
    {
        if (body.Length % 2 != 0)
        {
            return Reject(JpegReadEnd.Corrupt, "A DAC segment does not hold whole table entries.", markerOffset);
        }

        for (int i = 0; i < body.Length; i += 2)
        {
            int tableClass = body[i] >> 4;
            int slot = body[i] & 15;
            byte value = body[i + 1];
            if (tableClass > 1 || slot >= TableSlots)
            {
                return Reject(JpegReadEnd.Corrupt, "A DAC segment names a table class or a table that does not exist.", markerOffset);
            }

            if (tableClass == 0)
            {
                int lower = value & 15;
                int upper = value >> 4;
                if (lower > upper)
                {
                    return Reject(JpegReadEnd.Corrupt, "A DAC segment has a lower DC bound above the upper bound.", markerOffset);
                }

                ArithmeticConditioning.DcLower[slot] = (byte)lower;
                ArithmeticConditioning.DcUpper[slot] = (byte)upper;
            }
            else
            {
                if (value is < 1 or > LastCoefficient)
                {
                    return Reject(JpegReadEnd.Corrupt, "A DAC segment has an AC threshold outside 1 to 63.", markerOffset);
                }

                ArithmeticConditioning.AcKx[slot] = value;
            }
        }

        return true;
    }

    private bool ReadFrameHeader(byte marker, ReadOnlySpan<byte> body, int markerOffset, int next)
    {
        if (_frame is not null)
        {
            return Reject(JpegReadEnd.Corrupt, "The data has a second frame header.", markerOffset);
        }

        if (body.Length < 6)
        {
            return Reject(JpegReadEnd.Corrupt, "A frame header is shorter than 8 bytes.", markerOffset);
        }

        int precision = body[0];
        int height = BinaryPrimitives.ReadUInt16BigEndian(body[1..]);
        int width = BinaryPrimitives.ReadUInt16BigEndian(body[3..]);
        int count = body[5];
        if (count == 0 || body.Length != 6 + (3 * count))
        {
            return Reject(JpegReadEnd.Corrupt, "The length of a frame header does not match its component count.", markerOffset);
        }

        bool lossless = marker is JpegMarker.Sof3 or JpegMarker.Sof7 or JpegMarker.Sof11 or JpegMarker.Sof15;
        bool precisionValid = lossless ? precision is >= 2 and <= 16 : precision is 8 or 12;
        if (!precisionValid)
        {
            return Reject(JpegReadEnd.Corrupt, "A frame header has a sample precision that its process does not allow.", markerOffset + 4);
        }

        if (width == 0)
        {
            return Reject(JpegReadEnd.Corrupt, "A frame header has a width of 0.", markerOffset + 7);
        }

        if (count is not (1 or 3 or 4))
        {
            _request.FailUnsupported(ImageFormat.Jpeg, "Frames with this number of components are not supported; only 1, 3 and 4 are.", markerOffset);
        }

        ReadOnlySpan<byte> components = body[6..];
        for (int i = 0; i < count; i++)
        {
            int horizontal = components[(3 * i) + 1] >> 4;
            int vertical = components[(3 * i) + 1] & 15;
            if (horizontal is < 1 or > 4 || vertical is < 1 or > 4)
            {
                return Reject(JpegReadEnd.Corrupt, "A component has a sampling factor outside 1 to 4.", markerOffset);
            }

            if (!lossless && components[(3 * i) + 2] >= TableSlots)
            {
                return Reject(JpegReadEnd.Corrupt, "A component names a quantization table outside 0 to 3.", markerOffset);
            }
        }

        if (height == 0 && !TryFindDnlHeight(next, out height))
        {
            return Reject(JpegReadEnd.Corrupt, "A frame header has a height of 0 and no DNL segment follows the first scan.", markerOffset);
        }

        _frame = JpegFrame.Create(marker, precision, width, height, components);
        _position = next;
        return true;
    }

    private bool ReadScanHeader(ReadOnlySpan<byte> body, int markerOffset, int next, out JpegScan? scan)
    {
        scan = null;
        if (_frame is null)
        {
            return Reject(JpegReadEnd.Corrupt, "A scan comes before the frame header.", markerOffset);
        }

        JpegFrame frame = _frame;
        if (body.Length < 1)
        {
            return Reject(JpegReadEnd.Corrupt, "A scan header is empty.", markerOffset);
        }

        int count = body[0];
        if (count is < 1 or > 4 || count > frame.Components.Length || body.Length != 1 + (2 * count) + 3)
        {
            return Reject(JpegReadEnd.Corrupt, "A scan header has a component count that does not match its length or the frame.", markerOffset);
        }

        int spectralStart = body[1 + (2 * count)];
        int spectralEnd = body[2 + (2 * count)];
        int approximationHigh = body[3 + (2 * count)] >> 4;
        int approximationLow = body[3 + (2 * count)] & 15;
        if (!ValidateScanParameters(frame, count, spectralStart, spectralEnd, approximationHigh, approximationLow))
        {
            return Reject(JpegReadEnd.Corrupt, "A scan header has spectral selection or approximation values that its frame does not allow.", markerOffset);
        }

        if (frame.IsSequential)
        {
            spectralStart = 0;
            spectralEnd = LastCoefficient;
            approximationHigh = 0;
            approximationLow = 0;
        }

        // DC values are coded with Huffman codes in sequential and lossless scans and in progressive scans of the first DC pass; AC
        // values in sequential scans and progressive AC scans.
        bool needDc = !frame.IsArithmetic && (frame.IsLossless || frame.IsSequential || (spectralStart == 0 && approximationHigh == 0));
        bool needAc = !frame.IsArithmetic && !frame.IsLossless && (frame.IsSequential || spectralStart > 0);

        var scanComponents = new JpegScanComponent[count];
        int used = 0;
        int samplingProduct = 0;
        for (int i = 0; i < count; i++)
        {
            byte id = body[1 + (2 * i)];
            int dcSelector = body[2 + (2 * i)] >> 4;
            int acSelector = body[2 + (2 * i)] & 15;
            if (dcSelector >= TableSlots || acSelector >= TableSlots)
            {
                return Reject(JpegReadEnd.Corrupt, "A scan component names an entropy table outside 0 to 3.", markerOffset);
            }

            int index = FindComponent(frame, id, used);
            if (index < 0)
            {
                return Reject(JpegReadEnd.Corrupt, "A scan names a component that the frame does not have, or names it twice.", markerOffset);
            }

            used |= 1 << index;
            JpegComponent component = frame.Components[index];
            samplingProduct += component.HorizontalSampling * component.VerticalSampling;

            QuantizationTable? quantization = null;
            if (!frame.IsLossless)
            {
                quantization = _quantization[component.QuantizationTableIndex];
                if (quantization is null)
                {
                    return Reject(JpegReadEnd.Corrupt, "A scan uses a quantization table that was not defined.", markerOffset);
                }
            }

            HuffmanTable? dc = needDc ? _dcTables[dcSelector] : null;
            HuffmanTable? ac = needAc ? _acTables[acSelector] : null;
            if ((needDc && dc is null) || (needAc && ac is null))
            {
                return Reject(JpegReadEnd.Corrupt, "A scan uses a Huffman table that was not defined.", markerOffset);
            }

            scanComponents[i] = new JpegScanComponent(component, dcSelector, acSelector, dc, ac, quantization);
        }

        if (count > 1 && samplingProduct > MaxInterleavedSamplingProduct)
        {
            return Reject(JpegReadEnd.Corrupt, "An interleaved scan has more than 10 data units per MCU.", markerOffset);
        }

        int mcusPerLine;
        int mcusPerColumn;
        if (count > 1)
        {
            mcusPerLine = frame.McusPerLine;
            mcusPerColumn = frame.McusPerColumn;
        }
        else if (frame.IsLossless)
        {
            mcusPerLine = scanComponents[0].Component.Width;
            mcusPerColumn = scanComponents[0].Component.Height;
        }
        else
        {
            mcusPerLine = scanComponents[0].Component.BlocksPerLine;
            mcusPerColumn = scanComponents[0].Component.BlocksPerColumn;
        }

        int entropyEnd = FindEntropyEnd(_data, next);
        scan = new JpegScan(
            _scanCount,
            markerOffset,
            scanComponents,
            spectralStart,
            spectralEnd,
            approximationHigh,
            approximationLow,
            _restartInterval,
            mcusPerLine,
            mcusPerColumn,
            next,
            entropyEnd - next);
        _scanCount++;
        _position = entropyEnd;
        return true;
    }

    private static bool ValidateScanParameters(JpegFrame frame, int count, int spectralStart, int spectralEnd, int approximationHigh, int approximationLow)
    {
        if (frame.IsLossless)
        {
            return spectralStart <= MaxLosslessPredictor;
        }

        if (!frame.IsProgressive)
        {
            // Sequential scans carry no spectral selection or approximation; libjpeg warns and goes on, so the values are ignored.
            return true;
        }

        if (spectralStart > spectralEnd || spectralEnd > LastCoefficient || approximationLow > MaxProgressiveShift || approximationHigh > MaxProgressiveShift)
        {
            return false;
        }

        if (spectralStart == 0 && spectralEnd != 0)
        {
            return false;
        }

        if (spectralStart > 0 && count != 1)
        {
            return false;
        }

        return approximationHigh == 0 || approximationLow == approximationHigh - 1;
    }

    // The first component of the frame with this identifier that no earlier component of the scan took (libjpeg tolerates duplicate identifiers).
    private static int FindComponent(JpegFrame frame, byte id, int used)
    {
        ReadOnlySpan<JpegComponent> components = frame.Components;
        for (int i = 0; i < components.Length; i++)
        {
            if (components[i].Id == id && (used & (1 << i)) == 0)
            {
                return i;
            }
        }

        return -1;
    }

    // A frame header with a height of 0 takes it from the DNL segment that follows the first scan (T.81 B.2.5): walk the segments to the
    // first scan, skip its entropy-coded data and read the marker after it.
    private readonly bool TryFindDnlHeight(int from, out int height)
    {
        height = 0;
        int position = from;
        while (TryFindMarker(position, out int markerOffset, out byte marker, out _))
        {
            position = markerOffset + MarkerBytes;
            if (marker == JpegMarker.Eoi)
            {
                return false;
            }

            if (JpegMarker.IsStandalone(marker))
            {
                continue;
            }

            if (position + LengthBytes > _data.Length)
            {
                return false;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(_data[position..]);
            if (length < LengthBytes || length > _data.Length - position)
            {
                return false;
            }

            position += length;
            if (marker != JpegMarker.Sos)
            {
                continue;
            }

            int end = FindEntropyEnd(_data, position);
            if (!TryFindMarker(end, out int dnlOffset, out byte dnl, out _) || dnl != JpegMarker.Dnl)
            {
                return false;
            }

            int body = dnlOffset + MarkerBytes;
            if (body + 4 > _data.Length || BinaryPrimitives.ReadUInt16BigEndian(_data[body..]) != 4)
            {
                return false;
            }

            height = BinaryPrimitives.ReadUInt16BigEndian(_data[(body + 2)..]);
            return height > 0;
        }

        return false;
    }

    // Finds the next marker: skips bytes that are not 0xFF, stuffed zeros and fill bytes. The returned offset is that of the 0xFF
    // immediately before the marker code. skipped says that something other than fill bytes lay in the way.
    private readonly bool TryFindMarker(int from, out int markerOffset, out byte marker, out bool skipped)
    {
        markerOffset = 0;
        marker = 0;
        skipped = false;
        int position = from;
        while (position < _data.Length)
        {
            if (_data[position] != 0xFF)
            {
                skipped = true;
                int next = _data[position..].IndexOf((byte)0xFF);
                if (next < 0)
                {
                    return false;
                }

                position += next;
            }

            while (position + 1 < _data.Length && _data[position + 1] == 0xFF)
            {
                position++;
            }

            if (position + 1 >= _data.Length)
            {
                return false;
            }

            byte code = _data[position + 1];
            if (code == 0)
            {
                skipped = true;
                position += 2;
                continue;
            }

            markerOffset = position;
            marker = code;
            return true;
        }

        return false;
    }

    private void NoteDamage(string reason, long offset)
    {
        if (DamageReason is not null)
        {
            return;
        }

        DamageReason = reason;
        DamageOffset = offset;
    }

    // Before the frame header there is nothing to keep, so a problem fails the decode; afterwards it ends the read, and the scans that
    // were delivered stay usable.
    private bool Reject(JpegReadEnd end, string reason, long offset)
    {
        if (_frame is null)
        {
            _request.Fail(ImageFormat.Jpeg, reason, offset);
        }

        Finish(end, reason, offset);
        return false;
    }

    private void Finish(JpegReadEnd end, string? reason, long? offset)
    {
        End = end;
        EndReason = reason;
        EndOffset = offset;
        Metadata.Complete();
    }
}
