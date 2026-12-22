// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Formats;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>The predictor parameters of <c>FlateDecode</c> and <c>LZWDecode</c> (ISO 32000-2 table 8).</summary>
/// <param name="Predictor">1 for none, 2 for TIFF predictor 2, 10 to 15 for the PNG filters.</param>
/// <param name="Colors">The number of components of a sample.</param>
/// <param name="BitsPerComponent">1, 2, 4, 8 or 16.</param>
/// <param name="Columns">The number of samples in a row.</param>
internal readonly record struct PredictorParameters(long Predictor, long Colors, long BitsPerComponent, long Columns)
{
    /// <summary>Gets the default values of the standard: no predictor.</summary>
    public static PredictorParameters Default => new(1, 1, 8, 1);

    /// <summary>Gets the number of bytes in a row, or 0 when the parameters are not valid or a row has 2 GiB or more.</summary>
    public int RowBytes
    {
        get
        {
            if (Colors is < 1 or > int.MaxValue || Columns is < 1 or > int.MaxValue || BitsPerComponent is not (1 or 2 or 4 or 8 or 16))
            {
                return 0;
            }

            Int128 bytes = (((Int128)Colors * Columns * BitsPerComponent) + 7) / 8;
            return bytes < int.MaxValue ? (int)bytes : 0;
        }
    }
}

/// <summary>
/// Undoes the predictors (ISO 32000-2 section 7.4.4.4, spec 31 FR-IMP-063) in place, so that no second buffer is needed: the PNG filters of ISO/IEC 15948
/// section 9, chosen by the type byte of each row, and the horizontal differencing of TIFF 6.0 section 14.
/// </summary>
/// <remarks>
/// A last row that is cut short is undone as far as it goes. Parameters that are not valid leave the data as it is, and a PNG row with an unknown type
/// is taken as type None; both are reported with PS3106.
/// </remarks>
internal static class Predictors
{
    /// <summary>Undoes the predictor on the output of a filter.</summary>
    /// <param name="output">The output; it becomes shorter by the type bytes of the PNG rows.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="guard">The guard of the import.</param>
    public static void Undo(FilterOutput output, PredictorParameters parameters, LimitGuard guard)
    {
        if (parameters.Predictor == 1 || output.Length == 0)
        {
            return;
        }

        int rowBytes = parameters.RowBytes;
        if (rowBytes == 0 || parameters.Predictor is not (2 or (>= 10 and <= 15)))
        {
            output.MarkDamaged();
            return;
        }

        if (parameters.Predictor == 2)
        {
            UndoTiff(output.Written, rowBytes, parameters, guard);
            return;
        }

        int length = UndoPng(output.Written, rowBytes, parameters, guard, out bool unknownType);
        output.Truncate(length);
        if (unknownType)
        {
            output.MarkDamaged();
        }
    }

    // Row r moves from r (rowBytes + 1) + 1 to r rowBytes: the target is always before the source, and the row above is already in its place.
    private static int UndoPng(Span<byte> data, int rowBytes, PredictorParameters parameters, LimitGuard guard, out bool unknownType)
    {
        unknownType = false;
        int pixel = (int)Math.Min(rowBytes, ((parameters.Colors * parameters.BitsPerComponent) + 7) / 8);
        int source = 0;
        int target = 0;
        while (source < data.Length)
        {
            guard.Tick();
            byte type = data[source++];
            int count = Math.Min(rowBytes, data.Length - source);
            Span<byte> above = target == 0 ? default : data.Slice(target - rowBytes, count);
            data.Slice(source, count).CopyTo(data[target..]);
            Span<byte> row = data.Slice(target, count);
            switch (type)
            {
                case 0:
                    break;

                case 1:
                    for (int i = pixel; i < row.Length; i++)
                    {
                        row[i] += row[i - pixel];
                    }

                    break;

                case 2:
                    for (int i = 0; i < above.Length; i++)
                    {
                        row[i] += above[i];
                    }

                    break;

                case 3:
                    for (int i = 0; i < row.Length; i++)
                    {
                        int left = i < pixel ? 0 : row[i - pixel];
                        int up = above.IsEmpty ? 0 : above[i];
                        row[i] += (byte)((left + up) / 2);
                    }

                    break;

                case 4:
                    for (int i = 0; i < row.Length; i++)
                    {
                        int left = i < pixel ? 0 : row[i - pixel];
                        int up = above.IsEmpty ? 0 : above[i];
                        int corner = i < pixel || above.IsEmpty ? 0 : above[i - pixel];
                        row[i] += (byte)Paeth(left, up, corner);
                    }

                    break;

                default:
                    unknownType = true;
                    break;
            }

            source += count;
            target += count;
        }

        return target;
    }

    // ISO/IEC 15948 section 9.4.
    private static int Paeth(int left, int up, int corner)
    {
        int estimate = left + up - corner;
        int toLeft = Math.Abs(estimate - left);
        int toUp = Math.Abs(estimate - up);
        int toCorner = Math.Abs(estimate - corner);
        if (toLeft <= toUp && toLeft <= toCorner)
        {
            return left;
        }

        return toUp <= toCorner ? up : corner;
    }

    // Each component is the difference to the same component of the sample to the left.
    private static void UndoTiff(Span<byte> data, int rowBytes, PredictorParameters parameters, LimitGuard guard)
    {
        int bits = (int)parameters.BitsPerComponent;
        long components = parameters.Colors * parameters.Columns;
        for (int start = 0; start < data.Length; start += Math.Min(rowBytes, data.Length - start))
        {
            guard.Tick();
            Span<byte> row = data.Slice(start, Math.Min(rowBytes, data.Length - start));
            if (parameters.Colors >= components)
            {
                continue;
            }

            int colors = (int)parameters.Colors;
            switch (bits)
            {
                case 8:
                    for (long i = colors; i < row.Length; i++)
                    {
                        row[(int)i] += row[(int)i - colors];
                    }

                    break;

                case 16:
                    for (long i = colors * 2L; i + 1 < row.Length; i += 2)
                    {
                        ushort left = BinaryPrimitives.ReadUInt16BigEndian(row[(int)(i - (colors * 2L))..]);
                        Span<byte> at = row[(int)i..];
                        BinaryPrimitives.WriteUInt16BigEndian(at, unchecked((ushort)(BinaryPrimitives.ReadUInt16BigEndian(at) + left)));
                    }

                    break;

                default:
                    long count = Math.Min(components, row.Length * 8L / bits);
                    for (long i = colors; i < count; i++)
                    {
                        guard.Tick();
                        AddPacked(row, i * bits, (i - colors) * bits, bits);
                    }

                    break;
            }
        }
    }

    // Adds the component at one bit position to the component at another, modulo 2 to the power of its bits. Components do not cross bytes.
    private static void AddPacked(Span<byte> row, long at, long from, int bits)
    {
        int mask = (1 << bits) - 1;
        int shift = 8 - bits - (int)(at & 7);
        int left = row[(int)(from >> 3)] >> (8 - bits - (int)(from & 7));
        ref byte target = ref row[(int)(at >> 3)];
        int sum = ((target >> shift) + left) & mask;
        target = (byte)((target & ~(mask << shift)) | (sum << shift));
    }
}
