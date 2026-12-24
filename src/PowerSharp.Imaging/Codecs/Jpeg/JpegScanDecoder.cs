// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// The samples of a decoded JPEG frame, one plane per component at the component's own resolution, before upsampling and colour
/// conversion (T.81 A.1.1): what <see cref="JpegScanDecoder"/> produces and the upsampler and colour converter consume.
/// </summary>
/// <remarks>
/// Plane <c>i</c> is a <see cref="PixelFormat.Gray8"/> image, or for a precision of 12 bits a <see cref="PixelFormat.Gray16"/> image, of <c>PaddedBlocksPerLine × 8</c> by <c>PaddedBlocksPerColumn × 8</c>
/// samples of component <c>i</c> of <see cref="Frame"/>: every block that an interleaved scan codes, of which the top-left
/// <c>Width × Height</c> samples belong to the image. Samples of blocks that were not decoded are 128 (mid-gray, FR-IMG-263). The planes
/// are charged to the budget of the decode; disposing the frame returns them.
/// </remarks>
internal sealed class JpegDecodedFrame : IDisposable
{
    private readonly RasterImage[] _planes;

    /// <summary>Initializes the frame; it takes ownership of the planes.</summary>
    /// <param name="frame">The frame header.</param>
    /// <param name="metadata">The metadata of the stream.</param>
    /// <param name="planes">One plane per component of <paramref name="frame"/>.</param>
    /// <param name="damageReason">What was wrong with the data, or <see langword="null"/>.</param>
    /// <param name="damageOffset">Where, or <see langword="null"/>.</param>
    /// <param name="scaleShift">The DCT scale of the planes, 0 to 3 (<see cref="ScaledIdct"/>); 0 for full size.</param>
    internal JpegDecodedFrame(JpegFrame frame, JpegMetadata metadata, RasterImage[] planes, string? damageReason, long? damageOffset, int scaleShift = 0)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentOutOfRangeException.ThrowIfNegative(scaleShift);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(scaleShift, ScaledIdct.MaxShift);
        Frame = frame;
        Metadata = metadata;
        _planes = planes;
        DamageReason = damageReason;
        DamageOffset = damageOffset;
        ScaleShift = scaleShift;
    }

    /// <summary>
    /// Gets the DCT scale of the planes: the image and its components are decoded at <c>1 ÷ 2ˢ</c> of their size, <c>s</c> from 0 to 3
    /// (FR-IMG-259). Plane <c>i</c> is then <c>PaddedBlocksPerLine × 8 ÷ 2ˢ</c> by <c>PaddedBlocksPerColumn × 8 ÷ 2ˢ</c> samples.
    /// </summary>
    internal int ScaleShift { get; }

    /// <summary>Gets the width of the image at the scale of the planes: the width of the frame divided by <c>2ˢ</c>, rounded up.</summary>
    internal int OutputWidth => ScaledIdct.ScaledSize(Frame.Width, ScaleShift);

    /// <summary>Gets the height of the image at the scale of the planes: the height of the frame divided by <c>2ˢ</c>, rounded up.</summary>
    internal int OutputHeight => ScaledIdct.ScaledSize(Frame.Height, ScaleShift);

    /// <summary>
    /// Gets a component of the frame with the <see cref="JpegComponent.Width"/> and <see cref="JpegComponent.Height"/> that its samples
    /// have at the scale of the planes, as <see cref="JpegUpsampler"/> needs them.
    /// </summary>
    /// <param name="index">The index of the component in the frame header.</param>
    /// <returns>The component.</returns>
    internal JpegComponent GetScaledComponent(int index)
    {
        JpegComponent component = Frame.Components[index];
        return component with
        {
            Width = ScaledIdct.ScaledSize(component.Width, ScaleShift),
            Height = ScaledIdct.ScaledSize(component.Height, ScaleShift),
        };
    }

    /// <summary>Gets the frame header.</summary>
    internal JpegFrame Frame { get; }

    /// <summary>Gets the application and comment data of the stream (the JFIF and Adobe segments that choose the colour transform).</summary>
    internal JpegMetadata Metadata { get; }

    /// <summary>Gets the number of planes: the components of the frame.</summary>
    internal int PlaneCount => _planes.Length;

    /// <summary>
    /// Gets the first thing that was wrong with the data, in one sentence, when the decode reported PS1402; otherwise
    /// <see langword="null"/>. A caller that wraps the planes in a <see cref="DecodeContext"/> passes it on to <see cref="DecodeContext.Damaged"/>,
    /// which reports nothing a second time.
    /// </summary>
    internal string? DamageReason { get; }

    /// <summary>Gets the byte offset of <see cref="DamageReason"/>, or <see langword="null"/>.</summary>
    internal long? DamageOffset { get; }

    /// <summary>Gets the samples of one component.</summary>
    /// <param name="index">The index of the component in the frame header.</param>
    /// <returns>The plane.</returns>
    /// <exception cref="IndexOutOfRangeException"><paramref name="index"/> is not that of a component.</exception>
    internal RasterImage GetPlane(int index)
    {
        return _planes[index];
    }

    /// <summary>Returns the planes to the pool.</summary>
    public void Dispose()
    {
        foreach (RasterImage plane in _planes)
        {
            plane.Dispose();
        }
    }
}

