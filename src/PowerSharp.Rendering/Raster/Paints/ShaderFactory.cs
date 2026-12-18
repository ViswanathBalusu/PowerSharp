// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Rendering.Raster.Compositing;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// Creates the paint source of a fill or stroke (spec 25 section 4.7, FR-RAS-130, T25.03.01): a constant colour for a
/// <see cref="SolidPaint"/> and an <see cref="ISpanShader"/> for the paint kinds that the tasks of S25.03 add.
/// </summary>
/// <remarks>
/// <para>
/// <b>Paint space.</b> A paint that has geometry is evaluated in paint space, the paint transform times the current transform
/// (<see cref="PaintSpace.Compose"/>, S03.04), so a factory call gets the transform that maps the space of the command to the device and
/// builds the <see cref="PaintSpaceMapper"/> of the paint from it. A paint space that cannot be inverted draws nothing
/// (FR-DLS-037): <see cref="TryCreate(Paint, Matrix3x2, out SpanSource)"/> returns <see langword="false"/> and the command changes no pixel.
/// </para>
/// <para>
/// <b>Kinds.</b> A paint kind whose shader is not implemented yet draws nothing, like a singular one. Each paint task of S25.03 adds its
/// case to <see cref="TryCreate(Paint, Matrix3x2, out SpanSource)"/>, with the mapper that it already receives.
/// </para>
/// </remarks>
internal static class ShaderFactory
{
    /// <summary>Creates the source that draws a paint.</summary>
    /// <param name="paint">The paint of the fill or stroke.</param>
    /// <param name="transform">The current transform of the render state: the matrix from the space of the command to the device.</param>
    /// <param name="source">Receives the source when the method returns <see langword="true"/>; the default source otherwise.</param>
    /// <returns>
    /// <see langword="true"/> when the paint draws pixels; <see langword="false"/> when the command must draw nothing because the paint
    /// space is singular or not finite (FR-DLS-037) or the shader of the paint kind is not implemented yet. The colour of a solid paint
    /// that is fully transparent is returned as a source, which the compositor skips (<see cref="SpanSource.IsTransparent"/>).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    internal static bool TryCreate(Paint paint, Matrix3x2 transform, out SpanSource source)
    {
        ArgumentNullException.ThrowIfNull(paint);
        source = default;
        if (paint is SolidPaint solid)
        {
            source = SolidShader.Create(solid.Color);
            return true;
        }

        // The paint space is validated first, so that a singular one draws nothing for every kind, also for those without a shader yet.
        if (!PaintSpaceMapper.TryCreate(paint, transform, out _))
        {
            return false;
        }

        // The shaders of the gradient and image paints are the tasks of S25.03; until they land the paint draws nothing. A pattern paint
        // needs the page of the render for its tile, so it is created by the overload that takes the context.
        return false;
    }

    /// <summary>
    /// Creates the source that draws a paint of the page that a context renders. A <see cref="PatternPaint"/> gets its tile surface from the
    /// tile cache of the context (<see cref="PatternShader"/>, FR-RAS-137, T25.03.07); every other kind is created as by
    /// <see cref="TryCreate(Paint, Matrix3x2, out SpanSource)"/>.
    /// </summary>
    /// <param name="context">The context of the render, whose page holds the resources of the paint.</param>
    /// <param name="paint">The paint of the fill or stroke.</param>
    /// <param name="transform">The current transform of the render state: the matrix from the space of the command to the device.</param>
    /// <param name="source">Receives the source when the method returns <see langword="true"/>; the default source otherwise.</param>
    /// <returns><see langword="true"/> when the paint draws pixels; <see langword="false"/> when the command must draw nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The tile of a pattern does not fit in the memory budget.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled while the tile of a pattern was drawn.</exception>
    internal static bool TryCreate(RenderContext context, Paint paint, Matrix3x2 transform, out SpanSource source)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(paint);
        if (paint is PatternPaint pattern)
        {
            return PatternShader.TryCreate(context, pattern, transform, out source);
        }

        return TryCreate(paint, transform, out source);
    }
}
