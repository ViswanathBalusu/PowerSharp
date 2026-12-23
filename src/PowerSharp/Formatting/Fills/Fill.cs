// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formatting;

// The fill records of spec 10 section 3.3 (IR-FMT-001, FR-FMT-001, FR-FMT-003). The six fill kinds of EG_FillProperties are
// a closed hierarchy: the base constructor is not accessible outside the assembly, so a switch expression over the records
// is exhaustive. A declared fill that is null means "inherit" (FR-FMT-001); it is never represented by a record. The records
// are immutable and carry value equality, so one instance can be shared by shapes, groups, backgrounds, text runs, table
// cells, chart elements, SmartArt, line fills and fill overlays (FR-FMT-003). GradientFill, PatternFill and PictureFill are
// added by T10.01.02, T10.01.03 and T10.01.04 together with their static helpers.

/// <summary>
/// A fill as a file declares it (<c>EG_FillProperties</c>): <see cref="NoFill"/>, <see cref="GroupFill"/>, <see cref="SolidFill"/> and,
/// in later tasks, gradient, pattern and picture fills. A <see langword="null"/> declared fill means "inherit" and is never a
/// <see cref="Fill"/>. Fills are immutable records with value equality and are shared between every owner kind.
/// </summary>
/// <remarks>Maps to EG_FillProperties (<c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
[ModelHierarchy]
public abstract partial record Fill
{
    private protected Fill()
    {
    }

    /// <summary>Gets the shared "no fill" value (<c>a:noFill</c>).</summary>
    /// <remarks>Part of the mapping of EG_FillProperties (<c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c>) (ECMA-376 Part 1).</remarks>
    public static NoFill None => NoFill.Shared;

    /// <summary>Gets the shared "use the fill of the parent group" value (<c>a:grpFill</c>).</summary>
    /// <remarks>Part of the mapping of EG_FillProperties (<c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c>) (ECMA-376 Part 1).</remarks>
    public static GroupFill Group => GroupFill.Shared;

    /// <summary>Creates a solid fill (<c>a:solidFill</c>).</summary>
    /// <param name="color">The declared color with its ordered transforms.</param>
    /// <returns>A solid fill of <paramref name="color"/>.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of EG_FillProperties (<c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c>) (ECMA-376 Part 1).</remarks>
    public static SolidFill Solid(ColorSpec color)
    {
        return new SolidFill(color);
    }

    /// <summary>Creates a picture fill of one image (<c>a:blipFill</c>).</summary>
    /// <param name="image">The handle of the image in the image collection.</param>
    /// <param name="mode">The stretch or tile mode, or <see langword="null"/> to declare neither.</param>
    /// <returns>A picture fill whose blip embeds <paramref name="image"/>, with no crop, DPI or rotate-with-shape declaration.</returns>
    /// <remarks>Part of the mapping of EG_FillProperties (<c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c>) (ECMA-376 Part 1).</remarks>
    public static PictureFill Picture(ImageReference image, PictureFillMode? mode = null)
    {
        return new PictureFill(new Blip(image), mode: mode);
    }

    /// <summary>Creates a linear gradient fill (<c>a:gradFill</c> with <c>a:lin</c>) without tile rectangle, tile flip, scaling or rotate-with-shape declarations.</summary>
    /// <param name="angle">The direction of the stop axis, from 0 up to 21,599,999 units.</param>
    /// <param name="stops">Two or more stops in document order, with positions from 0 to 100,000.</param>
    /// <returns>A gradient fill with <see cref="LinearShading"/> at <paramref name="angle"/>.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="System.ArgumentException"><paramref name="stops"/> has fewer than two stops, or a stop has no color.</exception>
    /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="angle"/> is outside 0 to 21,599,999, or a stop position is outside 0 to 100,000.</exception>
    /// <remarks>Part of the mapping of EG_FillProperties (<c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c>) (ECMA-376 Part 1).</remarks>
    public static GradientFill LinearGradient(Angle angle, params GradientStop[] stops)
    {
        RequireTwoStops(stops);
        return new GradientFill(stops, new LinearShading(angle, null), null, TileFlip.None, null);
    }

