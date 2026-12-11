// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>One component of the frame that the JPEG encoder writes.</summary>
/// <param name="Id">The component identifier (1 = Y, 2 = Cb, 3 = Cr).</param>
/// <param name="Horizontal">The horizontal sampling factor.</param>
/// <param name="Vertical">The vertical sampling factor.</param>
/// <param name="TableSlot">The quantization table slot and the Huffman table slot of the component: 0 for luminance, 1 for chrominance.</param>
internal readonly record struct JpegEncodeComponent(byte Id, int Horizontal, int Vertical, int TableSlot);

/// <summary>
/// Turns the pixels of an image into the quantized blocks of a baseline JPEG frame, one row of MCUs at a time (ITU-T T.81 annex A, JFIF,
/// T.871; FR-IMG-270, FR-IMG-273, FR-IMG-274): composites pixels with alpha onto the background, converts to YCbCr with the full-range
/// BT.601 coefficients of T.871 in 16-bit fixed point, repeats the last pixel of the row and the last row to fill the MCUs, averages the
/// chroma samples over their box (rounding half up), level-shifts, transforms (<see cref="ForwardDct"/>) and quantizes.
/// </summary>
/// <remarks>
/// <para>
/// A row of MCUs is computed from the image alone, so the encoder can ask for every row twice: once to count the symbols for optimal Huffman
/// tables and once to write them, without keeping the blocks of the whole image.
/// </para>
/// <para>
/// The blocks of one MCU follow the order of the scan (T.81 A.2.3): the components in frame order, and per component its blocks row by row.
/// </para>
/// </remarks>
internal sealed class JpegBlockSource
{
    private const int FixedBits = 16;
    private const int Half = 1 << (FixedBits - 1);
    private const int Offset = 128 << FixedBits;

    // The full-range BT.601 forward transform of T.871 in 16-bit fixed point. The chroma tables carry the offset of 128 and the rounding
    // constant of one half less one unit, so that 255 is the largest result and 0 the smallest (the rounding of the reference encoders).
    private static readonly int[] s_yRed = BuildTable(19_595, 0);
    private static readonly int[] s_yGreen = BuildTable(38_470, 0);
    private static readonly int[] s_yBlue = BuildTable(7_471, Half);
    private static readonly int[] s_cbRed = BuildTable(-11_059, 0);
    private static readonly int[] s_cbGreen = BuildTable(-21_709, 0);
    private static readonly int[] s_cbBlue = BuildTable(32_768, Offset + Half - 1);
    private static readonly int[] s_crRed = BuildTable(32_768, Offset + Half - 1);
    private static readonly int[] s_crGreen = BuildTable(-27_439, 0);
    private static readonly int[] s_crBlue = BuildTable(-5_329, 0);

    private readonly RasterImage _image;
    private readonly JpegEncodeComponent[] _components;
    private readonly ushort[][] _quantization;
    private readonly bool _gray;
    private readonly Rgba32 _background;
    private readonly int _horizontalMax;
    private readonly int _verticalMax;
    private readonly int _paddedWidth;
    private readonly byte[] _flat;
    private readonly byte[] _luma;
    private readonly byte[]? _cb;
    private readonly byte[]? _cr;
    private readonly byte[]?[] _planes;
    private readonly int[] _planeWidths;
    private readonly short[] _blocks;
    private readonly int[] _blockComponents;
    private readonly int[] _scratch = new int[ForwardDct.BlockLength];

