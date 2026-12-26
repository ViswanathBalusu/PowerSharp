// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Svg.Filters;

/// <summary>The colour space in which a filter primitive works (<c>color-interpolation-filters</c>).</summary>
internal enum FilterColorSpace : byte
{
    /// <summary>The sRGB-encoded values of the image.</summary>
    Srgb,

    /// <summary>Linear light: the sRGB transfer function is removed before the operation and applied again after it.</summary>
    LinearRgb,
}

/// <summary>How <c>feGaussianBlur</c> extends its input beyond its edges (<c>edgeMode</c>).</summary>
internal enum FilterEdgeMode : byte
{
    /// <summary>Transparent black.</summary>
    None,

    /// <summary>The nearest edge pixel.</summary>
    Duplicate,

    /// <summary>The image repeats: the opposite edge continues the image.</summary>
    Wrap,
}

/// <summary>The operator of <c>feComposite</c>; the first input is the source A, the second input is the destination B.</summary>
internal enum FilterCompositeOperator : byte
{
    /// <summary>A over B.</summary>
    Over,

    /// <summary>The part of A inside B.</summary>
    In,

    /// <summary>The part of A outside B.</summary>
    Out,

    /// <summary>A where B is, and B elsewhere under A.</summary>
    Atop,

    /// <summary>The parts of A and B that do not overlap.</summary>
    Xor,

    /// <summary><c>k1 × A × B + k2 × A + k3 × B + k4</c> on premultiplied components.</summary>
    Arithmetic,
}

/// <summary>The kind of a transfer function of <c>feComponentTransfer</c>.</summary>
internal enum FilterTransferKind : byte
{
    /// <summary>The component is unchanged.</summary>
    Identity,

    /// <summary>Piecewise linear interpolation in a table.</summary>
    Table,

    /// <summary>A step function over a table.</summary>
    Discrete,

    /// <summary><c>slope × C + intercept</c>.</summary>
    Linear,

    /// <summary><c>amplitude × C ^ exponent + offset</c>.</summary>
    Gamma,
}

/// <summary>The transfer function of one component of <c>feComponentTransfer</c>.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Table">The <c>tableValues</c> of a table or discrete function; an empty table is the identity.</param>
/// <param name="Slope">The <c>slope</c> of a linear function.</param>
/// <param name="Intercept">The <c>intercept</c> of a linear function.</param>
/// <param name="Amplitude">The <c>amplitude</c> of a gamma function.</param>
/// <param name="Exponent">The <c>exponent</c> of a gamma function.</param>
/// <param name="Offset">The <c>offset</c> of a gamma function.</param>
internal readonly record struct FilterTransfer(
    FilterTransferKind Kind,
    double[] Table,
    double Slope,
    double Intercept,
    double Amplitude,
    double Exponent,
    double Offset)
{
    /// <summary>Gets the function that leaves a component unchanged.</summary>
    internal static FilterTransfer Identity { get; } = new(FilterTransferKind.Identity, [], 1.0, 0.0, 1.0, 1.0, 0.0);

    /// <summary>Applies the function to a component of an unpremultiplied colour.</summary>
    /// <param name="value">The component in [0, 1].</param>
    /// <returns>The new component, clamped to [0, 1].</returns>
    internal float Apply(float value)
    {
        double c = value;
        double result;
        switch (Kind)
        {
            case FilterTransferKind.Table when Table.Length > 0:
                result = ApplyTable(c);
                break;
            case FilterTransferKind.Discrete when Table.Length > 0:
                result = ApplyDiscrete(c);
                break;
            case FilterTransferKind.Linear:
                result = (Slope * c) + Intercept;
                break;
            case FilterTransferKind.Gamma:
                result = (Amplitude * DeterministicMath.Pow(c, Exponent)) + Offset;
                break;
            default:
                return value;
        }

        // NaN (a power of a negative number cannot occur, but a table may hold anything finite) counts as 0.
        return !(result > 0.0) ? 0f : (result >= 1.0 ? 1f : (float)result);
    }

    private double ApplyTable(double c)
    {
        int n = Table.Length;
        if (n == 1 || c >= 1.0)
        {
            return Table[n - 1];
        }

        double scaled = c * (n - 1);
        int k = (int)scaled;
        return Table[k] + ((scaled - k) * (Table[k + 1] - Table[k]));
    }

    private double ApplyDiscrete(double c)
    {
        int n = Table.Length;
        int k = (int)(c * n);
        return Table[Math.Clamp(k, 0, n - 1)];
    }
}

/// <summary>
/// An image of the filter graph: premultiplied RGBA samples as <see cref="float"/>, four per pixel in the order red, green, blue, alpha,
/// rows from the top (spec 14 section 6.9.10).
/// </summary>
/// <remarks>The primitives never change an image they are given and return new ones (or the same one when they change nothing), so an image may be shared.</remarks>
internal sealed class FilterImage
{
    /// <summary>Creates a transparent image.</summary>
    /// <param name="width">The width in pixels, at least 1.</param>
    /// <param name="height">The height in pixels, at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">A size is below 1 or the samples do not fit in one array.</exception>
    internal FilterImage(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        long samples = (long)width * height * 4;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(samples, Array.MaxLength);
        Width = width;
        Height = height;
        Pixels = new float[samples];
    }

    /// <summary>Gets the most pixels that an image may have: the samples must fit in one array.</summary>
    internal static long MaxPixels => Array.MaxLength / 4;

    /// <summary>Gets the width in pixels.</summary>
    internal int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    internal int Height { get; }

    /// <summary>Gets the samples, <c>Width × Height × 4</c> of them.</summary>
    internal float[] Pixels { get; }

