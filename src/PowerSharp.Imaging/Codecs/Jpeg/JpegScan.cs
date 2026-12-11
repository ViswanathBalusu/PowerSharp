// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// One component of a scan (ITU-T T.81 B.2.3): the frame component and the tables that were in effect when the scan began. Which tables
/// are present depends on the frame and the scan: Huffman scans carry the DC table where DC values are coded and the AC table where AC
/// values are coded (a progressive DC refinement scan carries neither, a lossless scan only the DC table); arithmetic scans carry no
/// Huffman table, and lossless frames no quantization table.
/// </summary>
/// <param name="Component">The frame component the scan codes.</param>
/// <param name="DcSelector">The DC entropy table selector <c>Tdj</c> of the scan header, 0 to 3.</param>
/// <param name="AcSelector">The AC entropy table selector <c>Taj</c> of the scan header, 0 to 3.</param>
/// <param name="DcTable">The DC Huffman table, or <see langword="null"/> when the scan does not code DC values with Huffman codes.</param>
/// <param name="AcTable">The AC Huffman table, or <see langword="null"/> when the scan does not code AC values with Huffman codes.</param>
/// <param name="Quantization">The quantization table of the component, or <see langword="null"/> for a lossless frame.</param>
internal readonly record struct JpegScanComponent(
    JpegComponent Component,
    int DcSelector,
    int AcSelector,
    HuffmanTable? DcTable,
    HuffmanTable? AcTable,
    QuantizationTable? Quantization);

/// <summary>
/// One scan of a JPEG stream: the validated scan header (SOS, ITU-T T.81 B.2.3), the tables and restart interval in effect, and where
/// the entropy-coded data is (FR-IMG-250). The entropy-coded segment runs from <see cref="EntropyOffset"/> for
/// <see cref="EntropyLength"/> bytes and holds byte-stuffed data with the restart markers inside it; it ends before the marker that
/// follows the scan (fill bytes before that marker are not part of it).
/// </summary>
internal sealed class JpegScan
{
    private readonly JpegScanComponent[] _components;

    /// <summary>Creates the scan.</summary>
    /// <param name="index">The number of the scan in the stream, from 0.</param>
    /// <param name="offset">The byte offset of the SOS marker.</param>
    /// <param name="components">The components of the scan in scan order.</param>
    /// <param name="spectralStart">The start of the spectral selection <c>Ss</c> (the predictor of a lossless scan).</param>
    /// <param name="spectralEnd">The end of the spectral selection <c>Se</c>.</param>
    /// <param name="approximationHigh">The previous successive approximation bit position <c>Ah</c>.</param>
    /// <param name="approximationLow">The point transform <c>Al</c>.</param>
    /// <param name="restartInterval">The restart interval in MCUs, 0 for none.</param>
    /// <param name="mcusPerLine">The MCUs of a row of the scan.</param>
    /// <param name="mcusPerColumn">The MCU rows of the scan.</param>
    /// <param name="entropyOffset">The byte offset of the first byte of entropy-coded data.</param>
    /// <param name="entropyLength">The number of bytes of entropy-coded data.</param>
    internal JpegScan(
        int index,
        long offset,
        JpegScanComponent[] components,
        int spectralStart,
        int spectralEnd,
        int approximationHigh,
        int approximationLow,
        int restartInterval,
        int mcusPerLine,
        int mcusPerColumn,
        int entropyOffset,
        int entropyLength)
    {
        ArgumentNullException.ThrowIfNull(components);
        Index = index;
        Offset = offset;
        _components = components;
        SpectralStart = spectralStart;
        SpectralEnd = spectralEnd;
        ApproximationHigh = approximationHigh;
        ApproximationLow = approximationLow;
        RestartInterval = restartInterval;
        McusPerLine = mcusPerLine;
        McusPerColumn = mcusPerColumn;
        EntropyOffset = entropyOffset;
        EntropyLength = entropyLength;
    }

    /// <summary>Gets the number of the scan in the stream, from 0.</summary>
    internal int Index { get; }

    /// <summary>Gets the byte offset of the SOS marker, for diagnostics.</summary>
    internal long Offset { get; }

    /// <summary>Gets the components of the scan in scan order: 1 to 4.</summary>
    internal ReadOnlySpan<JpegScanComponent> Components => _components;

    /// <summary>Gets a value that tells whether the scan interleaves several components, so that its unit is the MCU of the frame.</summary>
    internal bool IsInterleaved => _components.Length > 1;

    /// <summary>
    /// Gets the start of the spectral selection <c>Ss</c>, 0 to 63: 0 for sequential scans and progressive DC scans. For a lossless scan
    /// it is the predictor selection value, 0 to 7.
    /// </summary>
    internal int SpectralStart { get; }

    /// <summary>Gets the end of the spectral selection <c>Se</c>: 63 for sequential scans, 0 for progressive DC scans, 0 for lossless scans.</summary>
    internal int SpectralEnd { get; }

    /// <summary>Gets the successive approximation high bit position <c>Ah</c>: 0 for the first scan of a band and for sequential scans, otherwise <see cref="ApproximationLow"/> + 1.</summary>
    internal int ApproximationHigh { get; }

    /// <summary>Gets the successive approximation low bit position <c>Al</c> (the point transform of a lossless scan).</summary>
    internal int ApproximationLow { get; }

    /// <summary>Gets the restart interval in MCUs that was in effect at the scan (the last DRI segment), 0 for none.</summary>
    internal int RestartInterval { get; }

    /// <summary>Gets the MCUs of a row of the scan: for an interleaved scan the MCUs of the frame, for a scan of one component its blocks per line (its samples per line for a lossless frame).</summary>
    internal int McusPerLine { get; }

    /// <summary>Gets the MCU rows of the scan, counted like <see cref="McusPerLine"/>.</summary>
    internal int McusPerColumn { get; }

    /// <summary>Gets the byte offset of the first byte of entropy-coded data in the input.</summary>
    internal int EntropyOffset { get; }

    /// <summary>Gets the number of bytes of entropy-coded data: those present, which are fewer than the scan needs when the data is cut.</summary>
    internal int EntropyLength { get; }
}
