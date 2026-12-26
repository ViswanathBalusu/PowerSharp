// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace PowerSharp.Rendering.Raster.Images;

/// <summary>The <see cref="Vector256"/> kernel of bilinear sampling (spec 25, NFR-RAS-009, RR-RAS-012, T25.17.02): four pixels per step.</summary>
/// <remarks>
/// It does what <see cref="Samplers.Bilinear"/> does for each pixel: the coordinates become fixed point with 8 bits of fraction by the same operations in double precision, and the four texels are
/// mixed with integers, so the bytes are those of the scalar code. The first mix fits in 16 bits (255 × 256), the second needs 32.
/// </remarks>
internal static class SamplerKernels
{
    /// <summary>The number of pixels per step.</summary>
    internal const int Lanes = 4;

    // Coordinates are cut to this magnitude, as Samplers does.
    private const double Limit = 1 << 22;

    // 2^52 + 2^51: added to a whole number of small magnitude it leaves that number, in two's complement, in the low bits.
    private const double WholeBits = 6755399441055744.0;

    /// <summary>Samples four pixels.</summary>
    /// <param name="grid">The texels.</param>
    /// <param name="x">The horizontal texel coordinates.</param>
    /// <param name="y">The vertical texel coordinates.</param>
    /// <param name="visible">All bits set in the lanes that are painted, zero in those that become transparent.</param>
    /// <param name="pixels">Receives 16 bytes.</param>
    internal static void BilinearVector256(in TexelGrid grid, Vector256<double> x, Vector256<double> y, Vector256<ulong> visible, Span<byte> pixels)
    {
        Vector256<long> fixedX = Split(x);
        Vector256<long> fixedY = Split(y);
        Vector128<int> columns = Texels(fixedX);
        Vector128<int> rows = Texels(fixedY);
        Vector256<ushort> weightX = Weights(fixedX);
        Vector256<ushort> weightY = Weights(fixedY);

        Quad(in grid, columns.GetElement(0), rows.GetElement(0), out uint a00, out uint a10, out uint a01, out uint a11);
        Quad(in grid, columns.GetElement(1), rows.GetElement(1), out uint b00, out uint b10, out uint b01, out uint b11);
        Quad(in grid, columns.GetElement(2), rows.GetElement(2), out uint c00, out uint c10, out uint c01, out uint c11);
        Quad(in grid, columns.GetElement(3), rows.GetElement(3), out uint d00, out uint d10, out uint d01, out uint d11);

        var whole = Vector256.Create((ushort)256);
        Vector256<ushort> inverseX = whole - weightX;
        Vector256<ushort> inverseY = whole - weightY;
        Vector256<ushort> top = (Widen(a00, b00, c00, d00) * inverseX) + (Widen(a10, b10, c10, d10) * weightX);
        Vector256<ushort> bottom = (Widen(a01, b01, c01, d01) * inverseX) + (Widen(a11, b11, c11, d11) * weightX);

        var round = Vector256.Create(32768u);
        Vector256<uint> low = ((Vector256.WidenLower(top) * Vector256.WidenLower(inverseY)) + (Vector256.WidenLower(bottom) * Vector256.WidenLower(weightY)) + round) >> 16;
        Vector256<uint> high = ((Vector256.WidenUpper(top) * Vector256.WidenUpper(inverseY)) + (Vector256.WidenUpper(bottom) * Vector256.WidenUpper(weightY)) + round) >> 16;
        Vector256<ushort> mixed = Vector256.Narrow(low, high) & visible.AsUInt16();
        Vector128.Narrow(mixed.GetLower(), mixed.GetUpper()).CopyTo(pixels);
    }

    // Samplers.Split before the parts are taken: floor((bound(c) − 0.5) × 256) in the low bits of each lane.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<long> Split(Vector256<double> coordinate)
    {
        var high = Vector256.Create(Limit);
        var low = Vector256.Create(-Limit);
        var bound = Vector256.ConditionalSelect(Vector256.LessThan(coordinate, low), low, coordinate);
        bound = Vector256.ConditionalSelect(Vector256.GreaterThan(bound, high), high, bound);

        // Only NaN differs from itself; it becomes 0.
        bound &= Vector256.Equals(coordinate, coordinate);
        return (Vector256.Floor((bound - Vector256.Create(0.5)) * Vector256.Create(256.0)) + Vector256.Create(WholeBits)).AsInt64();
    }

    // The texel numbers: the low 32 bits of each lane, shifted with their sign.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Texels(Vector256<long> value)
    {
        return Vector256.Narrow(value, value).GetLower() >> 8;
    }

    // The fraction of each pixel in the 16-bit lanes of its four channels.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<ushort> Weights(Vector256<long> value)
    {
        Vector256<long> fraction = value & Vector256.Create(255L);
        fraction |= fraction << 16;
        return (fraction | (fraction << 32)).AsUInt16();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<ushort> Widen(uint first, uint second, uint third, uint fourth)
    {
        (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(Vector128.Create(first, second, third, fourth).AsByte());
        return Vector256.Create(low, high);
    }

    private static void Quad(in TexelGrid grid, int column, int row, out uint c00, out uint c10, out uint c01, out uint c11)
    {
        c00 = MemoryMarshal.Read<uint>(grid.Texel(column, row));
        c10 = MemoryMarshal.Read<uint>(grid.Texel(column + 1, row));
        c01 = MemoryMarshal.Read<uint>(grid.Texel(column, row + 1));
        c11 = MemoryMarshal.Read<uint>(grid.Texel(column + 1, row + 1));
    }
}
