// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Effects;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// The Gaussian blur of the raster backend (spec 25 sections 6.7 and 7, FR-RAS-231, FR-RAS-238, RR-RAS-010, T25.05.06): σ = radius ÷ 2 in
/// device pixels, a separable kernel of half-width ⌈3σ⌉ in 16-bit fixed point on 16-bit premultiplied intermediates, and the three-box
/// approximation of the Filter Effects specification above σ = <see cref="BoxApproximationThreshold"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Kernel.</b> The weights e^(−i² ÷ 2σ²) for i from −n to n, n = ⌈3σ⌉, are computed with <see cref="DeterministicMath.Exp"/> in
/// <see cref="double"/>, normalized by their sum and scaled to 65,536. Every weight but the centre one is rounded half up; the centre
/// weight takes the residue, so that the weights sum to exactly 65,536. When the residue would put the centre weight more than one unit
/// away from its exact value, the pair of side weights that was rounded down the most (or up, for the other sign) is moved up (down) by
/// one unit and the centre down (up) by two, until it is within one unit; the closest pair to the centre wins a tie. Every weight is then
/// within 1/65,536 of the normalized Gaussian, and the kernel is symmetric.
/// </para>
/// <para>
/// <b>Passes.</b> The horizontal pass reads the 8-bit premultiplied surface and writes a <see cref="Surface16"/>: h = (Σ q_i v × 257 +
/// 32,768) >> 16, the 16-bit value of the weighted sum rounded half up. The vertical pass reads the 16-bit rows and writes the 8-bit
/// result: <see cref="Surface16.Narrow"/>((Σ q_i h + 32,768) >> 16). Pixels outside the source surface are transparent. All sums are
/// unsigned 32-bit integers, which hold 65,536 × 65,535 exactly; the arithmetic is integer only, so the bytes are the same on every
/// platform. Both passes are linear and their roundings monotonic, so a premultiplied pixel stays premultiplied, and a kernel of one
/// weight is the identity.
/// </para>
/// <para>
/// <b>Bounds.</b> The result covers any rectangle of device pixels (<see cref="Blur"/>). For the <see cref="BlurEffect"/> of a layer
/// (<see cref="Apply"/>) it is the content rectangle of the layer when the blur does not grow, so the content is blurred in place and
/// clipped to it, and the content rectangle grown by ⌈3σ⌉ = ⌈1.5 × radius⌉ on every side (FR-RAS-238, the kernel extent that
/// <c>EffectBounds</c> of spec 03 also uses) when it grows, cut down to the area that the composite can reach.
/// </para>
/// </remarks>
internal static class GaussianBlur
{
    /// <summary>
    /// The σ in device pixels above which <see cref="BoxBlurApproximation"/> replaces the exact kernel (FR-RAS-231). The one switch of the
    /// choice, so that the decision of spec 25 open question 8 changes this constant alone.
    /// </summary>
    internal const double BoxApproximationThreshold = 8.0;

    /// <summary>The fixed-point one of the kernel weights: 2^16.</summary>
    internal const int WeightOne = 65_536;

    /// <summary>Tells whether a blur of a given σ uses the three-box approximation: σ above <see cref="BoxApproximationThreshold"/>.</summary>
    /// <param name="sigma">The standard deviation in device pixels.</param>
    /// <returns><see langword="true"/> for the box path.</returns>
    internal static bool UsesBoxApproximation(double sigma)
    {
        return sigma > BoxApproximationThreshold;
    }

    /// <summary>Gives the half-width of the kernel: ⌈3σ⌉, 0 for a σ that is 0, negative or not a number.</summary>
    /// <param name="sigma">The standard deviation in device pixels, at most <see cref="EffectRadius.MaxDeviceRadius"/> ÷ 2.</param>
    /// <returns>The number of pixels the blur reaches on each side.</returns>
    internal static int HalfWidth(double sigma)
    {
        if (!(sigma > 0.0))
        {
            return 0;
        }

        return checked((int)Math.Ceiling(3.0 * Math.Min(sigma, EffectRadius.MaxDeviceRadius)));
    }

