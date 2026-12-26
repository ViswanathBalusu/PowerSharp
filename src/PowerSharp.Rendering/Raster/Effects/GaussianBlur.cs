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
/// device pixels and a separable kernel of half-width ⌈3σ⌉ in 16-bit fixed point on 16-bit premultiplied intermediates, which above
/// σ = <see cref="BlurPlan.LargestSigma"/> runs on reduced samples (<see cref="BlurPlan"/>).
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
/// <b>Passes.</b> The passes are those of <see cref="BlurPasses"/>. Up to σ = <see cref="BlurPlan.LargestSigma"/> a horizontal pass gives
/// h = (Σ q_i w + 32,768) >> 16 with w = v × 257 for an 8-bit sample v, and a vertical pass <see cref="Surface16.Narrow"/>((Σ q_i h +
/// 32,768) >> 16). Pixels outside the source surface are transparent. All sums are unsigned 32-bit integers, which hold 65,536 × 65,535
/// exactly; the arithmetic is integer only, so the bytes are the same on every platform. All passes are linear with weights that are not
/// negative and their roundings are monotonic, so a premultiplied pixel stays premultiplied, and a kernel of one weight is the identity.
/// </para>
/// <para>
/// <b>Bounds.</b> The result covers any rectangle of device pixels (<see cref="Blur"/>). For the <see cref="BlurEffect"/> of a layer
/// (<see cref="Apply"/>) it is the content rectangle of the layer when the blur does not grow, so the content is blurred in place and
/// clipped to it, and the content rectangle grown by ⌈3σ⌉ = ⌈1.5 × radius⌉ on every side (FR-RAS-238, the kernel extent that
/// <c>EffectBounds</c> of spec 03 also uses) when it grows, cut down to the area that the composite can reach. On reduced samples a pixel
/// farther away than that still counts by less than a step of 8 bits (<see cref="BlurPlan.Support"/>): that is cut off.
/// </para>
/// </remarks>
internal static class GaussianBlur
{
    /// <summary>The fixed-point one of the kernel weights: 2^16.</summary>
    internal const int WeightOne = 65_536;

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

    /// <summary>Blurs a surface into another, or into itself, as <see cref="BlurPlan.Create"/> plans it.</summary>
    /// <param name="context">The context of the render: pool, buffers and cancellation.</param>
    /// <param name="source">The premultiplied pixels to blur.</param>
    /// <param name="sourceBounds">The rectangle that <paramref name="source"/> covers; its size is that of the surface.</param>
    /// <param name="destination">The surface that receives the result; it may be <paramref name="source"/> when the rectangles are equal.</param>
    /// <param name="destinationBounds">The rectangle, in the space of <paramref name="sourceBounds"/>, that <paramref name="destination"/> covers.</param>
    /// <param name="sigma">The standard deviation in device pixels.</param>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void Blur(RenderContext context, Surface source, LayerRect sourceBounds, Surface destination, LayerRect destinationBounds, double sigma)
    {
        Run(context, source, sourceBounds, destination, destinationBounds, BlurPlan.Create(sigma));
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
        Run(context, source, sourceBounds, destination, destinationBounds, BlurPlan.Exact(sigma));
    }

    /// <summary>
    /// Blurs a 16-bit surface into another, or into itself, without narrowing (the 16-bit intermediates of T25.05.08). For a surface widened
    /// from 8 bits narrowing the result gives exactly the bytes of <see cref="Blur"/>.
    /// </summary>
    /// <param name="context">The context of the render: pool, buffers and cancellation.</param>
    /// <param name="source">The premultiplied 16-bit samples to blur.</param>
    /// <param name="sourceBounds">The rectangle that <paramref name="source"/> covers; its size is that of the surface.</param>
    /// <param name="destination">The surface that receives the result; it may be <paramref name="source"/> when the rectangles are equal.</param>
    /// <param name="destinationBounds">The rectangle, in the space of <paramref name="sourceBounds"/>, that <paramref name="destination"/> covers.</param>
    /// <param name="sigma">The standard deviation in device pixels.</param>
    /// <param name="outside">The value of every sample outside the source.</param>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void Blur16(RenderContext context, Surface16 source, LayerRect sourceBounds, Surface16 destination, LayerRect destinationBounds, double sigma, ushort outside = 0)
    {
        ArgumentNullException.ThrowIfNull(context);
        CheckSurfaces16(source, sourceBounds, destination, destinationBounds);
        BlurPasses.Run(context, BlurPlan.Create(sigma), new BlurPasses.Pixels(source), sourceBounds, new BlurPasses.Pixels(destination), destinationBounds, outside);
    }

    private static void Run(RenderContext context, Surface source, LayerRect sourceBounds, Surface destination, LayerRect destinationBounds, in BlurPlan plan)
    {
        ArgumentNullException.ThrowIfNull(context);
        CheckSurfaces(source, sourceBounds, destination, destinationBounds);
        BlurPasses.Run(context, in plan, new BlurPasses.Pixels(source), sourceBounds, new BlurPasses.Pixels(destination), destinationBounds, outside: 0);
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
