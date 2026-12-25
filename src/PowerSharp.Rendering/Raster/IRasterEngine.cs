// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Raster;

/// <summary>
/// What draws the commands of a page into pixels: the managed rasterizer or the native core (spec 25 section 4.15, FR-RAS-353). Everything
/// else of an output (size, background, colour post-processing, encoding) is the same managed code for every engine (FR-RAS-305).
/// </summary>
/// <remarks>
/// An engine can draw several pages at the same time on different threads, each into a surface of its own. It composites as the W3C Recommendation Compositing and Blending Level 1 and, for
/// groups and soft masks, ISO 32000-2, clause 11 define it.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IRasterEngine : IRasterIslandRenderer, IDisposable
{
    /// <summary>Gets the kind that rendered images report: <see cref="RasterBackendKind.Managed"/> or <see cref="RasterBackendKind.Native"/>.</summary>
    RasterBackendKind Kind { get; }

    /// <summary>Rents a transparent surface that <see cref="Draw"/> of this engine can draw into.</summary>
    /// <param name="width">The width in pixels, at least 1.</param>
    /// <param name="height">The height in pixels, at least 1.</param>
    /// <param name="budget">The budget that the pixels are charged to.</param>
    /// <returns>The surface; the caller disposes it.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The surface does not fit in the memory budget.</exception>
    IRasterSurface RentSurface(int width, int height, ResourceBudget budget);

    /// <summary>Draws the commands of a page over what the surface holds. The background colour of the page is already there.</summary>
    /// <param name="page">The page; an invalid one is refused before anything is drawn.</param>
    /// <param name="target">A surface of <see cref="RentSurface"/>.</param>
    /// <param name="parameters">How the page is drawn.</param>
    /// <param name="ct">The token that stops the drawing between commands.</param>
    /// <exception cref="ArgumentException"><paramref name="page"/> is invalid, or <paramref name="target"/> belongs to another engine.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A limit whose action is to fail was exceeded.</exception>
    void Draw(DisplayList page, IRasterSurface target, RasterDrawParameters parameters, CancellationToken ct);
}

/// <summary>The pixels that a raster engine draws into: premultiplied sRGB, 8 bits each of red, green, blue and alpha in this order.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IRasterSurface : IDisposable
{
    /// <summary>Gets the width in pixels.</summary>
    int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    int Height { get; }

    /// <summary>Gets the pixels of one row, <see cref="Width"/> × 4 bytes.</summary>
    /// <param name="y">The row, from 0 to <see cref="Height"/> − 1.</param>
    /// <returns>The row, valid until the surface is disposed.</returns>
    Span<byte> GetRow(int y);
}

/// <summary>How a raster engine draws one page.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record RasterDrawParameters
{
    /// <summary>Gets the budget of the render, whose reporter receives the diagnostics.</summary>
    public required ResourceBudget Budget { get; init; }

    /// <summary>Gets the transform from page points to pixels. The default is the identity, one pixel for each point.</summary>
    public Matrix3x2 DeviceTransform { get; init; } = Matrix3x2.Identity;

    /// <summary>Gets a value that tells whether edges are antialiased. The default is <see langword="true"/>.</summary>
    public bool Antialias { get; init; } = true;

    /// <summary>Gets the interpolation that replaces that of every image, or <see langword="null"/> (the default) to keep each one's own.</summary>
    public ImageInterpolation? InterpolationOverride { get; init; }

    /// <summary>Gets a value that tells whether the commands inside background artifacts are left out (<see cref="RasterBackground.Transparent"/>). The default is <see langword="false"/>.</summary>
    public bool SkipBackgroundArtifacts { get; init; }

    // Leaves glyph runs out, so that the pixels under the text remain (the layout measurement of the lint rules).
    internal bool SkipGlyphs { get; init; }
}
