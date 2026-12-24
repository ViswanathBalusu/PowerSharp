// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Imaging;

/// <summary>
/// Reads the tag data elements of an ICC profile (ICC.1:2022 clause 10, and the textDescriptionType of ICC.1:2001-04 section 6.5.17).
/// Every method reads only inside the element that it is given and returns <see langword="false"/> for one that is not as the
/// specification says.
/// </summary>
internal static class IccTagReader
{
    private const uint XyzType = 0x58595A20; // 'XYZ '
    private const uint CurveType = 0x63757276; // 'curv'
    private const uint ParametricType = 0x70617261; // 'para'
    private const uint S15Fixed16ArrayType = 0x73663332; // 'sf32'
    private const uint TextDescriptionType = 0x64657363; // 'desc'
    private const uint MultiLocalizedType = 0x6D6C7563; // 'mluc'
    private const uint TextType = 0x74657874; // 'text'

    /// <summary>Returns an s15Fixed16Number.</summary>
    internal static double Fixed(ReadOnlySpan<byte> data)
    {
        return BinaryPrimitives.ReadInt32BigEndian(data) / 65536.0;
    }

    /// <summary>Reads the first XYZNumber of an XYZType element.</summary>
    internal static bool TryReadXyz(ReadOnlySpan<byte> tag, out IccXyz value)
    {
        value = default;
        if (tag.Length < 20 || Type(tag) != XyzType)
        {
            return false;
        }

        value = new IccXyz(Fixed(tag[8..]), Fixed(tag[12..]), Fixed(tag[16..]));
        return true;
    }

    /// <summary>Reads the 3 × 3 matrix of a chromaticAdaptationTag, row by row.</summary>
    internal static bool TryReadMatrix(ReadOnlySpan<byte> tag, out double[]? matrix)
    {
        matrix = null;
        if (tag.Length < 8 + (9 * 4) || Type(tag) != S15Fixed16ArrayType)
        {
            return false;
        }

        matrix = new double[9];
        for (int i = 0; i < 9; i++)
        {
            matrix[i] = Fixed(tag[(8 + (i * 4))..]);
        }

        return true;
    }

    /// <summary>Reads a curveType or parametricCurveType element.</summary>
    internal static bool TryReadCurve(ReadOnlySpan<byte> tag, out IccCurve? curve)
    {
        return TryReadCurve(tag, out curve, out _);
    }

    /// <summary>Reads a curveType or parametricCurveType element at the start of <paramref name="tag"/> and tells how many bytes it has.</summary>
    internal static bool TryReadCurve(ReadOnlySpan<byte> tag, out IccCurve? curve, out int length)
    {
        curve = null;
        length = 0;
        if (tag.Length < 12)
        {
            return false;
        }

        if (Type(tag) == CurveType)
        {
            uint count = BinaryPrimitives.ReadUInt32BigEndian(tag[8..]);
            if (count > (uint)(tag.Length - 12) / 2)
            {
                return false;
            }

            length = 12 + ((int)count * 2);
            if (count == 1)
            {
                curve = IccCurve.FromGamma(BinaryPrimitives.ReadUInt16BigEndian(tag[12..]) / 256.0);
                return true;
            }

            ushort[] table = new ushort[count];
            for (int i = 0; i < table.Length; i++)
            {
                table[i] = BinaryPrimitives.ReadUInt16BigEndian(tag[(12 + (i * 2))..]);
            }

            curve = IccCurve.FromTable(table);
            return true;
        }

        if (Type(tag) != ParametricType)
        {
            return false;
        }

        int function = BinaryPrimitives.ReadUInt16BigEndian(tag[8..]);
        ReadOnlySpan<byte> counts = [1, 3, 4, 5, 7];
        if (function >= counts.Length || tag.Length < 12 + (counts[function] * 4))
        {
            return false;
        }

        length = 12 + (counts[function] * 4);
        double[] parameters = new double[counts[function]];
        for (int i = 0; i < parameters.Length; i++)
        {
            parameters[i] = Fixed(tag[(12 + (i * 4))..]);
        }

        // Types 1 and 2 divide by a.
        if (function is 1 or 2 && parameters[1] == 0)
        {
            return false;
        }

        curve = IccCurve.FromParameters(function, parameters);
        return true;
    }

    /// <summary>
    /// Reads the text of a description or copyright element: multiLocalizedUnicodeType (the record for English of the United States,
    /// else for English, else the first), the ASCII text of a textDescriptionType, or a textType.
    /// </summary>
    internal static bool TryReadText(ReadOnlySpan<byte> tag, out string text)
    {
        text = string.Empty;
        if (tag.Length < 8)
        {
            return false;
        }

        switch (Type(tag))
        {
            case TextType:
                text = Ascii(tag[8..]);
                return true;

            case TextDescriptionType:
                if (tag.Length < 12)
                {
                    return false;
                }

                uint length = BinaryPrimitives.ReadUInt32BigEndian(tag[8..]);
                if (length > (uint)(tag.Length - 12))
                {
                    return false;
                }

                text = Ascii(tag.Slice(12, (int)length));
                return true;

            case MultiLocalizedType:
                return TryReadLocalized(tag, out text);

            default:
                return false;
        }
    }

    private static bool TryReadLocalized(ReadOnlySpan<byte> tag, out string text)
    {
        text = string.Empty;
        if (tag.Length < 16)
        {
            return false;
        }

        uint count = BinaryPrimitives.ReadUInt32BigEndian(tag[8..]);
        uint size = BinaryPrimitives.ReadUInt32BigEndian(tag[12..]);
        if (size < 12 || count > (uint)(tag.Length - 16) / size)
        {
            return false;
        }

        int chosen = -1;
        int rank = 0;
        for (int i = 0; i < (int)count; i++)
        {
            ReadOnlySpan<byte> record = tag[(16 + (i * (int)size))..];
            int score = !record[..2].SequenceEqual("en"u8) ? 1 : record.Slice(2, 2).SequenceEqual("US"u8) ? 3 : 2;
            if (score > rank)
            {
                (chosen, rank) = (16 + (i * (int)size), score);
            }
        }

        if (chosen < 0)
        {
            return true;
        }

        uint length = BinaryPrimitives.ReadUInt32BigEndian(tag[(chosen + 4)..]);
        uint offset = BinaryPrimitives.ReadUInt32BigEndian(tag[(chosen + 8)..]);
        if (offset > (uint)tag.Length || length > (uint)tag.Length - offset)
        {
            return false;
        }

        text = Encoding.BigEndianUnicode.GetString(tag.Slice((int)offset, (int)(length & ~1u))).TrimEnd('\0');
        return true;
    }

    private static uint Type(ReadOnlySpan<byte> tag)
    {
        return BinaryPrimitives.ReadUInt32BigEndian(tag);
    }

    private static string Ascii(ReadOnlySpan<byte> bytes)
    {
        int end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }
}

/// <summary>The values of an XYZNumber.</summary>
internal readonly record struct IccXyz(double X, double Y, double Z);