    /// <summary>Initializes the source.</summary>
    /// <param name="image">The image; its pixel format is one that the encoder accepts.</param>
    /// <param name="components">The components of the frame; one for gray, else three with the luminance first.</param>
    /// <param name="quantization">The quantization tables in zigzag order by table slot.</param>
    /// <param name="background">The colour that pixels with alpha are composited on.</param>
    internal JpegBlockSource(RasterImage image, JpegEncodeComponent[] components, ushort[][] quantization, Rgba32 background)
    {
        _image = image;
        _components = components;
        _quantization = quantization;
        _background = background;
        _gray = components.Length == 1;
        Width = image.Width;
        Height = image.Height;
        foreach (JpegEncodeComponent component in components)
        {
            _horizontalMax = Math.Max(_horizontalMax, component.Horizontal);
            _verticalMax = Math.Max(_verticalMax, component.Vertical);
        }

        McuWidth = 8 * _horizontalMax;
        McuHeight = 8 * _verticalMax;
        McusPerRow = (Width + McuWidth - 1) / McuWidth;
        McuRows = (Height + McuHeight - 1) / McuHeight;
        _paddedWidth = McusPerRow * McuWidth;
        _flat = new byte[Width * (_gray ? 1 : 3)];
        _luma = new byte[_paddedWidth * McuHeight];
        _planes = new byte[]?[components.Length];
        _planeWidths = new int[components.Length];
        _planes[0] = _luma;
        _planeWidths[0] = _paddedWidth;
        if (!_gray)
        {
            _cb = new byte[_paddedWidth * McuHeight];
            _cr = new byte[_paddedWidth * McuHeight];
            for (int c = 1; c < components.Length; c++)
            {
                int factorX = _horizontalMax / components[c].Horizontal;
                int factorY = _verticalMax / components[c].Vertical;
                _planeWidths[c] = _paddedWidth / factorX;
                _planes[c] = new byte[_planeWidths[c] * (McuHeight / factorY)];
            }
        }

        int blocks = 0;
        foreach (JpegEncodeComponent component in components)
        {
            blocks += component.Horizontal * component.Vertical;
        }

        BlocksPerMcu = blocks;
        _blockComponents = new int[blocks];
        int index = 0;
        for (int c = 0; c < components.Length; c++)
        {
            for (int i = 0; i < components[c].Horizontal * components[c].Vertical; i++)
            {
                _blockComponents[index++] = c;
            }
        }

        _blocks = new short[McusPerRow * BlocksPerMcu * ForwardDct.BlockLength];
    }

    /// <summary>Gets the width of the image in pixels.</summary>
    internal int Width { get; }

    /// <summary>Gets the height of the image in pixels.</summary>
    internal int Height { get; }

    /// <summary>Gets the width of an MCU in pixels.</summary>
    internal int McuWidth { get; }

    /// <summary>Gets the height of an MCU in pixels.</summary>
    internal int McuHeight { get; }

    /// <summary>Gets the number of MCUs in a row.</summary>
    internal int McusPerRow { get; }

    /// <summary>Gets the number of rows of MCUs.</summary>
    internal int McuRows { get; }

    /// <summary>Gets the number of blocks in an MCU.</summary>
    internal int BlocksPerMcu { get; }

    /// <summary>Gets, for each block of an MCU in scan order, the index of its component.</summary>
    internal ReadOnlySpan<int> BlockComponents => _blockComponents;

    /// <summary>Gets a value indicating whether a pixel with alpha below the maximum was composited so far.</summary>
    internal bool SawTranslucency { get; private set; }

