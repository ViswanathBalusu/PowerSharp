// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>The quantized coefficients of a frame.</summary>
internal sealed class JpegCoefficients : IDisposable
{
    /// <summary>Initializes the coefficients; the object owns the buffer.</summary>
    /// <param name="buffer">The coefficients in zigzag order.</param>
    /// <param name="quantization">The quantization table of each component, <see langword="null"/> for one that no scan coded.</param>
    /// <param name="damage">The first damage of the data.</param>
    internal JpegCoefficients(CoefficientBuffer buffer, QuantizationTable?[] quantization, JpegScanDecoder.DamageNote damage)
    {
        Buffer = buffer;
        Quantization = quantization;
        Damage = damage;
    }

    /// <summary>Gets the coefficients in zigzag order.</summary>
    internal CoefficientBuffer Buffer { get; }

    /// <summary>Gets the quantization table of each component, <see langword="null"/> for one that no scan coded.</summary>
    internal QuantizationTable?[] Quantization { get; }

    /// <summary>Gets the first damage of the data; without one every component has all its coefficients.</summary>
    internal JpegScanDecoder.DamageNote Damage { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        Buffer.Dispose();
    }
}

/// <summary>
/// Decodes progressive DCT frames with Huffman coding (SOF2, ITU-T T.81 annex G; FR-IMG-251, FR-IMG-253, FR-IMG-254, FR-IMG-263) and the
/// frames with arithmetic coding (SOF9 and SOF10, FR-IMG-264), of 1, 3 or 4 components: the scans add to the coefficients of a <see cref="CoefficientBuffer"/>, and when the last scan
/// is read every block is dequantized and transformed once by <see cref="IntegerIdct"/> into the sample planes of a
/// <see cref="JpegDecodedFrame"/>, exactly as <see cref="JpegScanDecoder"/> would transform the same coefficients of a sequential frame.
/// </summary>
/// <remarks>
/// <para>
/// <b>Scans</b> (G.1.2). A DC first scan (<c>Ss = Se = 0</c>, <c>Ah = 0</c>) decodes the DC difference as F.2.2.1 does, adds it to the
/// predictor of its component and stores the value shifted left by <c>Al</c>; it may interleave components (MCUs as in
/// <see cref="JpegScanDecoder"/>). A DC refinement scan (<c>Ah &gt; 0</c>) reads one bit per block, the bit <c>Al</c> of the DC
/// coefficient. An AC first scan (<c>Ss &gt; 0</c>, one component, one block per MCU) decodes the band <c>Ss</c> to <c>Se</c> with
/// run/size symbols, ZRL and end-of-band runs (EOBn: <c>2ⁿ</c> plus <c>n</c> appended bits blocks of the band are zero); values are
/// shifted left by <c>Al</c>. An AC refinement scan reads a correction bit for every coefficient of the band that is already non-zero
/// (adding <c>2^Al</c> to its magnitude when the bit is 1) and places the coefficients that become non-zero, ±<c>2^Al</c>, after the
/// zero-history coefficients that their run skips; an end-of-band run refines the rest of the band of each block in the run. The EOB run
/// and the DC predictors are reset at every restart interval, which <see cref="RestartHandler"/> finds as for sequential scans.
/// </para>
/// <para>
/// <b>Progression</b> (G.1.1.1). For every component and coefficient the decoder keeps the point transform <c>Al</c> of the last scan
/// that coded it. A first scan may only code coefficients that no scan coded; a refinement scan only coefficients whose last <c>Al</c>
/// is its <c>Ah</c>. A scan that breaks this is skipped with PS1402; an AC scan of a component whose DC coefficients were not coded
/// first is decoded but is damage too. As every scan that is decoded lowers the point transform of each coefficient it codes, a frame
/// costs at most 15 decoded passes over each coefficient of each block, whatever the number of scans. The quantization table of a
/// component is the one in effect at the first scan that codes it (later DQT segments do not change it).
/// </para>
/// <para>
/// <b>Damage</b> (FR-IMG-193, FR-IMG-263). Bits that are no code of the table, a run past the end of the band, a refinement symbol whose
/// size is not 1, or data that runs out stop the restart interval: the coefficients decoded up to there stay, the blocks after it keep
/// what earlier scans gave them, and decoding resumes at the next restart marker or with the next scan. A block that no scan reached is
/// mid-gray. Missing EOI, damage that the marker reader skipped over and components without a DC scan count as damage too; PS1402 is
/// reported once per image as in <see cref="JpegScanDecoder"/>. When no block at all could be decoded the decode fails with
/// <see cref="ImageDecodeException"/> (PS1402).
/// </para>
/// <para>
/// <b>Arithmetic coding.</b> <see cref="ArithmeticDecoder"/> decodes the scans of SOF9 and SOF10 frames into the same buffer. A sequential
/// scan codes the whole band of its components at once, so the rule of progression lets one scan code each component, as in
/// <see cref="JpegScanDecoder"/>. The work of every scan is bounded as that of a Huffman scan is.
/// </para>
/// <para>
/// <b>Bounds.</b> The caller sized the image against the limits before the call; the planes and the coefficient buffer (two bytes per
/// sample) are charged to the budget of the decode (FR-IMG-700, NFR-IMG-007). Cancellation is looked at once per scan, once per MCU row
/// and once per block row of the transform (FR-IMG-191).
/// </para>
/// </remarks>
internal static class JpegProgressiveDecoder
{
    private const int LastCoefficient = 63;
    private const int RestartMarkers = 8;
    private const int CoefficientLimit = 32767;
    private const int PredictorLimit = 1 << 20;
    private const int NotCoded = -1;

