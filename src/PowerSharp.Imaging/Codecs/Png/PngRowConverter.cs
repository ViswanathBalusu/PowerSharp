// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>
/// Turns the reconstructed samples of PNG scanlines into the pixels of a <see cref="PixelFormat"/> (FR-IMG-192, FR-IMG-211, FR-IMG-216,
/// FR-IMG-217, FR-IMG-225): unpacks 1-, 2- and 4-bit samples, scales them to 8 bits by bit replication, looks up palette entries (an
/// index beyond the palette is opaque black), applies the tRNS colour key and palette alpha, keeps 16-bit samples at 16 bits or rounds
/// them to 8 bits, and converts to the target layout with the formulas of spec 14 section 6.11.1.
/// </summary>
/// <remarks>
/// <para>
/// A pixel goes through four 16-bit samples, red, green, blue and alpha. An 8-bit value v is held as v × 257 and comes back as
/// (w × 255 + 32,767) ÷ 65,535, which is v again; a 16-bit sample reduced to 8 bits is round(v × 255 ÷ 65,535), the same formula
/// (FR-IMG-225). Gray from colour is (77 R + 150 G + 29 B + 128) >> 8; premultiplication is div255(c × a) (section 6.11.1). When the
/// target is the layout that the samples already have and there is no colour key, whole rows are copied (8-bit) or byte-swapped to
/// little-endian (16-bit) instead.
/// </para>
/// <para>
/// The indexed targets receive the palette indices themselves, repacked to the bits of the target; <see cref="CanProduce"/> says which
/// targets a header can give. The converter owns a pooled buffer of four samples per pixel of the widest row; dispose it to return it.
/// </para>
/// </remarks>
internal sealed class PngRowConverter : IDisposable
{
    private const int Opaque = 0xFFFF;

    private readonly PngColorType _colorType;
    private readonly int _bitDepth;
    private readonly PixelFormat _target;
    private readonly int _targetBytes;
    private readonly bool _hasKey;
    private readonly int _keyRed;
    private readonly int _keyGreen;
    private readonly int _keyBlue;
    private readonly ushort[]? _palette;
    private readonly bool _copiesRows;
    private readonly PngColorTransform? _transform;
    private ushort[]? _wide;

