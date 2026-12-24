// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading;

namespace PowerSharp.Imaging;

/// <summary>A pixel of an image as it is stored: straight red, green, blue and alpha.</summary>
/// <param name="R">The red channel.</param>
/// <param name="G">The green channel.</param>
/// <param name="B">The blue channel.</param>
/// <param name="A">The alpha channel.</param>
internal readonly record struct EffectBytes(byte R, byte G, byte B, byte A);

/// <summary>What an effect makes of a pixel. The implementations are structs, so that the loop over the pixels is compiled for each of them.</summary>
internal interface IPixelMap
{
    /// <summary>Gets the new pixel.</summary>
    EffectBytes Map(EffectBytes pixel);
}

/// <summary>
/// The colour effects as functions of bytes. PowerPoint works on 8-bit channels, so an effect has 256 values for each channel, or for each gray,
/// which are computed once with the formulas of <see cref="PowerPointEffects"/>, <see cref="AlphaKernels"/> and <see cref="ColorKernels"/>.
/// </summary>
internal static class PixelMaps
{
    /// <summary>Changes the pixels of an image, each after the rounding of <see cref="PowerPointEffects.Premultiplied(EffectBytes)"/>.</summary>
    internal static void Run<TMap>(RasterImage image, TMap map, CancellationToken cancellationToken)
        where TMap : struct, IPixelMap
    {
        for (int y = 0; y < image.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RunRow(MemoryMarshal.Cast<byte, EffectBytes>(image.GetRowSpan(y)), map);
        }
    }

    /// <summary>Changes the pixels of an image, several at once where the processor can.</summary>
    internal static void Run(RasterImage image, HlsMap map, CancellationToken cancellationToken)
    {
        for (int y = 0; y < image.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            map.MapRow(MemoryMarshal.Cast<byte, EffectBytes>(image.GetRowSpan(y)));
        }
    }

    // A method of its own, so that the runtime optimizes the loop during the first image and not after many.
    internal static void RunRow<TMap>(Span<EffectBytes> row, TMap map)
        where TMap : struct, IPixelMap
    {
        for (int i = 0; i < row.Length; i++)
        {
            EffectBytes source = row[i];
            row[i] = map.Map(source.A == byte.MaxValue ? source : PowerPointEffects.Premultiplied(source));
        }
    }

    /// <summary>Gets the bytes of a pixel that a formula gave.</summary>
    internal static EffectBytes ToBytes(EffectPixel pixel)
    {
        return new EffectBytes(ImageEffectKernels.ToByte(pixel.R), ImageEffectKernels.ToByte(pixel.G), ImageEffectKernels.ToByte(pixel.B), ImageEffectKernels.ToByte(pixel.A));
    }
}

/// <summary>An effect that computes each channel from that channel only.</summary>
internal readonly struct ChannelMap : IPixelMap
{
    private readonly EffectBytes[] _values;

    internal ChannelMap(Func<EffectPixel, EffectPixel> kernel)
    {
        _values = new EffectBytes[256];
        for (int i = 0; i < _values.Length; i++)
        {
            double value = i / 255.0;
            _values[i] = PixelMaps.ToBytes(kernel(new EffectPixel(value, value, value, value)));
        }
    }

    public EffectBytes Map(EffectBytes pixel)
    {
        EffectBytes[] values = _values;
        return new EffectBytes(values[pixel.R].R, values[pixel.G].G, values[pixel.B].B, values[pixel.A].A);
    }
}

/// <summary>An effect that computes the colour from the gray of the pixel and keeps the alpha.</summary>
internal readonly struct GrayMap : IPixelMap
{
    private readonly EffectBytes[] _colors;

    internal GrayMap(Func<EffectPixel, EffectPixel> kernel)
    {
        _colors = new EffectBytes[256];
        for (int i = 0; i < _colors.Length; i++)
        {
            double value = i / 255.0;
            _colors[i] = PixelMaps.ToBytes(kernel(new EffectPixel(value, value, value, 1)));
        }
    }

    public EffectBytes Map(EffectBytes pixel)
    {
        EffectBytes color = _colors[PowerPointEffects.Gray(pixel.R, pixel.G, pixel.B)];
        return new EffectBytes(color.R, color.G, color.B, pixel.A);
    }
}

/// <summary>An effect that gives the pixels near one colour another colour.</summary>
/// <param name="from">The colour that is looked for.</param>
/// <param name="to">The colour that takes its place.</param>
/// <param name="near">How far a channel may be from that colour.</param>
/// <param name="useAlpha">Whether the alpha takes part.</param>
internal readonly struct ColorChangeMap(EffectBytes from, EffectBytes to, int near, bool useAlpha) : IPixelMap
{
    public EffectBytes Map(EffectBytes pixel)
    {
        return Math.Abs(pixel.R - from.R) <= near
            && Math.Abs(pixel.G - from.G) <= near
            && Math.Abs(pixel.B - from.B) <= near
            && (!useAlpha || Math.Abs(pixel.A - from.A) <= near)
                ? new EffectBytes(to.R, to.G, to.B, useAlpha ? to.A : pixel.A)
                : pixel;
    }
}