    /// <summary>What kind of scan of annex G a scan header describes.</summary>
    private enum ScanKind
    {
        /// <summary>The scan of all coefficients of a sequential frame.</summary>
        Sequential,

        /// <summary>The first scan of the DC coefficients.</summary>
        DcFirst,

        /// <summary>A refinement scan of the DC coefficients.</summary>
        DcRefinement,

        /// <summary>The first scan of a band of AC coefficients.</summary>
        AcFirst,

        /// <summary>A refinement scan of a band of AC coefficients.</summary>
        AcRefinement,
    }

    /// <summary>How far the decode of one block got.</summary>
    private enum BlockOutcome
    {
        /// <summary>Nothing could be decoded.</summary>
        Nothing,

        /// <summary>Some bits were decoded before the data turned out corrupt.</summary>
        Partial,

        /// <summary>The block decoded completely.</summary>
        Complete,
    }

    /// <summary>
    /// Decodes the scans of a progressive frame whose header <paramref name="reader"/> has read, and transforms the coefficients into
    /// sample planes.
    /// </summary>
    /// <param name="data">The whole JPEG stream.</param>
    /// <param name="reader">The marker reader, after the frame header; it delivers the scans.</param>
    /// <param name="request">The request of the decode; the caller checked the frame and its size against the limits.</param>
    /// <param name="shift">The DCT scale of the planes, 0 to 3 (FR-IMG-259): every block is transformed to <c>8 ÷ 2ˢ</c> samples a side.</param>
    /// <returns>The planes; the caller disposes them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="ImageDecodeException">No block could be decoded (PS1402).</exception>
    /// <exception cref="ResourceLimitExceededException">The planes or the coefficients exceed the memory budget.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the decode.</exception>
    internal static JpegDecodedFrame Decode(ReadOnlySpan<byte> data, ref JpegMarkerReader reader, DecodeRequest request, int shift = 0)
    {
        ArgumentNullException.ThrowIfNull(request);
        JpegFrame frame = reader.Frame;
        RasterImage[] planes = CreatePlanes(frame, request, shift);
        bool handedOver = false;
        try
        {
            using JpegCoefficients coefficients = ReadCoefficients(data, ref reader, request);
            JpegScanDecoder.DamageNote damage = coefficients.Damage;
            CancellationCheckpoint checkpoint = request.CreateCheckpoint();
            Transform(coefficients.Buffer, coefficients.Quantization, planes, shift, ref checkpoint);
            if (damage.Reason is not null)
            {
                request.Reporter.Report(
                    DiagnosticDescriptors.ImageDataCorrupt,
                    new DiagnosticLocation(PartName: nameof(ImageFormat.Jpeg), ByteOffset: damage.Offset),
                    deduplicationKey: nameof(ImageFormat.Jpeg));
            }

            var decoded = new JpegDecodedFrame(frame, reader.Metadata, planes, damage.Reason, damage.Offset, shift);
            handedOver = true;
            return decoded;
        }
        finally
        {
            if (!handedOver)
            {
                foreach (RasterImage plane in planes)
                {
                    plane?.Dispose();
                }
            }
        }
    }

