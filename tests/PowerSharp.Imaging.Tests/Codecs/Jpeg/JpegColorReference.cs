// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// What the upsampling and the colour conversion of a JPEG decode must give, computed in the way the standard and the spec describe
/// them and sharing no code with the decoder (FR-IMG-252, FR-IMG-256, spec 14 sections 6.4.6 and 6.4.7).
/// </summary>
internal static class JpegColorReference
{
    /// <summary>
    /// The sample of the image at (x, y) of a component whose samples are <paramref name="component"/> at its own resolution of
    /// <paramref name="width"/> × <paramref name="height"/>: a 2:1 ratio in a direction is the exact bilinear interpolation of the triangle
    /// filter (weights 3/4 and 1/4 towards the neighbour on the side of the output sample, edge samples repeated; rounding with an
    /// alternating bias), any other ratio repeats the sample at <c>⌊x × Hi ÷ Hmax⌋</c>.
    /// </summary>
    internal static int Sample(Func<int, int, int> component, int width, int height, int hi, int vi, int hmax, int vmax, int x, int y)
    {
        int At(int i, int j)
        {
            return component(Math.Clamp(i, 0, width - 1), Math.Clamp(j, 0, height - 1));
        }

        bool horizontalHalf = hmax == 2 * hi;
        bool verticalHalf = vmax == 2 * vi;
        bool horizontalSame = hmax == hi;
        bool verticalSame = vmax == vi;
        int i0 = x / 2;
        int j0 = y / 2;
        bool evenX = x % 2 == 0;
        bool evenY = y % 2 == 0;
        int i1 = evenX ? i0 - 1 : i0 + 1;
        int j1 = evenY ? j0 - 1 : j0 + 1;
        if (horizontalSame && verticalSame)
        {
            return At(x, y);
        }

        if (horizontalHalf && verticalSame)
        {
            return ((3 * At(i0, y)) + At(i1, y) + (evenX ? 1 : 2)) >> 2;
        }

        if (horizontalSame && verticalHalf)
        {
            return ((3 * At(x, j0)) + At(x, j1) + (evenY ? 1 : 2)) >> 2;
        }

        if (horizontalHalf && verticalHalf)
        {
            int sum = (9 * At(i0, j0)) + (3 * At(i1, j0)) + (3 * At(i0, j1)) + At(i1, j1);
            return (sum + (evenX ? 8 : 7)) >> 4;
        }

        return At(x * hi / hmax, y * vi / vmax);
    }

    /// <summary>Section 6.4.6 with the integer arithmetic spelled out.</summary>
    internal static (int R, int G, int B) YCbCr(int y, int cb, int cr)
    {
        long u = cb - 128;
        long v = cr - 128;
        return (
            Clamp(y + (int)(((91_881 * v) + 32_768) >> 16)),
            Clamp(y + (int)(((-22_554 * u) - (46_802 * v) + 32_768) >> 16)),
            Clamp(y + (int)(((116_130 * u) + 32_768) >> 16)));
    }

    /// <summary>Section 6.4.7 for the values of a stream with an Adobe segment (stored inverted).</summary>
    internal static (int R, int G, int B) AdobeCmyk(int c, int m, int y, int k)
    {
        return (Rounded(c * k), Rounded(m * k), Rounded(y * k));
    }

    /// <summary>Section 6.4.7 for the values of a stream without an Adobe segment.</summary>
    internal static (int R, int G, int B) PlainCmyk(int c, int m, int y, int k)
    {
        return (Rounded((255 - c) * (255 - k)), Rounded((255 - m) * (255 - k)), Rounded((255 - y) * (255 - k)));
    }

    // round(product ÷ 255) with a double quotient: a tie (product ÷ 255 ending in .5) is impossible for integers.
    private static int Rounded(int product)
    {
        return (int)Math.Round(product / 255.0, MidpointRounding.AwayFromZero);
    }

    private static int Clamp(int value)
    {
        return Math.Clamp(value, 0, 255);
    }
}