    /// <summary>Gets the rectangle of the whole image.</summary>
    internal PixelRect Bounds => new(0, 0, Width, Height);
}

/// <summary>
/// The pixel operations of the filter primitives (spec 14 section 6.9.10, FR-IMG-520) on premultiplied <see cref="float"/> images, after
/// Filter Effects Module Level 1: Gaussian blur (three box blurs from a standard deviation of 2, a true Gaussian below), offset, flood,
/// merge, colour matrix, composite, blend, component transfer and the sRGB transfer functions.
/// </summary>
/// <remarks>
/// <para>
/// <b>Determinism.</b> Every operation is plain IEEE 754 arithmetic in a fixed order; sums that run over many pixels are accumulated in
/// <see cref="double"/>. Nothing uses a transcendental function of <see cref="Math"/>: powers, sines and cosines come from
/// <see cref="DeterministicMath"/> and the sRGB transfer functions from <see cref="SrgbTransfer"/> (through tables with linear
/// interpolation), so results are bit-identical on every platform.
/// </para>
/// <para>
/// <b>Cancellation.</b> The operations check the token once per row, so cancelling stops a large filter within a row's work.
/// </para>
/// </remarks>
internal static class FilterPrimitives
{
    // 3 × sqrt(2π) / 4, the factor of the box width d = floor(σ × 3 × sqrt(2π) / 4 + 0.5) of Filter Effects 1 (feGaussianBlur).
    private const double BoxWidthFactor = 1.8799712059732503;

    // From this standard deviation (in pixels) the blur is three box blurs; below it, a Gaussian kernel.
    private const double BoxBlurThreshold = 2.0;

    // Steps of the sRGB transfer tables; the entries are exact values of SrgbTransfer, the values in between are interpolated linearly.
    // The largest error of the interpolation is below 5e-6, an order of magnitude under the quantum of 16-bit samples.
    private const int TableSteps = 8192;

    // The lines that are blurred together: their sums do not wait for each other, and neighboring columns come from the same cache lines.
    private const int LinesAtOnce = 4;

    private static readonly Lazy<float[]> s_decodeTable = new(static () => CreateTransferTable(decode: true));

    private static readonly Lazy<float[]> s_encodeTable = new(static () => CreateTransferTable(decode: false));

    /// <summary>Converts an image between colour spaces: unpremultiplies, applies the sRGB transfer function (or its inverse) and premultiplies again.</summary>
    /// <param name="source">The image.</param>
    /// <param name="from">The colour space of <paramref name="source"/>.</param>
    /// <param name="to">The colour space to convert to.</param>
    /// <param name="ct">The token that cancels the conversion.</param>
    /// <returns><paramref name="source"/> when the spaces are the same, else a new image.</returns>
    internal static FilterImage ConvertSpace(FilterImage source, FilterColorSpace from, FilterColorSpace to, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (from == to)
        {
            return source;
        }

        float[] table = to == FilterColorSpace.LinearRgb ? s_decodeTable.Value : s_encodeTable.Value;
        var result = new FilterImage(source.Width, source.Height);
        float[] input = source.Pixels;
        float[] output = result.Pixels;
        int rowSamples = source.Width * 4;
        for (int y = 0; y < source.Height; y++)
        {
            ct.ThrowIfCancellationRequested();
            int end = (y + 1) * rowSamples;
            for (int i = y * rowSamples; i < end; i += 4)
            {
                float alpha = input[i + 3];
                if (!(alpha > 0f))
                {
                    continue;
                }

                float inverse = 1f / alpha;
                output[i] = Transfer(table, input[i] * inverse) * alpha;
                output[i + 1] = Transfer(table, input[i + 1] * inverse) * alpha;
                output[i + 2] = Transfer(table, input[i + 2] * inverse) * alpha;
                output[i + 3] = alpha;
            }
        }

        return result;
    }

    /// <summary>Converts one component between sRGB and linear light.</summary>
    /// <param name="value">The component in [0, 1] (clamped).</param>
    /// <param name="to">The space to convert to: <see cref="FilterColorSpace.LinearRgb"/> removes the sRGB encoding, <see cref="FilterColorSpace.Srgb"/> applies it.</param>
    /// <returns>The converted component.</returns>
    internal static float ConvertComponent(float value, FilterColorSpace to)
    {
        return Transfer(to == FilterColorSpace.LinearRgb ? s_decodeTable.Value : s_encodeTable.Value, value);
    }

    /// <summary>Clears every pixel outside a rectangle (the clip of a result to its primitive subregion).</summary>
    /// <param name="source">The image.</param>
    /// <param name="area">The rectangle; it is intersected with the image.</param>
    /// <returns><paramref name="source"/> when the rectangle covers it, else a new image with the pixels inside the rectangle.</returns>
    internal static FilterImage ClipTo(FilterImage source, PixelRect area)
    {
        ArgumentNullException.ThrowIfNull(source);
        PixelRect inside = Intersect(area, source.Width, source.Height);
        if (inside.X == 0 && inside.Y == 0 && inside.Width == source.Width && inside.Height == source.Height)
        {
            return source;
        }

        var result = new FilterImage(source.Width, source.Height);
        for (int y = inside.Y; y < inside.Y + inside.Height; y++)
        {
            int offset = ((y * source.Width) + inside.X) * 4;
            Array.Copy(source.Pixels, offset, result.Pixels, offset, inside.Width * 4);
        }

        return result;
    }

