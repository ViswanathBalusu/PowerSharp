// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace PowerSharp.Import.Pdf.Images;

/// <summary>
/// Unpacks the samples of an image row (ISO 32000-2 section 8.9.5.2, spec 31 FR-IMP-160): 1, 2, 4, 8 or 16 bits each, the first in the high bits, rows
/// starting at a byte. Uses vectors where the processor has them; the result is the same without.
/// </summary>
internal static class SampleReader
{
    /// <summary>Tells whether samples can have a depth.</summary>
    /// <param name="bits">The number of bits.</param>
    /// <returns><see langword="true"/> for 1, 2, 4, 8 and 16.</returns>
    public static bool IsDepth(long bits)
    {
        return bits is 1 or 2 or 4 or 8 or 16;
    }

    /// <summary>Gets the length of a row.</summary>
    /// <param name="samples">The number of samples.</param>
    /// <param name="bits">The bits of a sample.</param>
    /// <returns>The number of bytes.</returns>
    public static long RowLength(long samples, int bits)
    {
        return ((samples * bits) + 7) / 8;
    }

    /// <summary>Unpacks samples of up to 8 bits.</summary>
    /// <param name="row">The row. Samples that it does not hold are 0.</param>
    /// <param name="bits">The bits of a sample: 1, 2, 4 or 8.</param>
    /// <param name="samples">Receives one byte for each sample, not scaled.</param>
    public static void Unpack(ReadOnlySpan<byte> row, int bits, Span<byte> samples)
    {
        int held = (int)Math.Min(samples.Length, row.Length * 8L / bits);
        samples[held..].Clear();
        samples = samples[..held];
        switch (bits)
        {
            case 1:
                UnpackBits(row, samples);
                break;

            case 8:
                row[..held].CopyTo(samples);
                break;

            default:
                int mask = (1 << bits) - 1;
                int perByte = 8 / bits;
                for (int i = 0; i < samples.Length; i++)
                {
                    samples[i] = (byte)((row[i / perByte] >> (8 - bits - (i % perByte * bits))) & mask);
                }

                break;
        }
    }

    /// <summary>Unpacks samples of 16 bits, whose high byte comes first.</summary>
    /// <param name="row">The row. Samples that it does not hold are 0.</param>
    /// <param name="samples">Receives the samples.</param>
    public static void Unpack16(ReadOnlySpan<byte> row, Span<ushort> samples)
    {
        int held = Math.Min(samples.Length, row.Length / 2);
        samples[held..].Clear();
        row[..(held * 2)].CopyTo(MemoryMarshal.AsBytes(samples));
        if (BitConverter.IsLittleEndian)
        {
            BinaryPrimitives.ReverseEndianness(samples[..held], samples[..held]);
        }
    }

    /// <summary>Replaces each sample by the highest value less the sample, which is what a reversed <c>/Decode</c> array means.</summary>
    /// <param name="samples">The samples.</param>
    /// <param name="highest">The highest value of a sample.</param>
    public static void Invert(Span<byte> samples, byte highest)
    {
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var top = new Vector<byte>(highest);
            for (; i <= samples.Length - Vector<byte>.Count; i += Vector<byte>.Count)
            {
                Span<byte> part = samples[i..];
                (top - new Vector<byte>(part)).CopyTo(part);
            }
        }

        for (; i < samples.Length; i++)
        {
            samples[i] = (byte)(highest - samples[i]);
        }
    }

    private static void UnpackBits(ReadOnlySpan<byte> row, Span<byte> samples)
    {
        int i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            // Two bytes become sixteen: each is repeated eight times, and each copy keeps one bit.
            var order = Vector128.Create((byte)0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1);
            var bits = Vector128.Create((byte)128, 64, 32, 16, 8, 4, 2, 1, 128, 64, 32, 16, 8, 4, 2, 1);
            for (; i <= samples.Length - Vector128<byte>.Count; i += Vector128<byte>.Count)
            {
                Vector128<byte> pair = Vector128.CreateScalar(MemoryMarshal.Read<ushort>(row[(i / 8)..])).AsByte();
                var set = Vector128.Equals(Vector128.Shuffle(pair, order) & bits, bits);
                (set & Vector128<byte>.One).CopyTo(samples[i..]);
            }
        }

        for (; i < samples.Length; i++)
        {
            samples[i] = (byte)((row[i / 8] >> (7 - (i % 8))) & 1);
        }
    }
}