    /// <summary>
    /// Computes the blocks of one row of MCUs.
    /// </summary>
    /// <param name="mcuRow">The row, 0 to <see cref="McuRows"/> - 1.</param>
    /// <returns>The quantized blocks in zigzag order, 64 values each, for the MCUs of the row from left to right; valid until the next call.</returns>
    internal ReadOnlySpan<short> GetMcuRow(int mcuRow)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(mcuRow);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(mcuRow, McuRows);
        FillPlanes(mcuRow);
        Subsample();
        TransformBlocks();
        return _blocks;
    }

    private void FillPlanes(int mcuRow)
    {
        int top = mcuRow * McuHeight;
        for (int r = 0; r < McuHeight; r++)
        {
            int y = Math.Min(top + r, Height - 1);
            ReadOnlySpan<byte> pixels = FetchRow(y);
            int offset = r * _paddedWidth;
            if (_gray)
            {
                pixels[..Width].CopyTo(_luma.AsSpan(offset));
            }
            else
            {
                ConvertRow(pixels, offset);
            }

            // The last pixel fills the rest of the last MCU.
            int fill = _paddedWidth - Width;
            if (fill > 0)
            {
                _luma.AsSpan(offset + Width, fill).Fill(_luma[offset + Width - 1]);
                if (!_gray)
                {
                    _cb.AsSpan(offset + Width, fill).Fill(_cb![offset + Width - 1]);
                    _cr.AsSpan(offset + Width, fill).Fill(_cr![offset + Width - 1]);
                }
            }
        }
    }

    private void ConvertRow(ReadOnlySpan<byte> pixels, int offset)
    {
        byte[] cb = _cb!;
        byte[] cr = _cr!;
        for (int x = 0; x < Width; x++)
        {
            int red = pixels[x * 3];
            int green = pixels[(x * 3) + 1];
            int blue = pixels[(x * 3) + 2];
            _luma[offset + x] = (byte)((s_yRed[red] + s_yGreen[green] + s_yBlue[blue]) >> FixedBits);
            cb[offset + x] = (byte)((s_cbRed[red] + s_cbGreen[green] + s_cbBlue[blue]) >> FixedBits);
            cr[offset + x] = (byte)((s_crRed[red] + s_crGreen[green] + s_crBlue[blue]) >> FixedBits);
        }
    }

    // The pixels of one row as gray bytes or RGB triples: alpha is composited on the background, 16-bit samples are reduced to 8 bits.
    private ReadOnlySpan<byte> FetchRow(int y)
    {
        ReadOnlySpan<byte> row = _image.GetRowSpan(y);
        PixelFormat format = _image.PixelFormat;
        switch (format)
        {
            case PixelFormat.Gray8:
            case PixelFormat.Rgb24:
                return row;
            case PixelFormat.Gray16:
            case PixelFormat.Rgb48:
                PixelConverter.ConvertRow(row, format, _flat, _gray ? PixelFormat.Gray8 : PixelFormat.Rgb24, Width);
                return _flat;
            default:
                if (HasTranslucency(row, format))
                {
                    SawTranslucency = true;
                }

                AlphaFlatten.FlattenRow(row, format, _flat, _gray ? PixelFormat.Gray8 : PixelFormat.Rgb24, Width, _background);
                return _flat;
        }
    }

    private bool HasTranslucency(ReadOnlySpan<byte> row, PixelFormat format)
    {
        switch (format)
        {
            case PixelFormat.GrayAlpha16:
                for (int x = 0; x < Width; x++)
                {
                    if (row[(x * 2) + 1] != 255)
                    {
                        return true;
                    }
                }

                return false;
            case PixelFormat.Rgba64:
                for (int x = 0; x < Width; x++)
                {
                    // The alpha reduced to 8 bits by the rule of the pixel converter, (v × 255 + 32,767) ÷ 65,535.
                    int alpha = BinaryPrimitives.ReadUInt16LittleEndian(row[((x * 8) + 6)..]);
                    if (((alpha * 255) + 32_767) / 65_535 != 255)
                    {
                        return true;
                    }
                }

                return false;
            default:
                // Rgba32, Rgba32Premultiplied and Bgra32Premultiplied keep alpha in the fourth byte.
                for (int x = 0; x < Width; x++)
                {
                    if (row[(x * 4) + 3] != 255)
                    {
                        return true;
                    }
                }

                return false;
        }
    }

    // The chroma planes: the box average of the full-resolution samples, rounded half up.
    private void Subsample()
    {
        if (_gray)
        {
            return;
        }

        for (int c = 1; c < _components.Length; c++)
        {
            byte[] source = c == 1 ? _cb! : _cr!;
            byte[] target = _planes[c]!;
            int factorX = _horizontalMax / _components[c].Horizontal;
            int factorY = _verticalMax / _components[c].Vertical;
            int targetWidth = _planeWidths[c];
            int targetHeight = McuHeight / factorY;
            int area = factorX * factorY;
            for (int y = 0; y < targetHeight; y++)
            {
                for (int x = 0; x < targetWidth; x++)
                {
                    int sum = 0;
                    for (int j = 0; j < factorY; j++)
                    {
                        int line = (((y * factorY) + j) * _paddedWidth) + (x * factorX);
                        for (int i = 0; i < factorX; i++)
                        {
                            sum += source[line + i];
                        }
                    }

                    target[(y * targetWidth) + x] = (byte)((sum + (area >> 1)) / area);
                }
            }
        }
    }

    private void TransformBlocks()
    {
        Span<int> work = _scratch;
        for (int mcu = 0; mcu < McusPerRow; mcu++)
        {
            int block = mcu * BlocksPerMcu;
            for (int c = 0; c < _components.Length; c++)
            {
                JpegEncodeComponent component = _components[c];
                byte[] plane = _planes[c]!;
                int planeWidth = _planeWidths[c];
                ushort[] table = _quantization[component.TableSlot];
                for (int by = 0; by < component.Vertical; by++)
                {
                    for (int bx = 0; bx < component.Horizontal; bx++)
                    {
                        int x0 = ((mcu * component.Horizontal) + bx) * 8;
                        int y0 = by * 8;
                        for (int j = 0; j < 8; j++)
                        {
                            int line = ((y0 + j) * planeWidth) + x0;
                            for (int i = 0; i < 8; i++)
                            {
                                work[(j * 8) + i] = plane[line + i] - 128;
                            }
                        }

                        ForwardDct.Transform(work);
                        ForwardDct.Quantize(work, table, _blocks.AsSpan(block * ForwardDct.BlockLength, ForwardDct.BlockLength));
                        block++;
                    }
                }
            }
        }
    }

    private static int[] BuildTable(int coefficient, int constant)
    {
        int[] table = new int[256];
        for (int value = 0; value < table.Length; value++)
        {
            table[value] = (coefficient * value) + constant;
        }

        return table;
    }
}