    /// <summary>Computes the 16-bit fixed-point weights of the exact kernel.</summary>
    /// <param name="sigma">The standard deviation in device pixels.</param>
    /// <returns>2n + 1 weights, n = <see cref="HalfWidth"/>, whose sum is <see cref="WeightOne"/>; the weight of offset i is at index i + n.</returns>
    internal static int[] Kernel(double sigma)
    {
        int n = HalfWidth(sigma);
        if (n == 0)
        {
            return [WeightOne];
        }

        // The Gaussian at offsets 0..n, summed from the smallest term up.
        double[] gauss = new double[n + 1];
        double twoSigmaSquared = 2.0 * sigma * sigma;
        gauss[0] = 1.0;
        double sides = 0.0;
        for (int i = n; i >= 1; i--)
        {
            double d = i;
            gauss[i] = DeterministicMath.Exp(-(d * d) / twoSigmaSquared);
            sides += gauss[i];
        }

        double total = 1.0 + (2.0 * sides);
        double[] exact = new double[n + 1];
        int[] weights = new int[n + 1];
        long sideSum = 0;
        for (int i = 0; i <= n; i++)
        {
            exact[i] = gauss[i] * WeightOne / total;
            if (i > 0)
            {
                weights[i] = (int)Math.Floor(exact[i] + 0.5);
                sideSum += weights[i];
            }
        }

        long centre = WeightOne - (2 * sideSum);

        // Bring the centre within one unit of its exact value by moving the side pairs that were rounded the furthest.
        while (centre - exact[0] > 1.0)
        {
            int pick = Extreme(weights, exact, n, lowest: true);
            weights[pick]++;
            centre -= 2;
        }

        while (centre - exact[0] < -1.0)
        {
            int pick = Extreme(weights, exact, n, lowest: false);
            weights[pick]--;
            centre += 2;
        }

        weights[0] = checked((int)centre);
        int[] kernel = new int[(2 * n) + 1];
        for (int i = 0; i <= n; i++)
        {
            kernel[n + i] = weights[i];
            kernel[n - i] = weights[i];
        }

        return kernel;
    }

    /// <summary>
    /// Applies a <see cref="BlurEffect"/> to the content of a layer: in place when it does not grow, into a new surface over the grown
    /// rectangle when it does (FR-RAS-238). A radius that converts to σ = 0 returns the content as it is.
    /// </summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="effect">The blur.</param>
    /// <param name="content">The content of the layer.</param>
    /// <param name="visible">The rectangle, in the space of <see cref="LayerContent.Bounds"/>, that the composite can reach; a grown result is cut down to it.</param>
    /// <returns>The blurred content: the same surface without grow, otherwise a surface rented from the pool that the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="effect"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The surfaces do not fit in the memory budget.</exception>
    internal static LayerContent Apply(RenderContext context, BlurEffect effect, LayerContent content, LayerRect visible)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(effect);
        double sigma = EffectRadius.ToDevicePixels(context, effect.Radius, "blur") / 2.0;
        LayerRect bounds = content.Bounds;
        if (HalfWidth(sigma) == 0 || bounds.IsEmpty)
        {
            return content;
        }

        if (!effect.GrowBounds)
        {
            Blur(context, content.Surface, bounds, content.Surface, bounds, sigma);
            return content;
        }

        LayerRect output = Intersect(Grow(bounds, HalfWidth(sigma)), visible);
        if (output.IsEmpty)
        {
            return content;
        }

        Surface destination = context.Surfaces.Rent(output.Width, output.Height);
        try
        {
            Blur(context, content.Surface, bounds, destination, output, sigma);
        }
        catch
        {
            destination.Dispose();
            throw;
        }