/// <summary>
/// Decodes sequential DCT frames with Huffman coding (ITU-T T.81 annex F; FR-IMG-251, FR-IMG-254, FR-IMG-258, FR-IMG-263): baseline
/// (SOF0) and extended sequential (SOF1) frames with 1, 3 or 4 components, in one interleaved scan or several, MCU by
/// MCU into the sample planes of <see cref="JpegDecodedFrame"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Decoding.</b> <see cref="JpegMarkerReader"/> delivers the scans; each is decoded MCU by MCU (an MCU of an interleaved scan holds
/// <c>Hi × Vi</c> blocks of each component in scan order, a scan of one component has one block per MCU, A.2). A block is decoded per
/// F.2.2: the DC difference with the DC table (DECODE, RECEIVE, EXTEND) added to the predictor of its component, then the AC
/// coefficients with the AC table, with ZRL and EOB; each coefficient is multiplied by its quantization value as it is placed in
/// natural order, and <see cref="IntegerIdct"/> turns the block into samples. A block whose only coefficient is the DC coefficient is
/// filled with one value.
/// </para>
/// <para>
/// <b>Restarts</b> (FR-IMG-254). With a restart interval, the DC predictors are reset at the start of every interval and
/// <see cref="RestartHandler"/> finds the data of the next interval, resynchronizing on missing or out-of-sequence markers.
/// </para>
/// <para>
/// <b>Damage</b> (FR-IMG-193, FR-IMG-263). Bits that are no code of the table, a run past coefficient 63, or data that runs out (a
/// marker or the end where the decoder needs bits) stop the interval: the block being decoded keeps the coefficients decoded before the
/// problem (when it has none it stays mid-gray), the rest of the interval stays mid-gray, and decoding resumes at the next restart
/// marker; without restart intervals the rest of the scan stays mid-gray. A scan that codes a component an earlier scan coded is skipped
/// (which also bounds the work to one pass over each component). Missing EOI, damage that the marker reader skipped over and components
/// that no scan codes count as damage too. PS1402 is reported once per image, with the location and de-duplication key that
/// <see cref="DecodeContext.Finish"/> uses. When no block at all could be decoded, the decode fails with
/// <see cref="ImageDecodeException"/> (PS1402).
/// </para>
/// <para>
/// <b>Progressive frames</b> (SOF2) and frames with arithmetic coding (SOF9, SOF10) are handed to <see cref="JpegProgressiveDecoder"/>
/// after the checks of the frame and its size. Blocks of 12-bit precision go through <see cref="Jpeg12BitPath"/> into planes of 16 bits a
/// sample (FR-IMG-264).
/// </para>
/// <para>
/// <b>Not decoded</b> (PS1404): lossless and hierarchical frames (FR-IMG-264), and images above the pixel or dimension limits whose action is <c>Clamp</c> by more than the 1/8 that DCT
/// scaling reaches (FR-IMG-259).
/// </para>
/// <para>
/// <b>DCT scaling</b> (FR-IMG-259). With <see cref="DecodeOptions.TargetSize"/> the frame is decoded at the largest reduction of 1/2, 1/4
/// or 1/8 that keeps both dimensions at least the target (<see cref="ScaledIdct.ChooseShift"/>); an image above the limits with action
/// <c>Clamp</c> is decoded at the reduction that <see cref="DecodeRequest.CheckSize"/> asks for, when that is 1/8 or less, and at the
/// larger of the two when both apply. Every block then gives 4 × 4, 2 × 2 or one sample (<see cref="ScaledIdct"/>), the planes are that
/// much smaller, and <see cref="JpegDecodedFrame.ScaleShift"/> says by how much. The entropy-coded data is decoded in full: a block costs
/// the same to parse at any scale.
/// </para>
/// <para>
/// <b>Bounds.</b> The image is sized by <see cref="DecodeRequest.CheckSize"/> before the planes are allocated, and the planes are
/// charged to the budget (FR-IMG-700); the decoder reads only inside the entropy-coded data of each scan, and the work is bounded by one
/// pass over every block of every component. Cancellation is looked at once per scan and once per MCU row (FR-IMG-191).
/// </para>
/// </remarks>
internal static class JpegScanDecoder
{
    private const int LastCoefficient = 63;
    private const int MidGray = 128;
    private const int RestartMarkers = 8;
    private const int CoefficientLimit = 32767;
    private const int PredictorLimit = 1 << 20;