    /// <summary>Creates a path gradient fill (<c>a:gradFill</c> with <c>a:path</c>) from a focus preset: the focus rectangle goes into the shading and the tile rectangle into the fill.</summary>
    /// <param name="kind">The path shape.</param>
    /// <param name="focus">The focus and tile rectangles, for example <see cref="GradientFocus.Center"/> or <see cref="GradientFocus.FromCorner(RectCorner)"/>.</param>
    /// <param name="stops">Two or more stops in document order, with positions from 0 to 100,000.</param>
    /// <returns>A gradient fill with <see cref="PathShading"/> of <paramref name="kind"/>.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="System.ArgumentException"><paramref name="stops"/> has fewer than two stops, or a stop has no color.</exception>
    /// <exception cref="System.ArgumentOutOfRangeException">A stop position is outside 0 to 100,000.</exception>
    /// <remarks>Part of the mapping of EG_FillProperties (<c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c>) (ECMA-376 Part 1).</remarks>
    public static GradientFill PathGradient(PathShadeKind kind, (RelativeRect Focus, RelativeRect Tile) focus, params GradientStop[] stops)
    {
        RequireTwoStops(stops);
        return new GradientFill(stops, new PathShading(kind, focus.Focus), focus.Tile, TileFlip.None, null);
    }

    /// <summary>Creates a path gradient fill (<c>a:gradFill</c> with <c>a:path</c>) from a focus rectangle, without a tile rectangle.</summary>
    /// <param name="kind">The path shape.</param>
    /// <param name="focusRect">The focus rectangle (<c>a:fillToRect</c>).</param>
    /// <param name="stops">Two or more stops in document order, with positions from 0 to 100,000.</param>
    /// <returns>A gradient fill with <see cref="PathShading"/> of <paramref name="kind"/>.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="System.ArgumentException"><paramref name="stops"/> has fewer than two stops, or a stop has no color.</exception>
    /// <exception cref="System.ArgumentOutOfRangeException">A stop position is outside 0 to 100,000.</exception>
    /// <remarks>Part of the mapping of EG_FillProperties (<c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c>) (ECMA-376 Part 1).</remarks>
    public static GradientFill PathGradient(PathShadeKind kind, RelativeRect focusRect, params GradientStop[] stops)
    {
        RequireTwoStops(stops);
        return new GradientFill(stops, new PathShading(kind, focusRect), null, TileFlip.None, null);
    }

    /// <summary>Creates a pattern fill (<c>a:pattFill</c>) of a preset and two colors.</summary>
    /// <param name="pattern">The preset pattern.</param>
    /// <param name="foreground">The declared foreground color.</param>
    /// <param name="background">The declared background color.</param>
    /// <returns>A pattern fill.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="foreground"/> or <paramref name="background"/> is <see langword="null"/>.</exception>
    /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="pattern"/> is <see cref="PresetPattern.Unknown"/> or not a defined member.</exception>
    /// <remarks>Part of the mapping of EG_FillProperties (<c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c>) (ECMA-376 Part 1).</remarks>
    public static PatternFill Pattern(PresetPattern pattern, ColorSpec foreground, ColorSpec background)
    {
        ArgumentNullException.ThrowIfNull(foreground);
        ArgumentNullException.ThrowIfNull(background);
        if ((uint)pattern >= (uint)PresetPatternTokens.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(pattern), pattern, "The pattern must be one of the 54 schema presets.");
        }

        return new PatternFill(pattern, foreground, background);
    }

    private static void RequireTwoStops(GradientStop[] stops)
    {
        ArgumentNullException.ThrowIfNull(stops);
        if (stops.Length < 2)
        {
            throw new ArgumentException("A gradient helper needs at least two stops.", nameof(stops));
        }
    }
}

/// <summary>The fill that paints nothing (<c>a:noFill</c>). All instances are equal; <see cref="Fill.None"/> is the shared one.</summary>
/// <remarks>Maps to <c>a:noFill</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record NoFill : Fill
{
    internal static readonly NoFill Shared = new();
}

/// <summary>The fill that uses the fill of the enclosing group shape (<c>a:grpFill</c>). All instances are equal; <see cref="Fill.Group"/> is the shared one.</summary>
/// <remarks>Maps to <c>a:grpFill</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record GroupFill : Fill
{
    internal static readonly GroupFill Shared = new();
}