        return new LayerContent(destination, output);
    }

    /// <summary>
    /// Blurs a surface into another, or into itself, with the exact kernel up to σ = <see cref="BoxApproximationThreshold"/> and the
    /// three-box approximation above it.
    /// </summary>
    /// <param name="context">The context of the render: pool, buffers and cancellation.</param>
    /// <param name="source">The premultiplied pixels to blur.</param>
    /// <param name="sourceBounds">The rectangle that <paramref name="source"/> covers; its size is that of the surface.</param>
    /// <param name="destination">The surface that receives the result; it may be <paramref name="source"/> when the rectangles are equal.</param>
    /// <param name="destinationBounds">The rectangle, in the space of <paramref name="sourceBounds"/>, that <paramref name="destination"/> covers.</param>
    /// <param name="sigma">The standard deviation in device pixels.</param>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void Blur(RenderContext context, Surface source, LayerRect sourceBounds, Surface destination, LayerRect destinationBounds, double sigma)
    {
        if (UsesBoxApproximation(sigma))
        {
            BoxBlurApproximation.Blur(context, source, sourceBounds, destination, destinationBounds, sigma);
        }
        else
        {
            BlurExact(context, source, sourceBounds, destination, destinationBounds, sigma);
        }
    }

    /// <summary>Blurs a surface with the exact kernel of <see cref="Kernel"/>, whatever σ is.</summary>
    /// <param name="context">The context of the render: pool, buffers and cancellation.</param>
    /// <param name="source">The premultiplied pixels to blur.</param>
    /// <param name="sourceBounds">The rectangle that <paramref name="source"/> covers; its size is that of the surface.</param>
    /// <param name="destination">The surface that receives the result; it may be <paramref name="source"/> when the rectangles are equal.</param>
    /// <param name="destinationBounds">The rectangle, in the space of <paramref name="sourceBounds"/>, that <paramref name="destination"/> covers.</param>
    /// <param name="sigma">The standard deviation in device pixels.</param>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void BlurExact(RenderContext context, Surface source, LayerRect sourceBounds, Surface destination, LayerRect destinationBounds, double sigma)
    {
        ArgumentNullException.ThrowIfNull(context);
        CheckSurfaces(source, sourceBounds, destination, destinationBounds);
        int[] kernel = Kernel(sigma);
        int n = kernel.Length / 2;
        int sourceWidth = source.Width;
        int sourceHeight = source.Height;
        int width = destination.Width;
        int height = destination.Height;
        int dx = checked(destinationBounds.Left - sourceBounds.Left);
        int dy = checked(destinationBounds.Top - sourceBounds.Top);

        using Surface16 middle = context.Surfaces.Rent16(width, sourceHeight);

        // Horizontal: 8-bit source rows into 16-bit rows of the destination's columns.
        for (int y = 0; y < sourceHeight; y++)
        {
            CheckCancellation(context, y);
            ReadOnlySpan<byte> from = source.GetRow(y);
            Span<ushort> to = middle.GetRow(y);
            for (int x = 0; x < width; x++)
            {
                int sx = x + dx;
                int lo = Math.Max(-n, -sx);
                int hi = Math.Min(n, sourceWidth - 1 - sx);
                if (lo > hi)
                {
                    continue;
                }

                uint r = 0;
                uint g = 0;
                uint b = 0;
                uint a = 0;
                for (int i = lo; i <= hi; i++)
                {
                    uint q = (uint)kernel[i + n];
                    int p = (sx + i) * Surface.BytesPerPixel;
                    r += q * from[p];
                    g += q * from[p + 1];
                    b += q * from[p + 2];
                    a += q * from[p + 3];
                }

                int o = x * Surface16.SamplesPerPixel;
                to[o] = ToSixteen(r);
                to[o + 1] = ToSixteen(g);
                to[o + 2] = ToSixteen(b);
                to[o + 3] = ToSixteen(a);
            }
        }

        // Vertical: 16-bit rows into the 8-bit destination, one output row at a time.
        int samples = width * Surface16.SamplesPerPixel;
        using RentedBuffer<uint> sums = context.Budget.Buffers.Rent<uint>(samples);
        Span<uint> acc = sums.Span;
        for (int y = 0; y < height; y++)
        {
            CheckCancellation(context, y);
            acc.Clear();
            int sy = y + dy;
            int lo = Math.Max(-n, -sy);
            int hi = Math.Min(n, sourceHeight - 1 - sy);
            for (int i = lo; i <= hi; i++)
            {
                uint q = (uint)kernel[i + n];
                ReadOnlySpan<ushort> row = middle.GetRow(sy + i);
                for (int k = 0; k < samples; k++)
                {
                    acc[k] += q * row[k];
                }
            }

            Span<byte> to = destination.GetRow(y);
            for (int k = 0; k < samples; k++)
            {
                to[k] = Surface16.Narrow((ushort)((acc[k] + 32_768u) >> 16));
            }
        }
    }

    /// <summary>
    /// Blurs a 16-bit surface into another, or into itself, without narrowing: the exact kernel up to σ =
    /// <see cref="BoxApproximationThreshold"/> and the three-box approximation above it (the 16-bit intermediates of T25.05.08).
    /// </summary>
    /// <remarks>
    /// The passes are those of <see cref="Blur"/> with 16-bit samples in and out: the horizontal pass gives (Σ q_i w + 32,768) >> 16 and
    /// the vertical pass (Σ q_i h + 32,768) >> 16. For a surface widened from 8 bits (w = v × 257) the horizontal sums are those of the
    /// 8-bit path, so narrowing the result gives exactly the bytes of <see cref="Blur"/>.
    /// </remarks>
    /// <param name="context">The context of the render: pool, buffers and cancellation.</param>
    /// <param name="source">The premultiplied 16-bit samples to blur.</param>
    /// <param name="sourceBounds">The rectangle that <paramref name="source"/> covers; its size is that of the surface.</param>
    /// <param name="destination">The surface that receives the result; it may be <paramref name="source"/> when the rectangles are equal.</param>
    /// <param name="destinationBounds">The rectangle, in the space of <paramref name="sourceBounds"/>, that <paramref name="destination"/> covers.</param>
    /// <param name="sigma">The standard deviation in device pixels.</param>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void Blur16(RenderContext context, Surface16 source, LayerRect sourceBounds, Surface16 destination, LayerRect destinationBounds, double sigma)
    {
        if (UsesBoxApproximation(sigma))
        {
            BoxBlurApproximation.Blur16(context, source, sourceBounds, destination, destinationBounds, sigma);
        }
        else
        {
            BlurExact16(context, source, sourceBounds, destination, destinationBounds, sigma);
        }
    }

    /// <summary>Blurs a 16-bit surface with the exact kernel of <see cref="Kernel"/>, whatever σ is, without narrowing.</summary>
    /// <param name="context">The context of the render: pool, buffers and cancellation.</param>
    /// <param name="source">The premultiplied 16-bit samples to blur.</param>
    /// <param name="sourceBounds">The rectangle that <paramref name="source"/> covers; its size is that of the surface.</param>
    /// <param name="destination">The surface that receives the result; it may be <paramref name="source"/> when the rectangles are equal.</param>
    /// <param name="destinationBounds">The rectangle, in the space of <paramref name="sourceBounds"/>, that <paramref name="destination"/> covers.</param>
    /// <param name="sigma">The standard deviation in device pixels.</param>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void BlurExact16(RenderContext context, Surface16 source, LayerRect sourceBounds, Surface16 destination, LayerRect destinationBounds, double sigma)
    {
        ArgumentNullException.ThrowIfNull(context);
        CheckSurfaces16(source, sourceBounds, destination, destinationBounds);
        int[] kernel = Kernel(sigma);
        int n = kernel.Length / 2;
        int sourceWidth = source.Width;
        int sourceHeight = source.Height;
        int width = destination.Width;
        int height = destination.Height;
        int dx = checked(destinationBounds.Left - sourceBounds.Left);
        int dy = checked(destinationBounds.Top - sourceBounds.Top);

        using Surface16 middle = context.Surfaces.Rent16(width, sourceHeight);

        // Horizontal: 16-bit source rows into 16-bit rows of the destination's columns; Σ q w is at most 65,536 × 65,535.
        for (int y = 0; y < sourceHeight; y++)
        {
            CheckCancellation(context, y);
            ReadOnlySpan<ushort> from = source.GetRow(y);
            Span<ushort> to = middle.GetRow(y);
            for (int x = 0; x < width; x++)
            {
                int sx = x + dx;
                int lo = Math.Max(-n, -sx);
                int hi = Math.Min(n, sourceWidth - 1 - sx);
                if (lo > hi)
                {
                    continue;
                }

                uint r = 0;
                uint g = 0;
                uint b = 0;
                uint a = 0;
                for (int i = lo; i <= hi; i++)
                {
                    uint q = (uint)kernel[i + n];
                    int p = (sx + i) * Surface16.SamplesPerPixel;
                    r += q * from[p];
                    g += q * from[p + 1];
                    b += q * from[p + 2];
                    a += q * from[p + 3];
                }

                int o = x * Surface16.SamplesPerPixel;
                to[o] = (ushort)((r + 32_768u) >> 16);
                to[o + 1] = (ushort)((g + 32_768u) >> 16);
                to[o + 2] = (ushort)((b + 32_768u) >> 16);
                to[o + 3] = (ushort)((a + 32_768u) >> 16);
            }
        }

        // Vertical: 16-bit rows into the 16-bit destination, one output row at a time.
        int samples = width * Surface16.SamplesPerPixel;
        using RentedBuffer<uint> sums = context.Budget.Buffers.Rent<uint>(samples);
        Span<uint> acc = sums.Span;
        for (int y = 0; y < height; y++)
        {
            CheckCancellation(context, y);
            acc.Clear();
            int sy = y + dy;
            int lo = Math.Max(-n, -sy);
            int hi = Math.Min(n, sourceHeight - 1 - sy);
            for (int i = lo; i <= hi; i++)
            {
                uint q = (uint)kernel[i + n];
                ReadOnlySpan<ushort> row = middle.GetRow(sy + i);
                for (int k = 0; k < samples; k++)
                {
                    acc[k] += q * row[k];
                }
            }

            Span<ushort> to = destination.GetRow(y);
            for (int k = 0; k < samples; k++)
            {
                to[k] = (ushort)((acc[k] + 32_768u) >> 16);
            }
        }
    }

    /// <summary>Checks that the 16-bit surfaces have the sizes of their rectangles.</summary>
    internal static void CheckSurfaces16(Surface16 source, LayerRect sourceBounds, Surface16 destination, LayerRect destinationBounds)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        if (source.Width != sourceBounds.Width || source.Height != sourceBounds.Height)
        {
            throw new ArgumentException("The source surface does not have the size of its rectangle.", nameof(sourceBounds));
        }

        if (destination.Width != destinationBounds.Width || destination.Height != destinationBounds.Height)
        {
            throw new ArgumentException("The destination surface does not have the size of its rectangle.", nameof(destinationBounds));
        }

        if (ReferenceEquals(source, destination) && sourceBounds != destinationBounds)
        {
            throw new ArgumentException("A surface is blurred in place only over its own rectangle.", nameof(destinationBounds));
        }
    }

    /// <summary>Checks that the surfaces have the sizes of their rectangles.</summary>
    internal static void CheckSurfaces(Surface source, LayerRect sourceBounds, Surface destination, LayerRect destinationBounds)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        if (source.Width != sourceBounds.Width || source.Height != sourceBounds.Height)
        {
            throw new ArgumentException("The source surface does not have the size of its rectangle.", nameof(sourceBounds));
        }

        if (destination.Width != destinationBounds.Width || destination.Height != destinationBounds.Height)
        {
            throw new ArgumentException("The destination surface does not have the size of its rectangle.", nameof(destinationBounds));
        }

        if (ReferenceEquals(source, destination) && sourceBounds != destinationBounds)
        {
            throw new ArgumentException("A surface is blurred in place only over its own rectangle.", nameof(destinationBounds));
        }
    }

    /// <summary>Checks the cancellation of the render every <see cref="SpanCompositor.CancellationCheckRows"/> rows.</summary>
    internal static void CheckCancellation(RenderContext context, int row)
    {
        if (row % SpanCompositor.CancellationCheckRows == 0)
        {
            context.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Grows a rectangle by a number of pixels on every side.</summary>
    internal static LayerRect Grow(LayerRect rect, int amount)
    {
        return new LayerRect(checked(rect.Left - amount), checked(rect.Top - amount), checked(rect.Right + amount), checked(rect.Bottom + amount));
    }

    /// <summary>Intersects two rectangles; the result is empty (<see langword="default"/>) when they do not overlap.</summary>
    internal static LayerRect Intersect(LayerRect a, LayerRect b)
    {
        var result = new LayerRect(Math.Max(a.Left, b.Left), Math.Max(a.Top, b.Top), Math.Min(a.Right, b.Right), Math.Min(a.Bottom, b.Bottom));
        return result.IsEmpty ? default : result;
    }

    // The 16-bit value of a sum of weights (summing to 65,536) times 8-bit values: (sum × 257 + 32,768) >> 16, below 2^32.
    private static ushort ToSixteen(uint sum)
    {
        return (ushort)(((sum * 257u) + 32_768u) >> 16);
    }

    // The side weight (offset 1..n) whose rounding error is the lowest (or the highest), the one nearest the centre on a tie.
    private static int Extreme(int[] weights, double[] exact, int n, bool lowest)
    {
        int pick = 1;
        double best = weights[1] - exact[1];
        for (int i = 2; i <= n; i++)
        {
            double error = weights[i] - exact[i];
            if (lowest ? error < best : error > best)
            {
                best = error;
                pick = i;
            }
        }

        return pick;
    }
}