    /// <summary>How far the decode of one block got.</summary>
    private enum BlockOutcome
    {
        /// <summary>No coefficient could be decoded; the block stays mid-gray.</summary>
        Nothing,

        /// <summary>Some coefficients were decoded before the data turned out corrupt; the block gets those.</summary>
        Partial,

        /// <summary>The block decoded completely.</summary>
        Complete,
    }

    /// <summary>Decodes a sequential frame into its sample planes.</summary>
    /// <param name="data">The whole JPEG stream.</param>
    /// <param name="request">The request of the decode.</param>
    /// <returns>The planes; the caller disposes them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="ImageDecodeException">
    /// The stream is not a JPEG stream, ends or is invalid before the frame header, or no block could be decoded (PS1402); the frame is
    /// not one this decoder handles (PS1404).
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">The image exceeds a limit whose action is <c>Fail</c>, or the planes exceed the memory budget.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the decode.</exception>
    internal static JpegDecodedFrame Decode(ReadOnlySpan<byte> data, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.CancellationToken.ThrowIfCancellationRequested();
        var reader = new JpegMarkerReader(data, request);
        JpegFrame frame = reader.Frame;
        CheckSupported(frame, request);
        PixelFormat nearest = frame.Components.Length switch
        {
            1 => PixelFormat.Gray8,
            3 => PixelFormat.Rgb24,
            _ => PixelFormat.Cmyk32,
        };

        DecodeSize size = request.CheckSize(ImageFormat.Jpeg, frame.Width, frame.Height, nearest);
        if (size.ReductionShift > ScaledIdct.MaxShift)
        {
            request.FailUnsupported(ImageFormat.Jpeg, "Decoding a JPEG image above the image limits at less than 1/8 of its size is not supported; DCT scaling stops at 1/8.");
        }

        int shift = Math.Max(size.ReductionShift, ScaledIdct.ChooseShift(frame.Width, frame.Height, request.Options.TargetSize));
        if (frame.IsProgressive || frame.IsArithmetic)
        {
            return JpegProgressiveDecoder.Decode(data, ref reader, request, shift);
        }

        RasterImage[] planes = CreatePlanes(frame, request, shift);
        bool handedOver = false;
        try
        {
            var damage = default(DamageNote);
            CancellationCheckpoint checkpoint = request.CreateCheckpoint();
            int allComponents = (1 << frame.Components.Length) - 1;
            int coded = 0;
            int scans = 0;
            long blocks = 0;
            while (reader.TryReadScan(out JpegScan? scan))
            {
                checkpoint.Check();
                scans++;
                int mask = 0;
                foreach (JpegScanComponent component in scan!.Components)
                {
                    mask |= 1 << component.Component.Index;
                }

                if ((coded & mask) != 0)
                {
                    damage.Note("A scan codes a component that an earlier scan coded; it is skipped.", scan.Offset);
                    continue;
                }

                coded |= mask;
                blocks += DecodeScan(data, scan, planes, shift, ref checkpoint, ref damage);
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

            if (coded != allComponents)
            {
                damage.Note("A component of the frame is coded by no scan.", null);
            }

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

    private static void CheckSupported(JpegFrame frame, DecodeRequest request)
    {
        if (frame.IsLossless || frame.IsDifferential)
        {
            request.FailUnsupported(ImageFormat.Jpeg, "Lossless and hierarchical JPEG frames are not supported.");
        }
    }

    // One mid-gray plane per component, covering every block that an interleaved scan codes; a block gives BlockSide(shift) samples a side.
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
                planes[i] = CreatePlane(frame, request, width, height);
                FillMidGray(planes[i]);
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

    // A plane of samples: bytes for a precision of 8 bits, 16-bit values from 0 to 4095 for one of 12 bits (FR-IMG-264).
    internal static RasterImage CreatePlane(JpegFrame frame, DecodeRequest request, int width, int height)
    {
        PixelFormat format = frame.Precision == Jpeg12BitPath.Precision ? PixelFormat.Gray16 : PixelFormat.Gray8;
        return request.CreateImage(new DecodeSize(width, height, 0, (long)width * height * format.GetBytesPerPixel()), format);
    }

    internal static void FillMidGray(RasterImage plane)
    {
        for (int y = 0; y < plane.Height; y++)
        {
            if (plane.PixelFormat == PixelFormat.Gray16)
            {
                Jpeg12BitPath.GetRow(plane, y).Fill(Jpeg12BitPath.MidGray);
            }
            else
            {
                plane.GetRowSpan(y).Fill(MidGray);
            }
        }
    }

    // Decodes the MCUs of one scan, interval by interval; returns the number of blocks that got samples.
    private static long DecodeScan(ReadOnlySpan<byte> data, JpegScan scan, RasterImage[] planes, int shift, ref CancellationCheckpoint checkpoint, ref DamageNote damage)
    {
        var reader = new JpegBitReader(data.Slice(scan.EntropyOffset, scan.EntropyLength), 0);
        Span<int> predictors = stackalloc int[4];
        Span<int> coefficients = stackalloc int[IntegerIdct.BlockLength];
        Span<byte> samples = stackalloc byte[IntegerIdct.BlockLength];
        long total = (long)scan.McusPerLine * scan.McusPerColumn;
        int interval = scan.RestartInterval;
        int expected = 0;
        long mcu = 0;
        long written = 0;
        while (mcu < total)
        {
            long end = interval > 0 ? Math.Min(mcu + interval, total) : total;
            predictors.Clear();
            bool corrupt = false;
            while (mcu < end)
            {
                if (!DecodeMcu(ref reader, scan, planes, shift, mcu, predictors, coefficients, samples, ref written))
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

    // Decodes the blocks of one MCU in scan order; false when the data is corrupt, after the blocks decoded so far were written.
    private static bool DecodeMcu(
        ref JpegBitReader reader,
        JpegScan scan,
        RasterImage[] planes,
        int shift,
        long mcu,
        scoped Span<int> predictors,
        scoped Span<int> coefficients,
        scoped Span<byte> samples,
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
                    BlockOutcome outcome = DecodeBlock(ref reader, component, ref predictors[c], coefficients, out bool hasAc);
                    if (outcome != BlockOutcome.Nothing)
                    {
                        RasterImage plane = planes[component.Component.Index];
                        WriteBlock(plane, (mcuColumn * horizontal) + bx, (mcuRow * vertical) + by, coefficients, samples, hasAc, shift);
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

    // T.81 F.2.2.1 and F.2.2.2: the DC difference and the AC coefficients of one block, dequantized into natural order.
    private static BlockOutcome DecodeBlock(ref JpegBitReader reader, in JpegScanComponent component, ref int predictor, scoped Span<int> block, out bool hasAc)
    {
        hasAc = false;
        block.Clear();
        ReadOnlySpan<ushort> quantization = component.Quantization!.Zigzag;
        ReadOnlySpan<byte> natural = JpegZigzag.ToNatural;
        if (!reader.TryDecode(component.DcTable!, out int category))
        {
            return BlockOutcome.Nothing;
        }

        int difference = Extend(reader.Receive(category), category);
        if (reader.Overrun)
        {
            return BlockOutcome.Nothing;
        }

        predictor = Math.Clamp(predictor + difference, -PredictorLimit, PredictorLimit);
        block[0] = Math.Clamp(predictor, -CoefficientLimit, CoefficientLimit) * quantization[0];
        HuffmanTable ac = component.AcTable!;
        int k = 1;
        while (k <= LastCoefficient)
        {
            if (!reader.TryDecode(ac, out int symbol) || reader.Overrun)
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

                // ZRL: sixteen zero coefficients. One that reaches past the block ends it, as decoders accept.
                k += 16;
                continue;
            }

            k += run;
            if (k > LastCoefficient)
            {
                return BlockOutcome.Partial;
            }

            int value = Extend(reader.Receive(size), size);
            if (reader.Overrun)
            {
                return BlockOutcome.Partial;
            }

            if (value != 0)
            {
                block[natural[k]] = value * quantization[k];
                hasAc = true;
            }

            k++;
        }

        return BlockOutcome.Complete;
    }

    // T.81 F.2.2.1 EXTEND: a value of `bits` bits whose first bit is 0 is negative.
    internal static int Extend(int value, int bits)
    {
        return bits == 0 || value >= 1 << (bits - 1) ? value : value - (1 << bits) + 1;
    }

    // Writes the samples of one block, BlockSide(shift) a side, at the block position of the plane: the reduced transform of the low
    // coefficients at a scale (FR-IMG-259); a block with only a DC coefficient is one value at every scale.
    internal static void WriteBlock(RasterImage plane, int blockColumn, int blockRow, ReadOnlySpan<int> coefficients, Span<byte> samples, bool hasAc, int shift = 0)
    {
        if (plane.PixelFormat == PixelFormat.Gray16)
        {
            Jpeg12BitPath.WriteBlock(plane, blockColumn, blockRow, coefficients, shift);
            return;
        }

        int side = ScaledIdct.BlockSide(shift);
        int x = blockColumn * side;
        int y = blockRow * side;
        if (!hasAc || shift == ScaledIdct.MaxShift)
        {
            byte value = IntegerIdct.TransformDcOnly(coefficients[0]);
            for (int row = 0; row < side; row++)
            {
                plane.GetRowSpan(y + row).Slice(x, side).Fill(value);
            }

            return;
        }

        ScaledIdct.Transform(coefficients, samples, shift);
        for (int row = 0; row < side; row++)
        {
            samples.Slice(row * side, side).CopyTo(plane.GetRowSpan(y + row).Slice(x, side));
        }
    }

    // The first damage of the decode, which PS1402 names.
    internal struct DamageNote
    {
        internal string? Reason { get; private set; }

        internal long? Offset { get; private set; }

        internal void Note(string reason, long? offset)
        {
            if (Reason is not null)
            {
                return;
            }

            Reason = reason;
            Offset = offset;
        }
    }
}
