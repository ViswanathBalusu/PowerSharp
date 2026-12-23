// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Pdf.Codecs.Jpx;

/// <summary>The transformations between components (ITU-T T.800 annex G), and those of samples on their way to an image of PDF.</summary>
internal static class ComponentTransforms
{
    // Equations G-12 to G-14. IEC 61966-2-1 uses the same matrix for sYCC.
    private const float RedFromCr = 1.402f;
    private const float GreenFromCb = -0.34413f;
    private const float GreenFromCr = -0.71414f;
    private const float BlueFromCb = 1.772f;

    /// <summary>Applies the inverse reversible transformation (section G.2.2) to three components of one length.</summary>
    /// <param name="first">Y, which becomes red.</param>
    /// <param name="second">The first difference, which becomes green.</param>
    /// <param name="third">The second difference, which becomes blue.</param>
    public static void InverseReversible(Span<int> first, Span<int> second, Span<int> third)
    {
        for (int i = 0; i < first.Length; i++)
        {
            int green = first[i] - ((second[i] + third[i]) >> 2);
            first[i] = third[i] + green;
            third[i] = second[i] + green;
            second[i] = green;
        }
    }

    /// <summary>Applies the inverse irreversible transformation (section G.3.2) to three components of one length.</summary>
    /// <param name="first">Y, which becomes red.</param>
    /// <param name="second">Cb, which becomes green.</param>
    /// <param name="third">Cr, which becomes blue.</param>
    public static void InverseIrreversible(Span<float> first, Span<float> second, Span<float> third)
    {
        for (int i = 0; i < first.Length; i++)
        {
            (float y, float cb, float cr) = (first[i], second[i], third[i]);
            first[i] = y + (RedFromCr * cr);
            second[i] = y + (GreenFromCb * cb) + (GreenFromCr * cr);
            third[i] = y + (BlueFromCb * cb);
        }
    }

    /// <summary>Converts sYCC samples of one precision to sRGB.</summary>
    /// <param name="samples">The samples, three to a pixel.</param>
    /// <param name="maximum">The highest value of a sample.</param>
    public static void ConvertSycc(Span<ushort> samples, int maximum)
    {
        float zero = (maximum + 1) / 2;
        for (int i = 0; i + 2 < samples.Length; i += 3)
        {
            float y = samples[i];
            float cb = samples[i + 1] - zero;
            float cr = samples[i + 2] - zero;
            samples[i] = Round(y + (RedFromCr * cr));
            samples[i + 1] = Round(y + (GreenFromCb * cb) + (GreenFromCr * cr));
            samples[i + 2] = Round(y + (BlueFromCb * cb));
        }

        ushort Round(float value)
        {
            return (ushort)Math.Clamp(value + 0.5f, 0, maximum);
        }
    }

    /// <summary>Scales a sample from one precision to another, so that the highest values match.</summary>
    /// <param name="value">The sample.</param>
    /// <param name="precision">The number of its bits, at most 16.</param>
    /// <param name="bits">The number of bits that are wanted, at most 16.</param>
    /// <returns>The scaled sample.</returns>
    public static ushort Scale(int value, int precision, int bits)
    {
        if (precision == bits)
        {
            return (ushort)value;
        }

        uint from = (1U << precision) - 1;
        uint to = (1U << bits) - 1;
        return (ushort)((((uint)value * to) + (from / 2)) / from);
    }
}