    /// <summary>Creates <c>SourceAlpha</c>: the alpha of an image with black colour.</summary>
    /// <param name="source">The image.</param>
    /// <returns>A new image.</returns>
    internal static FilterImage AlphaOnly(FilterImage source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var result = new FilterImage(source.Width, source.Height);
        for (int i = 3; i < source.Pixels.Length; i += 4)
        {
            result.Pixels[i] = source.Pixels[i];
        }

        return result;
    }

    /// <summary>Blurs the pixels of a rectangle with a Gaussian of the given standard deviations; the pixels outside the rectangle are transparent in the result.</summary>
    /// <param name="source">The input.</param>
    /// <param name="area">The rectangle to blur, which is also the part of the input that is read and the part of the result that is written (the primitive subregion).</param>
    /// <param name="sigmaX">The standard deviation along x in pixels; 0 or less blurs nothing along x.</param>
    /// <param name="sigmaY">The standard deviation along y in pixels; 0 or less blurs nothing along y.</param>
    /// <param name="edge">What lies beyond the rectangle.</param>
    /// <param name="ct">The token that cancels the blur.</param>
    /// <returns>A new image.</returns>
    /// <remarks>
    /// From σ = 2 the blur is the three box blurs of Filter Effects 1: <c>d = floor(σ × 3 × sqrt(2π) / 4 + 0.5)</c>; for odd <c>d</c> three boxes of
    /// width <c>d</c> centred on the output pixel; for even <c>d</c> two boxes of width <c>d</c>, one centred on the boundary with the pixel to the
    /// left and one on the boundary with the pixel to the right, and a box of width <c>d + 1</c> centred on the pixel. Below σ = 2 it is
    /// the convolution with the sampled Gaussian over three standard deviations, normalized to sum 1. A standard deviation above four times
    /// the larger side of the rectangle counts as that, which bounds the work; the result is flat there already.
    /// </remarks>
    internal static FilterImage GaussianBlur(FilterImage source, PixelRect area, double sigmaX, double sigmaY, FilterEdgeMode edge, CancellationToken ct)
    {
        return GaussianBlur(source, area, sigmaX, sigmaY, edge, BoxBlurThreshold, ct);
    }

    /// <summary>Blurs as <c>feGaussianBlur</c> does, with three box blurs only from a given standard deviation on.</summary>
    internal static FilterImage GaussianBlur(FilterImage source, PixelRect area, double sigmaX, double sigmaY, FilterEdgeMode edge, double boxFrom, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        var result = new FilterImage(source.Width, source.Height);
        PixelRect inside = Intersect(area, source.Width, source.Height);
        if (inside.Width <= 0 || inside.Height <= 0)
        {
            return result;
        }

        float[] work = new float[inside.Width * inside.Height * 4];
        for (int y = 0; y < inside.Height; y++)
        {
            Array.Copy(source.Pixels, (((inside.Y + y) * source.Width) + inside.X) * 4, work, y * inside.Width * 4, inside.Width * 4);
        }

        BlurInPlace(work, inside.Width, inside.Height, sigmaX, sigmaY, edge, boxFrom, ct);
        for (int y = 0; y < inside.Height; y++)
        {
            Array.Copy(work, y * inside.Width * 4, result.Pixels, (((inside.Y + y) * source.Width) + inside.X) * 4, inside.Width * 4);
        }

        return result;
    }

    /// <summary>Moves an image by whole pixels; what moves out of the image is lost and what moves in is transparent.</summary>
    /// <param name="source">The input.</param>
    /// <param name="dx">The shift to the right in pixels.</param>
    /// <param name="dy">The shift down in pixels.</param>
    /// <returns>A new image.</returns>
    internal static FilterImage Offset(FilterImage source, int dx, int dy)
    {
        ArgumentNullException.ThrowIfNull(source);
        var result = new FilterImage(source.Width, source.Height);
        int x0 = Math.Max(0, dx);
        int x1 = Math.Min(source.Width, source.Width + dx);
        int y0 = Math.Max(0, dy);
        int y1 = Math.Min(source.Height, source.Height + dy);
        if (x1 <= x0 || y1 <= y0)
        {
            return result;
        }

        for (int y = y0; y < y1; y++)
        {
            Array.Copy(source.Pixels, (((y - dy) * source.Width) + (x0 - dx)) * 4, result.Pixels, ((y * source.Width) + x0) * 4, (x1 - x0) * 4);
        }

        return result;
    }

    /// <summary>Creates an image of one colour.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="red">The red component, not premultiplied, in the colour space of the operation.</param>
    /// <param name="green">The green component, not premultiplied.</param>
    /// <param name="blue">The blue component, not premultiplied.</param>
    /// <param name="alpha">The alpha, in [0, 1].</param>
    /// <returns>A new image.</returns>
    internal static FilterImage Flood(int width, int height, float red, float green, float blue, float alpha)
    {
        var result = new FilterImage(width, height);
        if (!(alpha > 0f))
        {
            return result;
        }

        float[] pixels = result.Pixels;
        float r = red * alpha;
        float g = green * alpha;
        float b = blue * alpha;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = r;
            pixels[i + 1] = g;
            pixels[i + 2] = b;
            pixels[i + 3] = alpha;
        }