    /// <summary>
    /// Decodes all scans of a frame with DCT coding, sequential or progressive, into quantized coefficients in zigzag order, for
    /// <see cref="Decode"/> and for a crop without re-encoding (<see cref="JpegLosslessCrop"/>).
    /// </summary>
    /// <param name="data">The whole JPEG stream.</param>
    /// <param name="reader">The marker reader, after the frame header.</param>
    /// <param name="request">The request of the decode; the caller checked the frame and its size against the limits.</param>
    /// <returns>The coefficients; the caller disposes them.</returns>
    /// <exception cref="ImageDecodeException">No block could be decoded (PS1402).</exception>
    /// <exception cref="ResourceLimitExceededException">The coefficients exceed the memory budget.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the decode.</exception>
    internal static JpegCoefficients ReadCoefficients(ReadOnlySpan<byte> data, ref JpegMarkerReader reader, DecodeRequest request)
    {
        JpegFrame frame = reader.Frame;
        var coefficients = CoefficientBuffer.Create(frame, request);
        bool handedOver = false;
        try
        {
            var damage = default(JpegScanDecoder.DamageNote);
            CancellationCheckpoint checkpoint = request.CreateCheckpoint();
            int componentCount = frame.Components.Length;
            int[] progression = new int[componentCount * CoefficientBuffer.BlockLength];
            Array.Fill(progression, NotCoded);
            var quantization = new QuantizationTable?[componentCount];
            int scans = 0;
            long blocks = 0;
            while (reader.TryReadScan(out JpegScan? next))
            {
                checkpoint.Check();
                scans++;
                JpegScan scan = next!;
                if (!TryAdvanceProgression(scan, progression, out bool acBeforeDc))
                {
                    damage.Note("A progressive scan does not follow the successive approximation of the scans before it; it is skipped.", scan.Offset);
                    continue;
                }

                if (acBeforeDc)
                {
                    damage.Note("A progressive scan codes AC coefficients of a component whose DC coefficients were not coded first.", scan.Offset);
                }

                foreach (JpegScanComponent component in scan.Components)
                {
                    quantization[component.Component.Index] ??= component.Quantization;
                }

                blocks += frame.IsArithmetic
                    ? ArithmeticDecoder.DecodeScan(data, scan, reader.ArithmeticConditioning, coefficients, ref checkpoint, ref damage)
                    : DecodeScan(data, scan, coefficients, ref checkpoint, ref damage);
            }

            if (reader.End != JpegReadEnd.Complete)
            {
                damage.Note(reader.EndReason ?? "The data ends before the EOI marker.", reader.EndOffset);
            }

            if (reader.DamageReason is not null)
            {
                damage.Note(reader.DamageReason, reader.DamageOffset);
            }

            if (scans == 0 || blocks == 0)
            {
                request.Fail(ImageFormat.Jpeg, damage.Reason ?? "The data has no block that could be decoded.", damage.Offset);
            }

            for (int c = 0; c < componentCount; c++)
            {
                if (progression[c * CoefficientBuffer.BlockLength] == NotCoded)
                {
                    damage.Note("A component of the frame has no DC scan.", null);
                }
            }

            handedOver = true;
            return new JpegCoefficients(coefficients, quantization, damage);
        }
        finally
        {
            if (!handedOver)
            {
                coefficients.Dispose();
            }
        }
    }

