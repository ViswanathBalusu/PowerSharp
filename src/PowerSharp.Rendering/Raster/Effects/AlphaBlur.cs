// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>The blur of shadows, on one channel: the samples are those that <see cref="GaussianBlur.Blur16"/> gives for the alpha.</summary>
/// <remarks>The passes are those of <see cref="BlurPasses"/>, which have as many samples per pixel as the planes that they are given.</remarks>
internal static class AlphaBlur
{
    /// <summary>Blurs alpha into a plane.</summary>
    /// <param name="context">The context of the render: buffers and cancellation.</param>
    /// <param name="source">The alpha to blur.</param>
    /// <param name="sourceBounds">The rectangle that <paramref name="source"/> covers.</param>
    /// <param name="destination">The plane that receives the result, which is not the source.</param>
    /// <param name="destinationBounds">The rectangle, in the space of <paramref name="sourceBounds"/>, that <paramref name="destination"/> covers.</param>
    /// <param name="sigma">The standard deviation in device pixels.</param>
    /// <param name="outside">The value of every sample outside the source.</param>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffers do not fit in the memory budget.</exception>
    internal static void Blur(RenderContext context, AlphaRows source, LayerRect sourceBounds, AlphaPlane destination, LayerRect destinationBounds, double sigma, ushort outside = 0)
    {
        if (source.Width != sourceBounds.Width || source.Height != sourceBounds.Height)
        {
            throw new ArgumentException("The source does not have the size of its rectangle.", nameof(sourceBounds));
        }

        if (destination.Width != destinationBounds.Width || destination.Height != destinationBounds.Height)
        {
            throw new ArgumentException("The destination does not have the size of its rectangle.", nameof(destinationBounds));
        }

        BlurPasses.Run(context, BlurPlan.Create(sigma), new BlurPasses.Pixels(source), sourceBounds, new BlurPasses.Pixels(destination), destinationBounds, outside);
    }
}
