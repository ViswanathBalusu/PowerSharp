// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Scene;

/// <summary>Smooth noise for sketched lines (FR-SCN-107, spec 24 section 6.5.6), the same for a seed on every platform.</summary>
/// <remarks>The numbers come from the xorshift32 generator of G. Marsaglia, "Xorshift RNGs", Journal of Statistical Software 8 (2003).</remarks>
internal sealed class SketchNoise
{
    private const int WarmUp = 8;

    private uint _state;

    /// <summary>Starts the sequence of a seed.</summary>
    /// <param name="seed">The seed: that of the file, or the ID of the shape.</param>
    internal SketchNoise(uint seed)
    {
        // The generator has no state 0, and small seeds give small first values.
        _state = seed == 0 ? 0x9E3779B9 : seed;
        for (int i = 0; i < WarmUp; i++)
        {
            _ = Next();
        }
    }

    /// <summary>Gets values from -1 to 1; those at the ends of an open line are 0.</summary>
    internal float[] Next(int count, bool isClosed)
    {
        float[] values = new float[count];
        for (int i = 0; i < count; i++)
        {
            values[i] = !isClosed && (i == 0 || i == count - 1) ? 0 : (float)((Next() / (double)uint.MaxValue * 2) - 1);
        }

        // A short open line has no value between its ends and would stay straight.
        return !isClosed && count == 2 ? [0, (float)((Next() / (double)uint.MaxValue * 2) - 1), 0] : values;
    }

    /// <summary>Gets the noise at a share of the length of the line.</summary>
    internal static float At(float[] values, float share, bool isClosed)
    {
        int spans = isClosed ? values.Length : values.Length - 1;
        float place = Math.Clamp(share, 0, 1) * spans;
        int index = Math.Min((int)place, spans - 1);
        float part = place - index;
        float from = values[index];
        float to = values[(index + 1) % values.Length];
        return from + ((to - from) * part * part * (3 - (2 * part)));
    }

    /// <summary>Gets the next number of the generator.</summary>
    internal uint Next()
    {
        uint x = _state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _state = x;
        return x;
    }
}