    // One plane per component over the padded block grid, BlockSide(shift) samples per block; the transform writes every sample of it.
    private static RasterImage[] CreatePlanes(JpegFrame frame, DecodeRequest request, int shift)
    {
        ReadOnlySpan<JpegComponent> components = frame.Components;
        int side = ScaledIdct.BlockSide(shift);
        var planes = new RasterImage[components.Length];
        try
        {
            for (int i = 0; i < components.Length; i++)
            {
                int width = components[i].PaddedBlocksPerLine * side;
                int height = components[i].PaddedBlocksPerColumn * side;
                planes[i] = JpegScanDecoder.CreatePlane(frame, request, width, height);
            }
        }
        catch
        {
            foreach (RasterImage plane in planes)
            {
                plane?.Dispose();
            }

            throw;
        }

        return planes;
    }

    // G.1.1.1: checks the scan against the point transform each of its coefficients was last coded with, and records the new one.
    private static bool TryAdvanceProgression(JpegScan scan, int[] progression, out bool acBeforeDc)
    {
        acBeforeDc = false;
        int high = scan.ApproximationHigh;
        ReadOnlySpan<JpegScanComponent> components = scan.Components;
        foreach (JpegScanComponent component in components)
        {
            int start = component.Component.Index * CoefficientBuffer.BlockLength;
            for (int k = scan.SpectralStart; k <= scan.SpectralEnd; k++)
            {
                int last = progression[start + k];
                if (high == 0 ? last != NotCoded : last != high)
                {
                    return false;
                }
            }

            if (scan.SpectralStart > 0 && progression[start] == NotCoded)
            {
                acBeforeDc = true;
            }
        }

        foreach (JpegScanComponent component in components)
        {
            int start = component.Component.Index * CoefficientBuffer.BlockLength;
            progression.AsSpan(start + scan.SpectralStart, scan.SpectralEnd - scan.SpectralStart + 1).Fill(scan.ApproximationLow);
        }

        return true;
    }

    // Decodes the MCUs of one scan, interval by interval, into the coefficients; returns the number of blocks that got data.
    private static long DecodeScan(ReadOnlySpan<byte> data, JpegScan scan, CoefficientBuffer coefficients, ref CancellationCheckpoint checkpoint, ref JpegScanDecoder.DamageNote damage)
    {
        var reader = new JpegBitReader(data.Slice(scan.EntropyOffset, scan.EntropyLength), 0);
        Span<int> predictors = stackalloc int[4];
        ScanKind kind = scan.SpectralStart == 0 && scan.SpectralEnd > 0
            ? ScanKind.Sequential
            : scan.SpectralStart == 0
            ? (scan.ApproximationHigh == 0 ? ScanKind.DcFirst : ScanKind.DcRefinement)
            : (scan.ApproximationHigh == 0 ? ScanKind.AcFirst : ScanKind.AcRefinement);
        long total = (long)scan.McusPerLine * scan.McusPerColumn;
        int interval = scan.RestartInterval;
        int expected = 0;
        long mcu = 0;
        long written = 0;
        while (mcu < total)
        {
            long end = interval > 0 ? Math.Min(mcu + interval, total) : total;
            predictors.Clear();
            int eobRun = 0;
            bool corrupt = false;
            while (mcu < end)
            {
                if (!DecodeMcu(ref reader, scan, kind, coefficients, mcu, predictors, ref eobRun, ref written))
                {
                    corrupt = true;
                    damage.Note("The entropy-coded data of a scan is corrupt or ends early.", scan.EntropyOffset + (long)reader.Position);
                    break;
                }

                mcu++;
                if (mcu % scan.McusPerLine == 0)
                {
                    checkpoint.Check();
                }
            }

            if (corrupt)
            {
                mcu = end;
            }

            if (mcu >= total || interval == 0)
            {
                break;
            }

            RestartResult result = RestartHandler.Resynchronize(ref reader, expected, corrupt);
            if (result.Damaged)
            {
                damage.Note("The restart markers of a scan are missing or out of sequence.", scan.EntropyOffset + (long)reader.Position);
            }

            if (result.EndOfData)
            {
                break;
            }

            mcu = Math.Min(mcu + ((long)result.LostIntervals * interval), total);
            expected = (expected + result.LostIntervals + 1) % RestartMarkers;
        }

        return written;
    }