    /// <summary>Initializes a converter for one image.</summary>
    /// <param name="header">The header of the image.</param>
    /// <param name="target">The pixel format to produce; <see cref="CanProduce"/> holds for it.</param>
    /// <param name="palette">The PLTE entries of a palette image (three bytes each); empty for the other colour types.</param>
    /// <param name="paletteAlpha">The tRNS alpha of the first palette entries; empty when there is none.</param>
    /// <param name="key">The tRNS colour of a gray or RGB image, or <see langword="null"/>.</param>
    /// <param name="maxPixels">The most pixels that one call of <see cref="Convert"/> produces: the width of the decoded image.</param>
    /// <param name="transform">
    /// The change of colour that a colour chunk asks for (FR-IMG-218 to FR-IMG-220), applied to the samples after the unpacking and before
    /// the packing; <see langword="null"/> for none. The indexed targets receive the indices as they are, so it does not apply to them.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="target"/> cannot be produced from the image.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPixels"/> is negative or too large for one buffer.</exception>
    internal PngRowConverter(
        PngHeader header,
        PixelFormat target,
        ReadOnlySpan<byte> palette,
        ReadOnlySpan<byte> paletteAlpha,
        PngTransparentColor? key,
        int maxPixels,
        PngColorTransform? transform = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxPixels);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxPixels, Array.MaxLength / 4);
        if (!CanProduce(header, target))
        {
            throw new ArgumentException("The pixel format cannot be produced from this image.", nameof(target));
        }

        _colorType = header.ColorType;
        _bitDepth = header.BitDepth;
        _target = target;
        _targetBytes = target.GetBytesPerPixel();
        if (key is { } transparent && header.ColorType is PngColorType.Grayscale or PngColorType.Truecolor)
        {
            _hasKey = true;
            _keyRed = transparent.Red;
            _keyGreen = transparent.Green;
            _keyBlue = transparent.Blue;
        }

        if (header.ColorType == PngColorType.Indexed)
        {
            _palette = BuildPalette(palette, paletteAlpha);
        }

        _transform = IsIndexed(target) ? null : transform;
        _copiesRows = !_hasKey && _transform is null && NativeFormat(header) == target;
        if (!IsIndexed(target))
        {
            _wide = ArrayPool<ushort>.Shared.Rent(Math.Max(4, 4 * maxPixels));
        }
    }

    /// <summary>
    /// Gets the pixel format nearest the source (FR-IMG-192): the gray, gray and alpha, RGB or RGBA format of the bit depth of the image
    /// (8 bits for 1 to 8, 16 bits for 16), with an alpha sample when tRNS gives one, <see cref="PixelFormat.Rgba64"/> for 16-bit gray
    /// with alpha (there is no 16-bit gray and alpha format), and RGB or RGBA for palette images.
    /// </summary>
    /// <param name="header">The header of the image.</param>
    /// <param name="hasTransparency">Whether a valid tRNS chunk applies.</param>
    /// <returns>The pixel format.</returns>
    internal static PixelFormat GetNearestFormat(PngHeader header, bool hasTransparency)
    {
        bool wide = header.BitDepth == 16;
        return header.ColorType switch
        {
            PngColorType.Grayscale when hasTransparency => wide ? PixelFormat.Rgba64 : PixelFormat.GrayAlpha16,
            PngColorType.Grayscale => wide ? PixelFormat.Gray16 : PixelFormat.Gray8,
            PngColorType.Truecolor when hasTransparency => wide ? PixelFormat.Rgba64 : PixelFormat.Rgba32,
            PngColorType.Truecolor => wide ? PixelFormat.Rgb48 : PixelFormat.Rgb24,
            PngColorType.Indexed => hasTransparency ? PixelFormat.Rgba32 : PixelFormat.Rgb24,
            PngColorType.GrayscaleAlpha => wide ? PixelFormat.Rgba64 : PixelFormat.GrayAlpha16,
            _ => wide ? PixelFormat.Rgba64 : PixelFormat.Rgba32,
        };
    }

    /// <summary>
    /// Tells whether the converter produces a pixel format from an image: every format except <see cref="PixelFormat.Cmyk32"/>, whose
    /// conversion from RGB spec 14 section 6.11.1 does not define, and the indexed formats, which only a palette image whose indices fit
    /// gives.
    /// </summary>
    /// <param name="header">The header of the image.</param>
    /// <param name="target">The pixel format.</param>
    /// <returns><see langword="true"/> when the format can be produced.</returns>
    internal static bool CanProduce(PngHeader header, PixelFormat target)
    {
        return target switch
        {
            PixelFormat.Cmyk32 => false,
            PixelFormat.Indexed1 or PixelFormat.Indexed2 or PixelFormat.Indexed4 or PixelFormat.Indexed8 =>
                header.ColorType == PngColorType.Indexed && header.BitDepth <= target.GetBitsPerPixel(),
            _ => Enum.IsDefined(target),
        };
    }

    /// <summary>
    /// Converts the pixels of one reconstructed scanline that land in the decoded image (<paramref name="sampling"/>) and writes them to
    /// their places in a row of the image; the other pixels of the row are left as they are.
    /// </summary>
    /// <param name="scanline">The reconstructed bytes of the scanline, without the filter type byte.</param>
    /// <param name="sampling">Which pixels of the scanline land, and where.</param>
    /// <param name="row">The row of the decoded image, as <see cref="DecodeContext.GetRow"/> returns it.</param>
    /// <exception cref="ObjectDisposedException">The converter was disposed.</exception>
    internal void Convert(ReadOnlySpan<byte> scanline, PassSampling sampling, Span<byte> row)
    {
        if (sampling.Count == 0)
        {
            return;
        }

        if (IsIndexed(_target))
        {
            CopyIndices(scanline, sampling, row);
            return;
        }

        if (_copiesRows && sampling.IsIdentity)
        {
            CopyRow(scanline, row, sampling.Count);
            return;
        }

        ushort[] buffer = _wide ?? throw new ObjectDisposedException(nameof(PngRowConverter));
        Span<ushort> wide = buffer.AsSpan(0, 4 * sampling.Count);
        Expand(scanline, sampling.First, sampling.Step, wide);
        _transform?.Apply(wide);
        Pack(wide, row, sampling.Target, sampling.TargetStep);
    }

    /// <summary>Returns the pooled buffer.</summary>
    public void Dispose()
    {
        if (_wide is { } wide)
        {
            _wide = null;
            ArrayPool<ushort>.Shared.Return(wide);
        }
    }

    /// <summary>Scales an unsigned sample of 1, 2, 4 or 8 bits to 8 bits by bit replication (FR-IMG-225); for these depths that is v × 255 ÷ (2^depth − 1).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="bitDepth">The bits of the sample: 1, 2, 4 or 8.</param>
    /// <returns>The 8-bit value.</returns>
    internal static int ScaleTo8(int sample, int bitDepth)
    {
        return bitDepth switch
        {
            1 => sample * 0xFF,
            2 => sample * 0x55,
            4 => sample * 0x11,
            _ => sample,
        };
    }

    /// <summary>Reduces a 16-bit sample to 8 bits: round(v × 255 ÷ 65,535) (FR-IMG-225, spec 14 section 6.11.1).</summary>
    /// <param name="sample">The 16-bit sample.</param>
    /// <returns>The 8-bit value.</returns>
    internal static int To8(int sample)
    {
        return ((sample * 255) + 32_767) / 65_535;
    }

    private static PixelFormat? NativeFormat(PngHeader header)
    {
        bool wide = header.BitDepth == 16;
        return header.ColorType switch
        {
            PngColorType.Grayscale when header.BitDepth >= 8 => wide ? PixelFormat.Gray16 : PixelFormat.Gray8,
            PngColorType.Truecolor => wide ? PixelFormat.Rgb48 : PixelFormat.Rgb24,
            PngColorType.GrayscaleAlpha when !wide => PixelFormat.GrayAlpha16,
            PngColorType.TruecolorAlpha => wide ? PixelFormat.Rgba64 : PixelFormat.Rgba32,
            _ => null,
        };
    }

    /// <summary>Tells whether a pixel format holds palette indices.</summary>
    /// <param name="format">The pixel format.</param>
    /// <returns><see langword="true"/> for <see cref="PixelFormat.Indexed1"/> to <see cref="PixelFormat.Indexed8"/>.</returns>
    internal static bool IsIndexed(PixelFormat format)
    {
        return format is PixelFormat.Indexed1 or PixelFormat.Indexed2 or PixelFormat.Indexed4 or PixelFormat.Indexed8;
    }

    private static ushort[] BuildPalette(ReadOnlySpan<byte> palette, ReadOnlySpan<byte> paletteAlpha)
    {
        // Every index has an entry: those beyond the palette are opaque black (FR-IMG-216), those beyond tRNS opaque (FR-IMG-217).
        ushort[] table = new ushort[256 * 4];
        int entries = palette.Length / 3;
        for (int index = 0; index < 256; index++)
        {
            int at = index * 4;
            if (index < entries)
            {
                table[at] = (ushort)(palette[index * 3] * 257);
                table[at + 1] = (ushort)(palette[(index * 3) + 1] * 257);
                table[at + 2] = (ushort)(palette[(index * 3) + 2] * 257);
            }

            table[at + 3] = index < entries && index < paletteAlpha.Length ? (ushort)(paletteAlpha[index] * 257) : (ushort)Opaque;
        }

        return table;
    }

    private static int ReadPacked(ReadOnlySpan<byte> scanline, long pixel, int bits)
    {
        long bit = pixel * bits;
        int shift = 8 - bits - (int)(bit & 7);
        return (scanline[(int)(bit >> 3)] >> shift) & ((1 << bits) - 1);
    }

    private static void WritePacked(Span<byte> row, long pixel, int bits, int value)
    {
        long bit = pixel * bits;
        int shift = 8 - bits - (int)(bit & 7);
        int mask = ((1 << bits) - 1) << shift;
        ref byte target = ref row[(int)(bit >> 3)];
        target = (byte)((target & ~mask) | ((value << shift) & mask));
    }

    private void CopyRow(ReadOnlySpan<byte> scanline, Span<byte> row, int count)
    {
        int bytes = count * _targetBytes;
        if (_bitDepth == 16)
        {
            // PNG stores samples big-endian and the pixel formats little-endian; swapping the two bytes of each sample is the same on
            // every machine whatever its own byte order.
            BinaryPrimitives.ReverseEndianness(
                MemoryMarshal.Cast<byte, ushort>(scanline[..bytes]),
                MemoryMarshal.Cast<byte, ushort>(row[..bytes]));
        }
        else
        {
            scanline[..bytes].CopyTo(row);
        }
    }

    private void CopyIndices(ReadOnlySpan<byte> scanline, PassSampling sampling, Span<byte> row)
    {
        int targetBits = _target.GetBitsPerPixel();
        long source = sampling.First;
        long target = sampling.Target;
        for (int index = 0; index < sampling.Count; index++, source += sampling.Step, target += sampling.TargetStep)
        {
            int value = _bitDepth == 8 ? scanline[(int)source] : ReadPacked(scanline, source, _bitDepth);
            if (targetBits == 8)
            {
                row[(int)target] = (byte)value;
            }
            else
            {
                WritePacked(row, target, targetBits, value);
            }
        }
    }

    // Unpacks the pixels that land into four 16-bit samples each: red, green, blue, alpha.
    private void Expand(ReadOnlySpan<byte> scanline, int first, int step, Span<ushort> wide)
    {
        int count = wide.Length / 4;
        long pixel = first;
        switch (_colorType)
        {
            case PngColorType.Grayscale:
                for (int index = 0; index < count; index++, pixel += step)
                {
                    int raw = _bitDepth switch
                    {
                        16 => BinaryPrimitives.ReadUInt16BigEndian(scanline[(int)(pixel * 2)..]),
                        8 => scanline[(int)pixel],
                        _ => ReadPacked(scanline, pixel, _bitDepth),
                    };
                    int gray = _bitDepth == 16 ? raw : ScaleTo8(raw, _bitDepth) * 257;
                    int alpha = _hasKey && raw == _keyRed ? 0 : Opaque;
                    Store(wide, index, gray, gray, gray, alpha);
                }

                break;
            case PngColorType.Truecolor:
                for (int index = 0; index < count; index++, pixel += step)
                {
                    int red;
                    int green;
                    int blue;
                    if (_bitDepth == 16)
                    {
                        ReadOnlySpan<byte> at = scanline[(int)(pixel * 6)..];
                        red = BinaryPrimitives.ReadUInt16BigEndian(at);
                        green = BinaryPrimitives.ReadUInt16BigEndian(at[2..]);
                        blue = BinaryPrimitives.ReadUInt16BigEndian(at[4..]);
                    }
                    else
                    {
                        int at = (int)(pixel * 3);
                        red = scanline[at];
                        green = scanline[at + 1];
                        blue = scanline[at + 2];
                    }

                    int alpha = _hasKey && red == _keyRed && green == _keyGreen && blue == _keyBlue ? 0 : Opaque;
                    int scale = _bitDepth == 16 ? 1 : 257;
                    Store(wide, index, red * scale, green * scale, blue * scale, alpha);
                }

                break;
            case PngColorType.Indexed:
                ushort[] palette = _palette!;
                for (int index = 0; index < count; index++, pixel += step)
                {
                    int entry = (_bitDepth == 8 ? scanline[(int)pixel] : ReadPacked(scanline, pixel, _bitDepth)) * 4;
                    Store(wide, index, palette[entry], palette[entry + 1], palette[entry + 2], palette[entry + 3]);
                }

                break;
            case PngColorType.GrayscaleAlpha:
                for (int index = 0; index < count; index++, pixel += step)
                {
                    int gray;
                    int alpha;
                    if (_bitDepth == 16)
                    {
                        ReadOnlySpan<byte> at = scanline[(int)(pixel * 4)..];
                        gray = BinaryPrimitives.ReadUInt16BigEndian(at);
                        alpha = BinaryPrimitives.ReadUInt16BigEndian(at[2..]);
                    }
                    else
                    {
                        int at = (int)(pixel * 2);
                        gray = scanline[at] * 257;
                        alpha = scanline[at + 1] * 257;
                    }

                    Store(wide, index, gray, gray, gray, alpha);
                }

                break;
            default:
                for (int index = 0; index < count; index++, pixel += step)
                {
                    if (_bitDepth == 16)
                    {
                        ReadOnlySpan<byte> at = scanline[(int)(pixel * 8)..];
                        Store(
                            wide,
                            index,
                            BinaryPrimitives.ReadUInt16BigEndian(at),
                            BinaryPrimitives.ReadUInt16BigEndian(at[2..]),
                            BinaryPrimitives.ReadUInt16BigEndian(at[4..]),
                            BinaryPrimitives.ReadUInt16BigEndian(at[6..]));
                    }
                    else
                    {
                        int at = (int)(pixel * 4);
                        Store(wide, index, scanline[at] * 257, scanline[at + 1] * 257, scanline[at + 2] * 257, scanline[at + 3] * 257);
                    }
                }

                break;
        }
    }

    private static void Store(Span<ushort> wide, int index, int red, int green, int blue, int alpha)
    {
        Span<ushort> pixel = wide.Slice(index * 4, 4);
        pixel[0] = (ushort)red;
        pixel[1] = (ushort)green;
        pixel[2] = (ushort)blue;
        pixel[3] = (ushort)alpha;
    }

    // Writes four 16-bit samples per pixel to the target layout at pixel target, target + step, ... of the row.
    private void Pack(ReadOnlySpan<ushort> wide, Span<byte> row, int target, int step)
    {
        int count = wide.Length / 4;
        long position = (long)target * _targetBytes;
        long advance = (long)step * _targetBytes;
        for (int index = 0; index < count; index++, position += advance)
        {
            ReadOnlySpan<ushort> pixel = wide.Slice(index * 4, 4);
            Span<byte> output = row.Slice((int)position, _targetBytes);
            int red = pixel[0];
            int green = pixel[1];
            int blue = pixel[2];
            int alpha = pixel[3];
            switch (_target)
            {
                case PixelFormat.Gray8:
                    output[0] = (byte)Gray(To8(red), To8(green), To8(blue));
                    break;
                case PixelFormat.Gray16:
                    BinaryPrimitives.WriteUInt16LittleEndian(output, (ushort)Gray(red, green, blue));
                    break;
                case PixelFormat.GrayAlpha16:
                    output[0] = (byte)Gray(To8(red), To8(green), To8(blue));
                    output[1] = (byte)To8(alpha);
                    break;
                case PixelFormat.Rgb24:
                    output[0] = (byte)To8(red);
                    output[1] = (byte)To8(green);
                    output[2] = (byte)To8(blue);
                    break;
                case PixelFormat.Rgb48:
                    BinaryPrimitives.WriteUInt16LittleEndian(output, (ushort)red);
                    BinaryPrimitives.WriteUInt16LittleEndian(output[2..], (ushort)green);
                    BinaryPrimitives.WriteUInt16LittleEndian(output[4..], (ushort)blue);
                    break;
                case PixelFormat.Rgba32:
                    output[0] = (byte)To8(red);
                    output[1] = (byte)To8(green);
                    output[2] = (byte)To8(blue);
                    output[3] = (byte)To8(alpha);
                    break;
                case PixelFormat.Rgba64:
                    BinaryPrimitives.WriteUInt16LittleEndian(output, (ushort)red);
                    BinaryPrimitives.WriteUInt16LittleEndian(output[2..], (ushort)green);
                    BinaryPrimitives.WriteUInt16LittleEndian(output[4..], (ushort)blue);
                    BinaryPrimitives.WriteUInt16LittleEndian(output[6..], (ushort)alpha);
                    break;
                case PixelFormat.Rgba32Premultiplied:
                    {
                        int alpha8 = To8(alpha);
                        output[0] = (byte)Div255(To8(red) * alpha8);
                        output[1] = (byte)Div255(To8(green) * alpha8);
                        output[2] = (byte)Div255(To8(blue) * alpha8);
                        output[3] = (byte)alpha8;
                        break;
                    }

                default:
                    {
                        // Bgra32Premultiplied; the constructor admits no other target here.
                        int alpha8 = To8(alpha);
                        output[0] = (byte)Div255(To8(blue) * alpha8);
                        output[1] = (byte)Div255(To8(green) * alpha8);
                        output[2] = (byte)Div255(To8(red) * alpha8);
                        output[3] = (byte)alpha8;
                        break;
                    }
            }
        }
    }

    // Spec 14 section 6.11.1: gray = (77 R + 150 G + 29 B + 128) >> 8; equal samples give the sample back, at 8 or 16 bits.
    private static int Gray(int red, int green, int blue)
    {
        return ((77 * red) + (150 * green) + (29 * blue) + 128) >> 8;
    }

    // Spec 14 section 6.11.1: div255(x) = (x + 128 + ((x + 128) >> 8)) >> 8.
    private static int Div255(int value)
    {
        int biased = value + 128;
        return (biased + (biased >> 8)) >> 8;
    }
}
