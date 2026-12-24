// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace PowerSharp.Imaging.Codecs.Tiff;

/// <summary>
/// Turns signed and floating-point samples (SampleFormat 2 and 3) into unsigned ones by mapping their range linearly to that of the
/// result (FR-IMG-338). The range is the one that SMinSampleValue and SMaxSampleValue state; without them it is the range of the type for
/// signed samples and 0 to 1 for floating-point ones. Values outside it are clamped, and NaN is the smallest value.
/// </summary>
internal sealed class TiffFloatSamples
{
    private readonly bool _float;
    private readonly int _bits;
    private readonly double[] _minimum;
    private readonly double[] _maximum;

    private TiffFloatSamples(bool isFloat, int bits, double[] minimum, double[] maximum)
    {
        _float = isFloat;
        _bits = bits;
        _minimum = minimum;
        _maximum = maximum;
    }

    /// <summary>Gets the bits of a sample after the conversion.</summary>
    internal int ResultBits => _bits == 8 ? 8 : 16;

    /// <summary>Reads the ranges of the samples.</summary>
    internal static TiffFloatSamples Read(scoped TiffReader reader, Dictionary<int, TiffField> entries, bool isFloat, int bits, int samples)
    {
        double low = isFloat ? 0 : -(1 << (bits - 1));
        double high = isFloat ? 1 : (1 << (bits - 1)) - 1;
        double[] minimum = new double[samples];
        double[] maximum = new double[samples];
        for (int i = 0; i < samples; i++)
        {
            double from = Get(reader, entries, TiffTags.SMinSampleValue, i, low);
            double to = Get(reader, entries, TiffTags.SMaxSampleValue, i, high);
            bool valid = double.IsFinite(from) && double.IsFinite(to) && to > from;
            minimum[i] = valid ? from : low;
            maximum[i] = valid ? to : high;
        }

        return new TiffFloatSamples(isFloat, bits, minimum, maximum);
    }

    /// <summary>Converts a row in place. The result has the byte order of the file and starts where the row does.</summary>
    /// <param name="row">The row.</param>
    /// <param name="first">The first of the interleaved samples, for a plane of its own.</param>
    /// <param name="channels">The number of interleaved samples.</param>
    /// <param name="bigEndian">The byte order of the file.</param>
    internal void Convert(Span<byte> row, int first, int channels, bool bigEndian)
    {
        int count = row.Length / (_bits / 8);
        int most = _bits == 8 ? byte.MaxValue : ushort.MaxValue;
        for (int i = 0; i < count; i++)
        {
            int sample = first + (i % channels);
            double low = _minimum[sample];
            double part = (Value(row, i, bigEndian) - low) / (_maximum[sample] - low);
            int result = part >= 1 ? most : part > 0 ? (int)((part * most) + 0.5) : 0;
            if (_bits == 8)
            {
                row[i] = (byte)result;
            }
            else if (bigEndian)
            {
                BinaryPrimitives.WriteUInt16BigEndian(row[(i * 2)..], (ushort)result);
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(row[(i * 2)..], (ushort)result);
            }
        }
    }

    private static double Get(scoped TiffReader reader, Dictionary<int, TiffField> entries, int tag, int sample, double missing)
    {
        return entries.TryGetValue(tag, out TiffField field) ? reader.Number(field, sample < field.Count ? sample : 0) : missing;
    }

    private double Value(ReadOnlySpan<byte> row, int index, bool bigEndian)
    {
        ReadOnlySpan<byte> at = row[(index * (_bits / 8))..];
        return (_float, _bits) switch
        {
            (true, 32) => bigEndian ? BinaryPrimitives.ReadSingleBigEndian(at) : BinaryPrimitives.ReadSingleLittleEndian(at),
            (true, _) => (double)(bigEndian ? BinaryPrimitives.ReadHalfBigEndian(at) : BinaryPrimitives.ReadHalfLittleEndian(at)),
            (_, 8) => (sbyte)at[0],
            _ => bigEndian ? BinaryPrimitives.ReadInt16BigEndian(at) : BinaryPrimitives.ReadInt16LittleEndian(at),
        };
    }
}