    // Decodes the blocks of one MCU in scan order; false when the data is corrupt.
    private static bool DecodeMcu(
        ref JpegBitReader reader,
        JpegScan scan,
        ScanKind kind,
        CoefficientBuffer coefficients,
        long mcu,
        scoped Span<int> predictors,
        ref int eobRun,
        ref long written)
    {
        int mcuRow = (int)(mcu / scan.McusPerLine);
        int mcuColumn = (int)(mcu % scan.McusPerLine);
        ReadOnlySpan<JpegScanComponent> components = scan.Components;
        for (int c = 0; c < components.Length; c++)
        {
            JpegScanComponent component = components[c];
            int horizontal = scan.IsInterleaved ? component.Component.HorizontalSampling : 1;
            int vertical = scan.IsInterleaved ? component.Component.VerticalSampling : 1;
            for (int by = 0; by < vertical; by++)
            {
                for (int bx = 0; bx < horizontal; bx++)
                {
                    Span<short> block = coefficients.GetBlock(component.Component.Index, (mcuColumn * horizontal) + bx, (mcuRow * vertical) + by);
                    BlockOutcome outcome = kind switch
                    {
                        ScanKind.Sequential => DecodeSequential(ref reader, component, scan, ref predictors[c], block),
                        ScanKind.DcFirst => DecodeDcFirst(ref reader, component.DcTable!, ref predictors[c], scan.ApproximationLow, block),
                        ScanKind.DcRefinement => DecodeDcRefinement(ref reader, scan.ApproximationLow, block),
                        ScanKind.AcFirst => DecodeAcFirst(ref reader, component.AcTable!, scan, ref eobRun, block),
                        _ => DecodeAcRefinement(ref reader, component.AcTable!, scan, ref eobRun, block),
                    };

                    if (outcome != BlockOutcome.Nothing)
                    {
                        written++;
                    }

                    if (outcome != BlockOutcome.Complete)
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    // F.2.2: the DC difference and the AC coefficients. A run and size symbol with size 0 other than ZRL ends the block, as in JpegScanDecoder.
    private static BlockOutcome DecodeSequential(ref JpegBitReader reader, in JpegScanComponent component, JpegScan scan, ref int predictor, Span<short> block)
    {
        if (DecodeDcFirst(ref reader, component.DcTable!, ref predictor, 0, block) != BlockOutcome.Complete)
        {
            return BlockOutcome.Nothing;
        }

        int k = 1;
        while (k <= LastCoefficient)
        {
            if (!reader.TryDecode(component.AcTable!, out int symbol) || reader.Overrun)
            {
                return BlockOutcome.Partial;
            }

            int run = symbol >> 4;
            int size = symbol & 15;
            if (size == 0)
            {
                if (run != 15)
                {
                    break;
                }

                k += 16;
                continue;
            }

            k += run;
            if (k > scan.SpectralEnd)
            {
                return BlockOutcome.Partial;
            }

            int value = JpegScanDecoder.Extend(reader.Receive(size), size);
            if (reader.Overrun)
            {
                return BlockOutcome.Partial;
            }

            block[k++] = Saturate(value);
        }

        return BlockOutcome.Complete;
    }

    // G.1.2.1: the DC difference of F.2.2.1, added to the predictor; the coefficient is the prediction scaled up by the point transform.
    private static BlockOutcome DecodeDcFirst(ref JpegBitReader reader, HuffmanTable table, ref int predictor, int low, Span<short> block)
    {
        if (!reader.TryDecode(table, out int category) || reader.Overrun)
        {
            return BlockOutcome.Nothing;
        }

        int difference = JpegScanDecoder.Extend(reader.Receive(category), category);
        if (reader.Overrun)
        {
            return BlockOutcome.Nothing;
        }

        predictor = Math.Clamp(predictor + difference, -PredictorLimit, PredictorLimit);
        block[0] = Saturate(Math.Clamp(predictor, -CoefficientLimit, CoefficientLimit) << low);
        return BlockOutcome.Complete;
    }

    // G.1.2.1: one bit, the bit `low` of the DC coefficient (a two's complement value, as the point transform of the DC is an arithmetic shift).
    private static BlockOutcome DecodeDcRefinement(ref JpegBitReader reader, int low, Span<short> block)
    {
        int bit = reader.Receive(1);
        if (reader.Overrun)
        {
            return BlockOutcome.Nothing;
        }

        if (bit != 0)
        {
            int dc = block[0];
            block[0] = (short)(dc | (1 << low));
        }

        return BlockOutcome.Complete;
    }

    // G.1.2.2: the band of an AC first scan with run/size symbols, ZRL and EOB runs.
    private static BlockOutcome DecodeAcFirst(ref JpegBitReader reader, HuffmanTable table, JpegScan scan, ref int eobRun, Span<short> block)
    {
        if (eobRun > 0)
        {
            eobRun--;
            return BlockOutcome.Complete;
        }

        int low = scan.ApproximationLow;
        int last = scan.SpectralEnd;
        int k = scan.SpectralStart;
        BlockOutcome failure = BlockOutcome.Nothing;
        while (k <= last)
        {
            if (!reader.TryDecode(table, out int symbol) || reader.Overrun)
            {
                return failure;
            }

            int run = symbol >> 4;
            int size = symbol & 15;
            if (size == 0)
            {
                if (run == 15)
                {
                    // ZRL: sixteen zero coefficients; one that reaches past the band ends it.
                    k += 16;
                    continue;
                }

                // EOBn: this block and 2ⁿ − 1 + (n appended bits) more end their band here.
                int length = (1 << run) + reader.Receive(run);
                if (reader.Overrun)
                {
                    return failure;
                }

                eobRun = length - 1;
                break;
            }

            k += run;
            if (k > last)
            {
                return failure;
            }

            int value = JpegScanDecoder.Extend(reader.Receive(size), size);
            if (reader.Overrun)
            {
                return failure;
            }

            block[k] = Saturate(value << low);
            failure = BlockOutcome.Partial;
            k++;
        }

        return BlockOutcome.Complete;
    }

    // G.1.2.3: correction bits for the coefficients with a non-zero history, new coefficients of ±2^Al after the zeros their run skips,
    // and EOB runs whose blocks only take correction bits.
    private static BlockOutcome DecodeAcRefinement(ref JpegBitReader reader, HuffmanTable table, JpegScan scan, ref int eobRun, Span<short> block)
    {
        int last = scan.SpectralEnd;
        int plus = 1 << scan.ApproximationLow;
        int minus = -plus;
        int k = scan.SpectralStart;
        BlockOutcome failure = BlockOutcome.Nothing;
        if (eobRun == 0)
        {
            while (k <= last)
            {
                if (!reader.TryDecode(table, out int symbol) || reader.Overrun)
                {
                    return failure;
                }

                failure = BlockOutcome.Partial;
                int run = symbol >> 4;
                int size = symbol & 15;
                int value = 0;
                if (size != 0)
                {
                    if (size != 1)
                    {
                        return failure;
                    }

                    value = reader.Receive(1) != 0 ? plus : minus;
                    if (reader.Overrun)
                    {
                        return failure;
                    }
                }
                else if (run != 15)
                {
                    // EOBn: the rest of this band and of the bands of 2ⁿ − 1 + (n appended bits) more blocks take correction bits only.
                    eobRun = (1 << run) + reader.Receive(run);
                    if (reader.Overrun)
                    {
                        return failure;
                    }

                    break;
                }

                // Skip `run` zero-history coefficients (16 for ZRL), refining the non-zero ones passed; stop at the zero one that follows.
                while (k <= last)
                {
                    int coefficient = block[k];
                    if (coefficient != 0)
                    {
                        if (!Refine(ref reader, ref block[k], plus))
                        {
                            return failure;
                        }
                    }
                    else
                    {
                        if (run == 0)
                        {
                            break;
                        }

                        run--;
                    }

                    k++;
                }

                if (value != 0)
                {
                    if (k > last)
                    {
                        return failure;
                    }

                    block[k] = (short)value;
                }

                k++;
            }
        }

        if (eobRun > 0)
        {
            for (; k <= last; k++)
            {
                if (block[k] != 0 && !Refine(ref reader, ref block[k], plus))
                {
                    return BlockOutcome.Partial;
                }
            }

            eobRun--;
        }

        return BlockOutcome.Complete;
    }

    // One correction bit of a coefficient with a non-zero history: a 1 adds 2^Al to its magnitude, unless that bit is already set.
    private static bool Refine(ref JpegBitReader reader, ref short coefficient, int plus)
    {
        int bit = reader.Receive(1);
        if (reader.Overrun)
        {
            return false;
        }

        if (bit != 0 && (coefficient & plus) == 0)
        {
            coefficient = Saturate(coefficient >= 0 ? coefficient + plus : coefficient - plus);
        }

        return true;
    }

    private static short Saturate(int value)
    {
        return (short)Math.Clamp(value, -CoefficientLimit, CoefficientLimit);
    }

    // Dequantizes every block and runs the IDCT once per block into the planes, at the DCT scale `shift`; a component that no scan coded stays mid-gray.
    private static void Transform(CoefficientBuffer coefficients, QuantizationTable?[] quantization, RasterImage[] planes, int shift, ref CancellationCheckpoint checkpoint)
    {
        Span<int> natural = stackalloc int[IntegerIdct.BlockLength];
        Span<byte> samples = stackalloc byte[IntegerIdct.BlockLength];
        ReadOnlySpan<byte> order = JpegZigzag.ToNatural;
        for (int c = 0; c < planes.Length; c++)
        {
            RasterImage plane = planes[c];
            if (quantization[c] is not { } table)
            {
                JpegScanDecoder.FillMidGray(plane);
                continue;
            }

            ReadOnlySpan<ushort> values = table.Zigzag;
            int columns = coefficients.GetBlocksPerLine(c);
            int rows = coefficients.GetBlockRows(c);
            for (int row = 0; row < rows; row++)
            {
                checkpoint.Check();
                Span<short> line = coefficients.GetRow(c, row);
                for (int column = 0; column < columns; column++)
                {
                    ReadOnlySpan<short> block = line.Slice(column * CoefficientBuffer.BlockLength, CoefficientBuffer.BlockLength);
                    natural.Clear();
                    natural[0] = block[0] * values[0];
                    bool hasAc = false;
                    for (int k = 1; k <= LastCoefficient; k++)
                    {
                        int value = block[k];
                        if (value != 0)
                        {
                            natural[order[k]] = value * values[k];
                            hasAc = true;
                        }
                    }

                    JpegScanDecoder.WriteBlock(plane, column, row, natural, samples, hasAc, shift);
                }
            }
        }
    }
}