        return result;
    }

    /// <summary>Colours an alpha image: every pixel becomes the colour with the alpha of the pixel times the alpha of the colour (<c>feFlood</c> composited <c>in</c> the image).</summary>
    /// <param name="alphaSource">The image whose alpha is the coverage.</param>
    /// <param name="red">The red component of the colour, not premultiplied.</param>
    /// <param name="green">The green component.</param>
    /// <param name="blue">The blue component.</param>
    /// <param name="alpha">The alpha of the colour.</param>
    /// <returns>A new image.</returns>
    internal static FilterImage Colorize(FilterImage alphaSource, float red, float green, float blue, float alpha)
    {
        ArgumentNullException.ThrowIfNull(alphaSource);
        var result = new FilterImage(alphaSource.Width, alphaSource.Height);
        float[] input = alphaSource.Pixels;
        float[] output = result.Pixels;
        for (int i = 0; i < input.Length; i += 4)
        {
            float coverage = input[i + 3] * alpha;
            output[i] = red * coverage;
            output[i + 1] = green * coverage;
            output[i + 2] = blue * coverage;
            output[i + 3] = coverage;
        }

        return result;
    }

    /// <summary>Composites images with the operator <c>over</c>, the first at the bottom (<c>feMerge</c>).</summary>
    /// <param name="layers">The images, bottom first; all of one size. An empty list gives a transparent image of the given size.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="ct">The token that cancels the merge.</param>
    /// <returns>A new image, or the only layer.</returns>
    internal static FilterImage Merge(IReadOnlyList<FilterImage> layers, int width, int height, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (layers.Count == 1)
        {
            return layers[0];
        }

        var result = new FilterImage(width, height);
        float[] output = result.Pixels;
        foreach (FilterImage layer in layers)
        {
            ct.ThrowIfCancellationRequested();
            float[] input = layer.Pixels;
            for (int i = 0; i < output.Length; i += 4)
            {
                float keep = 1f - input[i + 3];
                output[i] = input[i] + (output[i] * keep);
                output[i + 1] = input[i + 1] + (output[i + 1] * keep);
                output[i + 2] = input[i + 2] + (output[i + 2] * keep);
                output[i + 3] = input[i + 3] + (output[i + 3] * keep);
            }
        }

        return result;
    }

    /// <summary>Applies a colour matrix to the unpremultiplied colours (<c>feColorMatrix</c>).</summary>
    /// <param name="source">The input.</param>
    /// <param name="matrix">The 20 entries of the 4 × 5 matrix, row by row: red, green, blue and alpha out; red, green, blue, alpha and 1 in.</param>
    /// <param name="ct">The token that cancels the operation.</param>
    /// <returns>A new image; every component is clamped to [0, 1].</returns>
    internal static FilterImage ColorMatrix(FilterImage source, ReadOnlySpan<double> matrix, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (matrix.Length != 20)
        {
            throw new ArgumentException("A colour matrix has 20 entries.", nameof(matrix));
        }

        var result = new FilterImage(source.Width, source.Height);
        float[] input = source.Pixels;
        float[] output = result.Pixels;
        int rowSamples = source.Width * 4;
        for (int y = 0; y < source.Height; y++)
        {
            ct.ThrowIfCancellationRequested();
            int end = (y + 1) * rowSamples;
            for (int i = y * rowSamples; i < end; i += 4)
            {
                double alpha = input[i + 3];
                double r = 0.0;
                double g = 0.0;
                double b = 0.0;
                if (alpha > 0.0)
                {
                    r = Clamp01(input[i] / alpha);
                    g = Clamp01(input[i + 1] / alpha);
                    b = Clamp01(input[i + 2] / alpha);
                }

                double nr = (matrix[0] * r) + (matrix[1] * g) + (matrix[2] * b) + (matrix[3] * alpha) + matrix[4];
                double ng = (matrix[5] * r) + (matrix[6] * g) + (matrix[7] * b) + (matrix[8] * alpha) + matrix[9];
                double nb = (matrix[10] * r) + (matrix[11] * g) + (matrix[12] * b) + (matrix[13] * alpha) + matrix[14];
                double na = (matrix[15] * r) + (matrix[16] * g) + (matrix[17] * b) + (matrix[18] * alpha) + matrix[19];
                na = Clamp01(na);
                output[i] = (float)(Clamp01(nr) * na);
                output[i + 1] = (float)(Clamp01(ng) * na);
                output[i + 2] = (float)(Clamp01(nb) * na);
                output[i + 3] = (float)na;
            }
        }

        return result;
    }

    /// <summary>Applies the transfer functions of <c>feComponentTransfer</c> to the unpremultiplied colours.</summary>
    /// <param name="source">The input.</param>
    /// <param name="red">The function of the red component.</param>
    /// <param name="green">The function of the green component.</param>
    /// <param name="blue">The function of the blue component.</param>
    /// <param name="alpha">The function of the alpha.</param>
    /// <param name="ct">The token that cancels the operation.</param>
    /// <returns>A new image.</returns>
    internal static FilterImage ComponentTransfer(FilterImage source, in FilterTransfer red, in FilterTransfer green, in FilterTransfer blue, in FilterTransfer alpha, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        var result = new FilterImage(source.Width, source.Height);
        float[] input = source.Pixels;
        float[] output = result.Pixels;
        int rowSamples = source.Width * 4;
        for (int y = 0; y < source.Height; y++)
        {
            ct.ThrowIfCancellationRequested();
            int end = (y + 1) * rowSamples;
            for (int i = y * rowSamples; i < end; i += 4)
            {
                float a = input[i + 3];
                float r = 0f;
                float g = 0f;
                float b = 0f;
                if (a > 0f)
                {
                    float inverse = 1f / a;
                    r = Clamp01(input[i] * inverse);
                    g = Clamp01(input[i + 1] * inverse);
                    b = Clamp01(input[i + 2] * inverse);
                }

                float na = alpha.Apply(a);
                output[i] = red.Apply(r) * na;
                output[i + 1] = green.Apply(g) * na;
                output[i + 2] = blue.Apply(b) * na;
                output[i + 3] = na;
            }
        }

        return result;
    }

    /// <summary>Composites two images (<c>feComposite</c>) on premultiplied components.</summary>
    /// <param name="a">The first input, the source A.</param>
    /// <param name="b">The second input, the destination B.</param>
    /// <param name="op">The operator.</param>
    /// <param name="k1">The coefficient of <c>A × B</c> of <see cref="FilterCompositeOperator.Arithmetic"/>.</param>
    /// <param name="k2">The coefficient of A.</param>
    /// <param name="k3">The coefficient of B.</param>
    /// <param name="k4">The constant.</param>
    /// <param name="ct">The token that cancels the operation.</param>
    /// <returns>A new image. The result of <see cref="FilterCompositeOperator.Arithmetic"/> is clamped to [0, 1] and its colour to its alpha.</returns>
    internal static FilterImage Composite(FilterImage a, FilterImage b, FilterCompositeOperator op, double k1, double k2, double k3, double k4, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var result = new FilterImage(a.Width, a.Height);
        float[] pa = a.Pixels;
        float[] pb = b.Pixels;
        float[] po = result.Pixels;
        int rowSamples = a.Width * 4;
        for (int y = 0; y < a.Height; y++)
        {
            ct.ThrowIfCancellationRequested();
            int end = (y + 1) * rowSamples;
            for (int i = y * rowSamples; i < end; i += 4)
            {
                float aa = pa[i + 3];
                float ab = pb[i + 3];
                if (op == FilterCompositeOperator.Arithmetic)
                {
                    double alpha = Clamp01((k1 * aa * ab) + (k2 * aa) + (k3 * ab) + k4);
                    po[i + 3] = (float)alpha;
                    for (int c = 0; c < 3; c++)
                    {
                        double value = Clamp01((k1 * pa[i + c] * pb[i + c]) + (k2 * pa[i + c]) + (k3 * pb[i + c]) + k4);
                        po[i + c] = (float)Math.Min(value, alpha);
                    }

                    continue;
                }

                // The Porter-Duff factors of A and of B: out = A × fa + B × fb.
                float fa;
                float fb;
                switch (op)
                {
                    case FilterCompositeOperator.In:
                        fa = ab;
                        fb = 0f;
                        break;
                    case FilterCompositeOperator.Out:
                        fa = 1f - ab;
                        fb = 0f;
                        break;
                    case FilterCompositeOperator.Atop:
                        fa = ab;
                        fb = 1f - aa;
                        break;
                    case FilterCompositeOperator.Xor:
                        fa = 1f - ab;
                        fb = 1f - aa;
                        break;
                    default:
                        fa = 1f;
                        fb = 1f - aa;
                        break;
                }

                po[i] = (pa[i] * fa) + (pb[i] * fb);
                po[i + 1] = (pa[i + 1] * fa) + (pb[i + 1] * fb);
                po[i + 2] = (pa[i + 2] * fa) + (pb[i + 2] * fb);
                po[i + 3] = (aa * fa) + (ab * fb);
            }
        }

        return result;
    }

    /// <summary>Blends two images (<c>feBlend</c>) with a blend mode of Compositing and Blending Level 1.</summary>
    /// <param name="top">The first input, the source layer.</param>
    /// <param name="backdrop">The second input, the backdrop.</param>
    /// <param name="mode">The blend mode.</param>
    /// <param name="ct">The token that cancels the operation.</param>
    /// <returns>A new image: <c>co = cs × (1 − αb) + cb × (1 − αs) + αs × αb × B(Cb, Cs)</c> on premultiplied components, <c>αo = αs + αb − αs × αb</c>.</returns>
    internal static FilterImage Blend(FilterImage top, FilterImage backdrop, BlendMode mode, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(top);
        ArgumentNullException.ThrowIfNull(backdrop);
        var result = new FilterImage(top.Width, top.Height);
        float[] ps = top.Pixels;
        float[] pb = backdrop.Pixels;
        float[] po = result.Pixels;
        int rowSamples = top.Width * 4;
        for (int y = 0; y < top.Height; y++)
        {
            ct.ThrowIfCancellationRequested();
            int end = (y + 1) * rowSamples;
            for (int i = y * rowSamples; i < end; i += 4)
            {
                double alphaS = ps[i + 3];
                double alphaB = pb[i + 3];
                double alphaO = alphaS + alphaB - (alphaS * alphaB);
                if (!(alphaO > 0.0))
                {
                    continue;
                }

                var cs = new Rgb(0.0, 0.0, 0.0);
                var cb = new Rgb(0.0, 0.0, 0.0);
                if (alphaS > 0.0)
                {
                    cs = new Rgb(Clamp01(ps[i] / alphaS), Clamp01(ps[i + 1] / alphaS), Clamp01(ps[i + 2] / alphaS));
                }

                if (alphaB > 0.0)
                {
                    cb = new Rgb(Clamp01(pb[i] / alphaB), Clamp01(pb[i + 1] / alphaB), Clamp01(pb[i + 2] / alphaB));
                }

                Rgb blended = BlendColors(mode, cb, cs);
                double both = alphaS * alphaB;
                po[i] = (float)(ps[i] * (1.0 - alphaB) + pb[i] * (1.0 - alphaS) + (both * blended.R));
                po[i + 1] = (float)(ps[i + 1] * (1.0 - alphaB) + pb[i + 1] * (1.0 - alphaS) + (both * blended.G));
                po[i + 2] = (float)(ps[i + 2] * (1.0 - alphaB) + pb[i + 2] * (1.0 - alphaS) + (both * blended.B));
                po[i + 3] = (float)alphaO;
            }
        }

        return result;
    }

    /// <summary>The blend function B(Cb, Cs) of Compositing and Blending Level 1 on straight colours, for the fill overlay of images.</summary>
    internal static (double R, double G, double B) BlendRgb(BlendMode mode, (double R, double G, double B) backdrop, (double R, double G, double B) source)
    {
        Rgb blended = BlendColors(mode, new Rgb(backdrop.R, backdrop.G, backdrop.B), new Rgb(source.R, source.G, source.B));
        return (blended.R, blended.G, blended.B);
    }

    private static Rgb BlendColors(BlendMode mode, Rgb cb, Rgb cs)
    {
        switch (mode)
        {
            case BlendMode.Hue:
                return SetLuminosity(SetSaturation(cs, Saturation(cb)), Luminosity(cb));
            case BlendMode.Saturation:
                return SetLuminosity(SetSaturation(cb, Saturation(cs)), Luminosity(cb));
            case BlendMode.Color:
                return SetLuminosity(cs, Luminosity(cb));
            case BlendMode.Luminosity:
                return SetLuminosity(cb, Luminosity(cs));
            default:
                return new Rgb(BlendChannel(mode, cb.R, cs.R), BlendChannel(mode, cb.G, cs.G), BlendChannel(mode, cb.B, cs.B));
        }
    }

    private static double BlendChannel(BlendMode mode, double cb, double cs)
    {
        switch (mode)
        {
            case BlendMode.Multiply:
                return cb * cs;
            case BlendMode.Screen:
                return cb + cs - (cb * cs);
            case BlendMode.Overlay:
                return HardLight(cs, cb);
            case BlendMode.Darken:
                return Math.Min(cb, cs);
            case BlendMode.Lighten:
                return Math.Max(cb, cs);
            case BlendMode.ColorDodge:
                if (cb == 0.0)
                {
                    return 0.0;
                }

                return cs >= 1.0 ? 1.0 : Math.Min(1.0, cb / (1.0 - cs));
            case BlendMode.ColorBurn:
                if (cb >= 1.0)
                {
                    return 1.0;
                }

                return cs <= 0.0 ? 0.0 : 1.0 - Math.Min(1.0, (1.0 - cb) / cs);
            case BlendMode.HardLight:
                return HardLight(cb, cs);
            case BlendMode.SoftLight:
                return SoftLight(cb, cs);
            case BlendMode.Difference:
                return Math.Abs(cb - cs);
            case BlendMode.Exclusion:
                return cb + cs - (2.0 * cb * cs);
            default:
                return cs;
        }
    }

    private static double HardLight(double cb, double cs)
    {
        if (cs <= 0.5)
        {
            return cb * (2.0 * cs);
        }

        double s = (2.0 * cs) - 1.0;
        return cb + s - (cb * s);
    }

    private static double SoftLight(double cb, double cs)
    {
        if (cs <= 0.5)
        {
            return cb - ((1.0 - (2.0 * cs)) * cb * (1.0 - cb));
        }

        double d = cb <= 0.25 ? ((((16.0 * cb) - 12.0) * cb) + 4.0) * cb : Math.Sqrt(cb);
        return cb + (((2.0 * cs) - 1.0) * (d - cb));
    }

    private static double Luminosity(Rgb color)
    {
        return (0.3 * color.R) + (0.59 * color.G) + (0.11 * color.B);
    }

    private static double Saturation(Rgb color)
    {
        return Math.Max(color.R, Math.Max(color.G, color.B)) - Math.Min(color.R, Math.Min(color.G, color.B));
    }

    private static Rgb SetLuminosity(Rgb color, double luminosity)
    {
        double d = luminosity - Luminosity(color);
        return ClipColor(new Rgb(color.R + d, color.G + d, color.B + d));
    }

    private static Rgb SetSaturation(Rgb color, double saturation)
    {
        double max = Math.Max(color.R, Math.Max(color.G, color.B));
        double min = Math.Min(color.R, Math.Min(color.G, color.B));
        if (!(max > min))
        {
            return default;
        }

        double range = max - min;
        return new Rgb(
            ScaleToSaturation(color.R, min, range, saturation),
            ScaleToSaturation(color.G, min, range, saturation),
            ScaleToSaturation(color.B, min, range, saturation));
    }

    private static double ScaleToSaturation(double value, double min, double range, double saturation)
    {
        return value == min ? 0.0 : (value - min) * saturation / range;
    }

    private static Rgb ClipColor(Rgb color)
    {
        double l = Luminosity(color);
        double n = Math.Min(color.R, Math.Min(color.G, color.B));
        double x = Math.Max(color.R, Math.Max(color.G, color.B));
        if (n < 0.0)
        {
            double divisor = l - n;
            color = new Rgb(
                l + ((color.R - l) * l / divisor),
                l + ((color.G - l) * l / divisor),
                l + ((color.B - l) * l / divisor));
        }

        if (x > 1.0)
        {
            double divisor = x - l;
            double room = 1.0 - l;
            color = new Rgb(
                l + ((color.R - l) * room / divisor),
                l + ((color.G - l) * room / divisor),
                l + ((color.B - l) * room / divisor));
        }

        return color;
    }

    private static PixelRect Intersect(PixelRect area, int width, int height)
    {
        long x0 = Math.Max(0L, area.X);
        long y0 = Math.Max(0L, area.Y);
        long x1 = Math.Min(width, (long)area.X + area.Width);
        long y1 = Math.Min(height, (long)area.Y + area.Height);
        return x1 <= x0 || y1 <= y0 ? new PixelRect(0, 0, 0, 0) : new PixelRect((int)x0, (int)y0, (int)(x1 - x0), (int)(y1 - y0));
    }

    private static double Clamp01(double value)
    {
        return !(value > 0.0) ? 0.0 : (value >= 1.0 ? 1.0 : value);
    }

    private static float Clamp01(float value)
    {
        return !(value > 0f) ? 0f : (value >= 1f ? 1f : value);
    }

    private static float Transfer(float[] table, float value)
    {
        if (!(value > 0f))
        {
            return 0f;
        }

        if (value >= 1f)
        {
            return 1f;
        }

        float position = value * TableSteps;
        int index = (int)position;
        float fraction = position - index;
        float low = table[index];
        return low + ((table[index + 1] - low) * fraction);
    }

    private static float[] CreateTransferTable(bool decode)
    {
        float[] table = new float[TableSteps + 1];
        for (int i = 0; i <= TableSteps; i++)
        {
            double x = (double)i / TableSteps;
            table[i] = (float)(decode ? SrgbTransfer.Decode(x) : SrgbTransfer.Encode(x));
        }

        return table;
    }

    // ---- the Gaussian blur, one axis at a time ----

    /// <summary>Blurs premultiplied samples in their own array, as <see cref="GaussianBlur(FilterImage, PixelRect, double, double, FilterEdgeMode, double, CancellationToken)"/> does.</summary>
    internal static void BlurInPlace(float[] data, int width, int height, double sigmaX, double sigmaY, FilterEdgeMode edge, double boxFrom, CancellationToken ct)
    {
        double limit = (4.0 * Math.Max(width, height)) + 8.0;
        if (sigmaX > 0.0)
        {
            BlurAxis(data, width, height, horizontal: true, Math.Min(sigmaX, limit), edge, boxFrom, ct);
        }

        if (sigmaY > 0.0)
        {
            BlurAxis(data, width, height, horizontal: false, Math.Min(sigmaY, limit), edge, boxFrom, ct);
        }
    }

    private static void BlurAxis(float[] data, int width, int height, bool horizontal, double sigma, FilterEdgeMode edge, double boxFrom, CancellationToken ct)
    {
        int length = horizontal ? width : height;
        int lines = horizontal ? height : width;
        int sampleStep = horizontal ? 4 : width * 4;
        int lineStep = horizontal ? width * 4 : 4;
        var plan = BlurPlan.Create(sigma, boxFrom);
        int pad = plan.Reach;
        int count = length + (2 * pad);
        float[] first = new float[count * 4 * LinesAtOnce];
        float[] second = new float[count * 4 * LinesAtOnce];
        for (int line = 0; line < lines; line += LinesAtOnce)
        {
            ct.ThrowIfCancellationRequested();
            int origin = line * lineStep;
            int together = Math.Min(LinesAtOnce, lines - line);
            for (int i = 0; i < pad; i++)
            {
                Pad(i);
                Pad(pad + length + i);
            }

            Gather(data.AsSpan(origin), first.AsSpan(pad * together * 4), length, together, sampleStep, lineStep);
            float[] done = plan.Apply(first, second, count, together);
            Scatter(done.AsSpan(pad * together * 4), data.AsSpan(origin), length, together, sampleStep, lineStep);

            void Pad(int i)
            {
                int s = MapIndex(i - pad, length, edge);
                Span<float> target = first.AsSpan(i * together * 4, together * 4);
                if (s < 0)
                {
                    target.Clear();
                    return;
                }

                int at = origin + (s * sampleStep);
                for (int k = 0; k < together; k++)
                {
                    data.AsSpan(at + (k * lineStep), 4).CopyTo(target[(k * 4)..]);
                }
            }
        }
    }

    // Takes the samples of some lines so that the lines take turns sample by sample.
    private static void Gather(ReadOnlySpan<float> data, Span<float> target, int length, int lines, int sampleStep, int lineStep)
    {
        int next = 0;
        for (int i = 0; i < length; i++)
        {
            int at = i * sampleStep;
            for (int k = 0; k < lines; k++)
            {
                Vector128.Create(data.Slice(at, 4)).CopyTo(target.Slice(next, 4));
                at += lineStep;
                next += 4;
            }
        }
    }

    // Puts the samples of some lines back to where Gather took them.
    private static void Scatter(ReadOnlySpan<float> from, Span<float> data, int length, int lines, int sampleStep, int lineStep)
    {
        int next = 0;
        for (int i = 0; i < length; i++)
        {
            int at = i * sampleStep;
            for (int k = 0; k < lines; k++)
            {
                Vector128.Create(from.Slice(next, 4)).CopyTo(data.Slice(at, 4));
                at += lineStep;
                next += 4;
            }
        }
    }

    // Maps the index of a sample beyond the line to the sample that stands for it, or -1 for transparent black.
    private static int MapIndex(int index, int length, FilterEdgeMode edge)
    {
        if ((uint)index < (uint)length)
        {
            return index;
        }

        switch (edge)
        {
            case FilterEdgeMode.Duplicate:
                return index < 0 ? 0 : length - 1;
            case FilterEdgeMode.Wrap:
                int wrapped = index % length;
                return wrapped < 0 ? wrapped + length : wrapped;
            default:
                return -1;
        }
    }

    private readonly record struct Rgb(double R, double G, double B);

    /// <summary>How one line is blurred: three box blurs, or the convolution with a sampled Gaussian.</summary>
    private sealed class BlurPlan
    {
        private readonly (int Before, int After)[] _boxes;
        private readonly double[]? _weights;

        private BlurPlan(int reach, (int Before, int After)[] boxes, double[]? weights)
        {
            Reach = reach;
            _boxes = boxes;
            _weights = weights;
        }

        /// <summary>Gets the number of samples that an output sample depends on on each side: the padding that a line needs.</summary>
        internal int Reach { get; }

        internal static BlurPlan Create(double sigma, double boxFrom)
        {
            if (sigma >= boxFrom)
            {
                int d = (int)Math.Floor((sigma * BoxWidthFactor) + 0.5);
                if ((d & 1) == 1)
                {
                    int r = (d - 1) / 2;
                    return new BlurPlan(3 * r, [(r, r), (r, r), (r, r)], null);
                }

                int h = d / 2;
                return new BlurPlan(3 * h, [(h, h - 1), (h - 1, h), (h, h)], null);
            }

            int radius = Math.Max(1, (int)Math.Ceiling(sigma * 3.0));
            double[] weights = new double[(2 * radius) + 1];
            double sum = 0.0;
            for (int k = -radius; k <= radius; k++)
            {
                double w = DeterministicMath.Exp(-((double)k * k) / (2.0 * sigma * sigma));
                weights[k + radius] = w;
                sum += w;
            }

            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] /= sum;
            }

            return new BlurPlan(radius, [], weights);
        }

        /// <summary>Blurs the samples of padded lines, which take turns sample by sample; the samples at the ends of the padding are not meaningful afterwards.</summary>
        /// <returns>The buffer that holds the result, one of the two that were passed.</returns>
        internal float[] Apply(float[] first, float[] second, int count, int lines)
        {
            if (_weights is not null)
            {
                Convolve(first, second, count, lines, _weights);
                return second;
            }

            float[] from = first;
            float[] to = second;
            foreach ((int before, int after) in _boxes)
            {
                BoxPass(from, to, count, lines, before, after);
                (from, to) = (to, from);
            }

            return from;
        }

        // Every channel has a running sum of its own, in double precision.
        private static void BoxPass(float[] source, float[] destination, int count, int lines, int before, int after)
        {
            int step = lines * 4;
            var width = Vector128.Create((double)(before + after + 1));
            Span<Vector128<double>> sums = stackalloc Vector128<double>[lines * 2];
            sums.Clear();
            int last = Math.Min(after, count - 1);
            for (int k = 0; k <= last; k++)
            {
                Add(source.AsSpan(k * step, step), sums);
            }

            for (int i = 0; i < count; i++)
            {
                Span<float> target = destination.AsSpan(i * step, step);
                int added = i + 1 + after;
                int removed = i - before;
                if (added < count && removed >= 0)
                {
                    Slide(target, source.AsSpan(added * step, step), source.AsSpan(removed * step, step), sums, width);
                    continue;
                }

                for (int k = 0; k < sums.Length; k += 2)
                {
                    Vector128.Narrow(sums[k] / width, sums[k + 1] / width).CopyTo(target[(k * 2)..]);
                }

                if (added < count)
                {
                    Add(source.AsSpan(added * step, step), sums);
                }

                if (removed >= 0)
                {
                    ReadOnlySpan<float> samples = source.AsSpan(removed * step, step);
                    for (int k = 0; k < sums.Length; k += 2)
                    {
                        (Vector128<double> low, Vector128<double> high) = Vector128.Widen(Vector128.Create(samples.Slice(k * 2, 4)));
                        sums[k] -= low;
                        sums[k + 1] -= high;
                    }
                }
            }
        }

        // Writes the means of one place of the lines, then adds the samples that enter the box and takes away those that leave it, in this order.
        private static void Slide(Span<float> target, ReadOnlySpan<float> added, ReadOnlySpan<float> removed, Span<Vector128<double>> sums, Vector128<double> width)
        {
            ref float to = ref MemoryMarshal.GetReference(target);
            ref float plus = ref MemoryMarshal.GetReference(added);
            ref float minus = ref MemoryMarshal.GetReference(removed);
            int length = Math.Min(target.Length, Math.Min(added.Length, removed.Length));
            Span<Vector128<double>> pairs = sums[..(length / 2)];
            for (int k = 0; k + 1 < pairs.Length; k += 2)
            {
                nuint at = (nuint)(k * 2);
                Vector128<double> low = pairs[k];
                Vector128<double> high = pairs[k + 1];
                Vector128.Narrow(low / width, high / width).StoreUnsafe(ref to, at);
                (Vector128<double> plusLow, Vector128<double> plusHigh) = Vector128.Widen(Vector128.LoadUnsafe(ref plus, at));
                (Vector128<double> minusLow, Vector128<double> minusHigh) = Vector128.Widen(Vector128.LoadUnsafe(ref minus, at));
                pairs[k] = low + plusLow - minusLow;
                pairs[k + 1] = high + plusHigh - minusHigh;
            }
        }

        private static void Add(ReadOnlySpan<float> samples, Span<Vector128<double>> sums)
        {
            for (int k = 0; k < sums.Length; k += 2)
            {
                (Vector128<double> low, Vector128<double> high) = Vector128.Widen(Vector128.Create(samples.Slice(k * 2, 4)));
                sums[k] += low;
                sums[k + 1] += high;
            }
        }

        private static void Convolve(float[] source, float[] destination, int count, int lines, double[] weights)
        {
            int step = lines * 4;
            int radius = weights.Length / 2;
            Array.Clear(destination, 0, count * step);
            for (int at = radius * step; at < (count - radius) * step; at += 4)
            {
                Vector128<double> lowSum = Vector128<double>.Zero;
                Vector128<double> highSum = Vector128<double>.Zero;
                int from = at - (radius * step);
                foreach (double weight in weights)
                {
                    (Vector128<double> low, Vector128<double> high) = Vector128.Widen(Vector128.Create(source.AsSpan(from, 4)));
                    lowSum += weight * low;
                    highSum += weight * high;
                    from += step;
                }

                Vector128.Narrow(lowSum, highSum).CopyTo(destination, at);
            }
        }
    }
}
