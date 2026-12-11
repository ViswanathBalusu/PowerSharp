// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// One component of a JPEG frame: its identifier, sampling factors and quantization table selector from the SOFn segment, and the
/// geometry that follows from them (ITU-T T.81 A.1.1, A.2, B.2.2). The geometry counts 8 × 8 blocks of the DCT processes; for lossless
/// frames only <see cref="Width"/> and <see cref="Height"/> apply.
/// </summary>
/// <param name="Index">The position of the component in the frame header, 0 to 3.</param>
/// <param name="Id">The component identifier <c>Ci</c>.</param>
/// <param name="HorizontalSampling">The horizontal sampling factor <c>Hi</c>, 1 to 4.</param>
/// <param name="VerticalSampling">The vertical sampling factor <c>Vi</c>, 1 to 4.</param>
/// <param name="QuantizationTableIndex">The quantization table selector <c>Tqi</c>, 0 to 3.</param>
/// <param name="Width">The width of the component in samples: ceil(X × Hi ÷ Hmax).</param>
/// <param name="Height">The height of the component in samples: ceil(Y × Vi ÷ Vmax).</param>
/// <param name="BlocksPerLine">The blocks of a row that carry samples: ceil(<see cref="Width"/> ÷ 8). A scan of this component alone codes this many per row.</param>
/// <param name="BlocksPerColumn">The block rows that carry samples: ceil(<see cref="Height"/> ÷ 8).</param>
/// <param name="PaddedBlocksPerLine">The blocks of a row that an interleaved scan codes: the MCUs of a row × <see cref="HorizontalSampling"/>.</param>
/// <param name="PaddedBlocksPerColumn">The block rows that an interleaved scan codes: the MCU rows × <see cref="VerticalSampling"/>.</param>
internal readonly record struct JpegComponent(
    int Index,
    byte Id,
    int HorizontalSampling,
    int VerticalSampling,
    int QuantizationTableIndex,
    int Width,
    int Height,
    int BlocksPerLine,
    int BlocksPerColumn,
    int PaddedBlocksPerLine,
    int PaddedBlocksPerColumn);

/// <summary>
/// The frame header of a JPEG stream (SOFn, ITU-T T.81 B.2.2; FR-IMG-250, FR-IMG-251): the process, the precision, the size and the
/// components with their sampling geometry. The header is validated; whether the decoder supports the process is for the decoder to say
/// (<see cref="IsArithmetic"/>, <see cref="IsLossless"/>, <see cref="IsDifferential"/>, 12-bit <see cref="Precision"/>).
/// </summary>
internal sealed class JpegFrame
{
    private readonly JpegComponent[] _components;

    private JpegFrame(byte marker, int precision, int width, int height, JpegComponent[] components, int maxHorizontal, int maxVertical, int mcusPerLine, int mcusPerColumn)
    {
        Marker = marker;
        Precision = precision;
        Width = width;
        Height = height;
        _components = components;
        MaxHorizontalSampling = maxHorizontal;
        MaxVerticalSampling = maxVertical;
        McusPerLine = mcusPerLine;
        McusPerColumn = mcusPerColumn;
    }

    /// <summary>Gets the SOFn marker code, 0xC0 to 0xCF without 0xC4, 0xC8 and 0xCC.</summary>
    internal byte Marker { get; }

    /// <summary>Gets the sample precision in bits: 8 or 12 for DCT processes, 2 to 16 for lossless.</summary>
    internal int Precision { get; }

    /// <summary>Gets the width in pixels, 1 to 65,535.</summary>
    internal int Width { get; }

    /// <summary>Gets the height in pixels, 1 to 65,535. A frame header that states 0 takes the height of the DNL segment after the first scan.</summary>
    internal int Height { get; }

    /// <summary>Gets the components in the order of the frame header: 1, 3 or 4.</summary>
    internal ReadOnlySpan<JpegComponent> Components => _components;

    /// <summary>Gets the largest horizontal sampling factor <c>Hmax</c> of the components.</summary>
    internal int MaxHorizontalSampling { get; }

