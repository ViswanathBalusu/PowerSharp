// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;

namespace PowerSharp.Rendering.Raster.Compositing;

/// <summary>
/// The division by 255 of every premultiplied 8-bit product of the rasterizer (spec 25 section 6.4, FR-RAS-046, RR-RAS-003, RR-RAS-012).
/// </summary>
/// <remarks>
/// <para>
/// div255(x) = (x + 128 + ((x + 128) >> 8)) >> 8. For every x from 0 to 65,025 (255 × 255, the largest product of two 8-bit values) it
/// equals round(x ÷ 255), and because x ÷ 255 is never a half-integer, there is no tie to break. The formula needs 16-bit lanes only:
/// x + 128 is at most 65,153 and adding its high byte (at most 254) gives at most 65,407, so the <c>Vector128</c> kernels compute it
/// in <see cref="ushort"/> lanes without overflow and give the same bits as the scalar kernels. The native core uses the same formula
/// (spec 25 section 6.4).
/// </para>
/// <para>The functions are pure and culture-free; they are the only rounding of the span compositor.</para>
/// </remarks>
internal static class Div255
{
    /// <summary>The largest argument for which <see cref="Divide(int)"/> is round(x ÷ 255): 255 × 255.</summary>
    internal const int MaxProduct = 255 * 255;

    /// <summary>Divides a product of two 8-bit values by 255, rounded to the nearest integer.</summary>
    /// <param name="x">The product, from 0 to <see cref="MaxProduct"/> (65,025).</param>
    /// <returns>round(x ÷ 255), from 0 to 255 for an argument in range.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Divide(int x)
    {
        int y = x + 128;
        return (y + (y >> 8)) >> 8;
    }

    /// <summary>Multiplies two 8-bit values and divides the product by 255: round(a × b ÷ 255).</summary>
    /// <param name="a">The first value.</param>
    /// <param name="b">The second value; 255 leaves <paramref name="a"/> unchanged.</param>
    /// <returns>The 8-bit product.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte Multiply(byte a, byte b)
    {
        return (byte)Divide(a * b);
    }
}