/// <summary>
/// An effect that changes the hue, the lightness and the saturation of a pixel, each from its own value, on the integer scale of Windows (RGB 0 to
/// 255; hue, lightness and saturation 0 to 240).
/// </summary>
internal readonly struct HlsMap : IPixelMap
{
    private const int Scale = PowerPointEffects.Scale;
    private const int ReciprocalBits = 25;

    // The reciprocals of the divisors, rounded up. A product with a number below 2^16, shifted, is the quotient for every divisor below 2^9.
    private static readonly uint[] s_reciprocals = CreateReciprocals();

    // The share of the higher level in a channel, in fortieths, for a hue; red is a third of the circle before it and blue one after it.
    private static readonly byte[] s_shares = CreateShares();

    // The level of 0 to 240 as a byte.
    private static readonly byte[] s_levels = CreateLevels();

    private readonly byte[] _hues;
    private readonly byte[] _lightnesses;
    private readonly byte[] _saturations;

    internal HlsMap(Func<int, int> hue, Func<int, int> lightness, Func<int, int> saturation)
    {
        _hues = new byte[Scale];
        for (int i = 0; i < _hues.Length; i++)
        {
            _hues[i] = (byte)(((hue(i) % Scale) + Scale) % Scale);
        }

        _lightnesses = new byte[Scale + 1];
        _saturations = new byte[Scale + 1];
        for (int i = 0; i <= Scale; i++)
        {
            _lightnesses[i] = (byte)lightness(i);
            _saturations[i] = (byte)saturation(i);
        }
    }

    public EffectBytes Map(EffectBytes pixel)
    {
        int max = Math.Max(pixel.R, Math.Max(pixel.G, pixel.B));
        int min = Math.Min(pixel.R, Math.Min(pixel.G, pixel.B));
        int sum = max + min;
        int range = max - min;
        int own = ((sum * Scale) + 255) / 510;
        int lightness = _lightnesses[own];
        int divisor = own <= Scale / 2 ? sum : 510 - sum;
        int saturation = _saturations[range == 0 ? 0 : Divide((range * Scale) + (divisor / 2), divisor)];
        if (saturation == 0)
        {
            byte gray = (byte)(lightness * 255 / Scale);
            return new EffectBytes(gray, gray, gray, pixel.A);
        }

        int upper = lightness <= Scale / 2
            ? ((lightness * (Scale + saturation)) + (Scale / 2)) / Scale
            : lightness + saturation - (((lightness * saturation) + (Scale / 2)) / Scale);
        int lower = (2 * lightness) - upper;
        int difference = upper - lower;
        int hue = _hues[range == 0 ? PowerPointEffects.GrayHue : HueOf(pixel, max, range)];
        return new EffectBytes(Channel(hue + (2 * Scale / 3)), Channel(hue + (Scale / 3)), Channel(hue), pixel.A);

        byte Channel(int place)
        {
            return s_levels[lower + (((difference * s_shares[place]) + (Scale / 12)) / (Scale / 6))];
        }
    }

    /// <summary>Changes the pixels of a row.</summary>
    internal void MapRow(Span<EffectBytes> row)
    {
        int done = 0;
        if (Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian)
        {
            var opaque = Vector128.Create(0xFF000000u);
            Span<uint> pixels = MemoryMarshal.Cast<EffectBytes, uint>(row);
            for (; done + Vector128<uint>.Count <= pixels.Length; done += Vector128<uint>.Count)
            {
                Span<uint> four = pixels.Slice(done, Vector128<uint>.Count);
                var source = Vector128.Create<uint>(four);
                if ((source & opaque) == opaque)
                {
                    (MapFour(source.AsInt32()).AsUInt32() | opaque).CopyTo(four);
                }
                else
                {
                    PixelMaps.RunRow(row.Slice(done, Vector128<uint>.Count), this);
                }
            }
        }

        PixelMaps.RunRow(row[done..], this);
    }

    // What Map does with each of four opaque pixels, without the alpha.
    private Vector128<int> MapFour(Vector128<int> pixels)
    {
        var channel = Vector128.Create(255);
        var scale = Vector128.Create(Scale);
        var middle = Vector128.Create(Scale / 2);
        var third = Vector128.Create(Scale / 3);
        Vector128<int> red = pixels & channel;
        Vector128<int> green = (pixels >>> 8) & channel;
        Vector128<int> blue = (pixels >>> 16) & channel;
        var max = Vector128.Max(red, Vector128.Max(green, blue));
        var min = Vector128.Min(red, Vector128.Min(green, blue));
        Vector128<int> sum = max + min;
        Vector128<int> range = max - min;
        Vector128<int> own = Quotient((sum * Scale) + channel, Vector128.Create(510));
        Vector128<int> lightness = Look(_lightnesses, own);
        var divisor = Vector128.ConditionalSelect(Vector128.LessThanOrEqual(own, middle), sum, Vector128.Create(510) - sum);
        Vector128<int> saturation = Look(_saturations, Quotient((range * Scale) + (divisor >>> 1), divisor));

        Vector128<int> half = range >>> 1;
        Vector128<int> fromRed = Quotient(((max - red) * (Scale / 6)) + half, range);
        Vector128<int> fromGreen = Quotient(((max - green) * (Scale / 6)) + half, range);
        Vector128<int> fromBlue = Quotient(((max - blue) * (Scale / 6)) + half, range);
        var hue = Vector128.ConditionalSelect(Vector128.Equals(green, max), third + fromRed - fromBlue, third + third + fromGreen - fromRed);
        hue = Vector128.ConditionalSelect(Vector128.Equals(red, max), fromBlue - fromGreen, hue);
        hue += Vector128.LessThan(hue, Vector128<int>.Zero) & scale;
        hue = Vector128.ConditionalSelect(Vector128.Equals(range, Vector128<int>.Zero), Vector128.Create(PowerPointEffects.GrayHue), Turn(hue));
        hue = Look(_hues, hue);

        var upper = Vector128.ConditionalSelect(
            Vector128.LessThanOrEqual(lightness, middle),
            Quotient((lightness * (scale + saturation)) + middle, scale),
            lightness + saturation - Quotient((lightness * saturation) + middle, scale));
        Vector128<int> lower = lightness + lightness - upper;
        Vector128<int> difference = upper - lower;

        // The hue 0 is red, whose share of the higher level starts to fall there; green follows and blue comes before.
        Vector128<int> color = Channel(Turn(hue + third)) | (Channel(hue) << 8) | (Channel(Turn(hue + third + third)) << 16);
        Vector128<int> gray = Quotient(lightness * 255, scale);
        return Vector128.ConditionalSelect(Vector128.Equals(saturation, Vector128<int>.Zero), gray | (gray << 8) | (gray << 16), color);

        Vector128<int> Channel(Vector128<int> at)
        {
            var share = Vector128.Min(Vector128.Max(Vector128.Min(at, Vector128.Create(2 * Scale / 3) - at), Vector128<int>.Zero), Vector128.Create(Scale / 6));
            Vector128<int> level = lower + Quotient((difference * share) + Vector128.Create(Scale / 12), Vector128.Create(Scale / 6));
            return Quotient((level * 255) + middle, scale);
        }

        Vector128<int> Turn(Vector128<int> angle)
        {
            return angle - (Vector128.GreaterThanOrEqual(angle, scale) & scale);
        }
    }

    // The integer quotient. The dividends are below 2^17 and the quotients at most 255, so that no quotient is as near to the next integer as the
    // rounding of a float reaches. Nothing divided by 0 is 0.
    private static Vector128<int> Quotient(Vector128<int> dividend, Vector128<int> divisor)
    {
        return Vector128.ConvertToInt32(Vector128.ConvertToSingle(dividend) / Vector128.ConvertToSingle(divisor));
    }

    private static Vector128<int> Look(byte[] table, Vector128<int> places)
    {
        return Vector128.Create((int)table[places[0]], table[places[1]], table[places[2]], table[places[3]]);
    }

    private static int HueOf(EffectBytes pixel, int max, int range)
    {
        int half = range / 2;
        int hue = pixel.R == max
            ? Divide(((max - pixel.B) * (Scale / 6)) + half, range) - Divide(((max - pixel.G) * (Scale / 6)) + half, range)
            : pixel.G == max
                ? (Scale / 3) + Divide(((max - pixel.R) * (Scale / 6)) + half, range) - Divide(((max - pixel.B) * (Scale / 6)) + half, range)
                : (2 * Scale / 3) + Divide(((max - pixel.G) * (Scale / 6)) + half, range) - Divide(((max - pixel.R) * (Scale / 6)) + half, range);
        return hue < 0 ? hue + Scale : hue >= Scale ? hue - Scale : hue;
    }

    private static int Divide(int value, int divisor)
    {
        return (int)(((ulong)(uint)value * s_reciprocals[divisor]) >> ReciprocalBits);
    }

    private static uint[] CreateReciprocals()
    {
        uint[] result = new uint[512];
        for (uint i = 1; i < result.Length; i++)
        {
            result[i] = ((1u << ReciprocalBits) + i - 1) / i;
        }

        return result;
    }

    private static byte[] CreateShares()
    {
        // The places start a third of the circle before the hue 0, which is that of blue.
        byte[] result = new byte[Scale + (2 * Scale / 3)];
        for (int i = 0; i < result.Length; i++)
        {
            int at = (i + (2 * Scale / 3)) % Scale;
            result[i] = (byte)(at < Scale / 6 ? at : at < Scale / 2 ? Scale / 6 : at < 2 * Scale / 3 ? (2 * Scale / 3) - at : 0);
        }

        return result;
    }

    private static byte[] CreateLevels()
    {
        byte[] result = new byte[Scale + 1];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = (byte)(((i * 255) + (Scale / 2)) / Scale);
        }

        return result;
    }
}
