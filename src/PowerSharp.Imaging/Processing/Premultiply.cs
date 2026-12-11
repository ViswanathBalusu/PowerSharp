// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Processing.Simd;

namespace PowerSharp.Imaging.Processing;

/// <summary>
/// Premultiplication of 8-bit alpha (spec 14 section 6.11.1, FR-IMG-580): <c>c' = div255(c × a)</c> with
/// <c>div255(x) = (x + 128 + ((x + 128) >> 8)) >> 8</c>, and the inverse <c>c = 0</c> when <c>a = 0</c>, else
/// <c>min(255, (c' × 255 + a ÷ 2) ÷ a)</c> with integer divisions. The row methods use <see cref="System.Runtime.Intrinsics.Vector128"/>
/// when the hardware accelerates it and a scalar path otherwise; both give the same bytes on every machine.
/// </summary>
/// <remarks>
/// The formulas are defined for 8-bit samples only, which is why the premultiplied formats are 8-bit
/// (<see cref="PixelFormat.Rgba32Premultiplied"/>, <see cref="PixelFormat.Bgra32Premultiplied"/>). Premultiplication loses
/// information: a pixel with a small alpha has few distinct colours, so unpremultiplying does not return the original colour.
/// </remarks>
public static class Premultiply
{
    /// <summary>Premultiplies one sample: <c>div255(color × alpha)</c>.</summary>
    /// <param name="color">The straight colour sample.</param>
    /// <param name="alpha">The alpha.</param>
    /// <returns>The premultiplied sample, never above <paramref name="alpha"/>.</returns>
    public static byte Apply(byte color, byte alpha)
    {
        return (byte)PixelKernels.Div255(color * alpha);
    }

    /// <summary>Unpremultiplies one sample: 0 when the alpha is 0, else <c>min(255, (c' × 255 + a ÷ 2) ÷ a)</c>.</summary>
    /// <param name="color">The premultiplied colour sample. A value above <paramref name="alpha"/> (invalid data) gives 255.</param>
    /// <param name="alpha">The alpha.</param>
    /// <returns>The straight colour sample.</returns>
    public static byte Remove(byte color, byte alpha)
    {
        return (byte)PixelKernels.Unpremultiply(color, alpha);
    }

    /// <summary>
    /// Premultiplies a row of four-byte pixels (<c>R, G, B, A</c> straight): the three colour samples are multiplied, the alpha is
    /// kept. With <paramref name="swapRedBlue"/> the first and third sample change places, which gives the layout of
    /// <see cref="PixelFormat.Bgra32Premultiplied"/>.
    /// </summary>
    /// <param name="source">The straight pixels; a multiple of four bytes.</param>
    /// <param name="destination">Receives the premultiplied pixels; at least as long as <paramref name="source"/>. It may be the same memory as <paramref name="source"/>, but must not otherwise overlap it.</param>
    /// <param name="swapRedBlue"><see langword="true"/> to exchange the first and third sample of every pixel.</param>
    /// <exception cref="ArgumentException">The length of <paramref name="source"/> is not a multiple of four, <paramref name="destination"/> is shorter, or the spans overlap other than exactly.</exception>
    public static void ApplyRow(ReadOnlySpan<byte> source, Span<byte> destination, bool swapRedBlue = false)
    {
        Check(source, destination);
        PixelKernels.PremultiplyRgba(source, destination.Slice(0, source.Length), swapRedBlue, SimdLevels.Best);
    }

    /// <summary>
    /// Unpremultiplies a row of four-byte pixels (<c>R, G, B, A</c> premultiplied): the colour samples are divided by the alpha, which
    /// is kept. With <paramref name="swapRedBlue"/> the first and third sample change places, which reads the layout of
    /// <see cref="PixelFormat.Bgra32Premultiplied"/>.
    /// </summary>
    /// <param name="source">The premultiplied pixels; a multiple of four bytes.</param>
    /// <param name="destination">Receives the straight pixels; at least as long as <paramref name="source"/>. It may be the same memory as <paramref name="source"/>, but must not otherwise overlap it.</param>
    /// <param name="swapRedBlue"><see langword="true"/> to exchange the first and third sample of every pixel.</param>
    /// <exception cref="ArgumentException">The length of <paramref name="source"/> is not a multiple of four, <paramref name="destination"/> is shorter, or the spans overlap other than exactly.</exception>
    public static void RemoveRow(ReadOnlySpan<byte> source, Span<byte> destination, bool swapRedBlue = false)
    {
        Check(source, destination);
        PixelKernels.UnpremultiplyRgba(source, destination.Slice(0, source.Length), swapRedBlue, SimdLevels.Best);
    }

    /// <summary>The forms with the kernels of one vector width for the equivalence tests (TR-IMG-018).</summary>
    internal static void ApplyRow(ReadOnlySpan<byte> source, Span<byte> destination, bool swapRedBlue, SimdLevel level)
    {
        Check(source, destination);
        PixelKernels.PremultiplyRgba(source, destination.Slice(0, source.Length), swapRedBlue, level);
    }

    /// <summary>The forms with the kernels of one vector width for the equivalence tests (TR-IMG-018).</summary>
    internal static void RemoveRow(ReadOnlySpan<byte> source, Span<byte> destination, bool swapRedBlue, SimdLevel level)
    {
        Check(source, destination);
        PixelKernels.UnpremultiplyRgba(source, destination.Slice(0, source.Length), swapRedBlue, level);
    }

    private static void Check(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        if ((source.Length & 3) != 0)
        {
            throw new ArgumentException("A row of four-byte pixels has a multiple of four bytes.", nameof(source));
        }

        if (destination.Length < source.Length)
        {
            throw new ArgumentException("The destination is shorter than the source.", nameof(destination));
        }

        if (source.Overlaps(destination.Slice(0, source.Length), out int offset) && offset != 0)
        {
            throw new ArgumentException("The destination overlaps the source other than exactly.", nameof(destination));
        }
    }
}