    /// <summary>Gets the largest vertical sampling factor <c>Vmax</c> of the components.</summary>
    internal int MaxVerticalSampling { get; }

    /// <summary>Gets the MCUs of a row of an interleaved scan: ceil(Width ÷ (8 × Hmax)).</summary>
    internal int McusPerLine { get; }

    /// <summary>Gets the MCU rows of an interleaved scan: ceil(Height ÷ (8 × Vmax)).</summary>
    internal int McusPerColumn { get; }

    /// <summary>Gets a value that tells whether the frame is baseline sequential (SOF0).</summary>
    internal bool IsBaseline => Marker == JpegMarker.Sof0;

    /// <summary>Gets a value that tells whether the frame is progressive (SOF2, SOF6, SOF10, SOF14).</summary>
    internal bool IsProgressive => Marker is JpegMarker.Sof2 or JpegMarker.Sof6 or JpegMarker.Sof10 or JpegMarker.Sof14;

    /// <summary>Gets a value that tells whether the frame is lossless (SOF3, SOF7, SOF11, SOF15).</summary>
    internal bool IsLossless => Marker is JpegMarker.Sof3 or JpegMarker.Sof7 or JpegMarker.Sof11 or JpegMarker.Sof15;

    /// <summary>Gets a value that tells whether the frame is sequential DCT (SOF0, SOF1, SOF5, SOF9, SOF13).</summary>
    internal bool IsSequential => !IsProgressive && !IsLossless;

    /// <summary>Gets a value that tells whether the entropy coding is arithmetic (SOF9 to SOF15) rather than Huffman.</summary>
    internal bool IsArithmetic => Marker >= JpegMarker.Sof9;

    /// <summary>Gets a value that tells whether the frame is a differential frame of a hierarchical stream (SOF5 to SOF7, SOF13 to SOF15).</summary>
    internal bool IsDifferential => Marker is >= JpegMarker.Sof5 and <= JpegMarker.Sof7 or >= JpegMarker.Sof13 and <= JpegMarker.Sof15;

    /// <summary>
    /// Creates the frame from header fields that the caller validated: sampling factors 1 to 4, a width and height of 1 to 65,535 and 1 to
    /// 4 components.
    /// </summary>
    /// <param name="marker">The SOFn marker code.</param>
    /// <param name="precision">The sample precision.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="componentBytes">The component specification parameters of the header: three bytes per component (<c>Ci</c>, <c>Hi</c> and <c>Vi</c> packed, <c>Tqi</c>).</param>
    /// <returns>The frame.</returns>
    internal static JpegFrame Create(byte marker, int precision, int width, int height, ReadOnlySpan<byte> componentBytes)
    {
        int count = componentBytes.Length / 3;
        int maxH = 1;
        int maxV = 1;
        for (int i = 0; i < count; i++)
        {
            maxH = Math.Max(maxH, componentBytes[(3 * i) + 1] >> 4);
            maxV = Math.Max(maxV, componentBytes[(3 * i) + 1] & 15);
        }

        int mcusPerLine = CeilingDivide(width, 8 * maxH);
        int mcusPerColumn = CeilingDivide(height, 8 * maxV);
        var components = new JpegComponent[count];
        for (int i = 0; i < count; i++)
        {
            int h = componentBytes[(3 * i) + 1] >> 4;
            int v = componentBytes[(3 * i) + 1] & 15;
            int componentWidth = CeilingDivide(width * h, maxH);
            int componentHeight = CeilingDivide(height * v, maxV);
            components[i] = new JpegComponent(
                i,
                componentBytes[3 * i],
                h,
                v,
                componentBytes[(3 * i) + 2],
                componentWidth,
                componentHeight,
                CeilingDivide(componentWidth, 8),
                CeilingDivide(componentHeight, 8),
                mcusPerLine * h,
                mcusPerColumn * v);
        }

        return new JpegFrame(marker, precision, width, height, components, maxH, maxV, mcusPerLine, mcusPerColumn);
    }

    private static int CeilingDivide(int value, int divisor)
    {
        return (value + divisor - 1) / divisor;
    }
}
