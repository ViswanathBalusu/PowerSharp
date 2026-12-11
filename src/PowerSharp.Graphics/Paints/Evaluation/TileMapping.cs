// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// The grid of tiles of an <see cref="ImagePaint"/> or a <see cref="PatternPaint"/> as the reference evaluator and the backends
/// use it (spec 03 section 4.3 and section 6.4, FR-DLS-036): it maps a point of tiling space to the tile that holds the point and
/// to the position of the point within the content of that tile.
/// </summary>
/// <remarks>
/// <para>
/// All geometry is in <em>tiling space</em>, the space that the transform of the paint maps to the space of the command; the
/// evaluators map a point of the command through the inverse of that transform first. The grid has square-cornered, axis-aligned
/// tiles of <see cref="TileWidth"/> by <see cref="TileHeight"/>. The tile (0, 0) has its top-left corner at (<see cref="OriginX"/>,
/// <see cref="OriginY"/>); column <c>i</c> covers <c>[OriginX + i × TileWidth, OriginX + (i + 1) × TileWidth)</c> and row <c>j</c>
/// covers the same on the vertical axis, so the left and top edges belong to the tile. The y axis points down, as on the page.
/// </para>
/// <para>
/// For an image paint the tile size is the natural size of the image times <see cref="ImagePaint.ScaleX"/> and
/// <see cref="ImagePaint.ScaleY"/> (the caller supplies the natural size, see <see cref="ImagePaintEvaluator.GetNaturalSize"/>), and the
/// origin comes from the alignment and the <em>fill box</em>, the bounds of the painted area in tiling space, which the paint does not
/// hold: tile (0, 0) is placed so that the alignment point of the tile coincides with the same alignment point of the fill box. The
/// alignment point is a corner, the middle of an edge or the center, so with <see cref="ImageAlignment.TopLeft"/> the top-left corners
/// coincide, with <see cref="ImageAlignment.Center"/> the centers coincide (the tile is centered in the box even when it is larger),
/// and with <see cref="ImageAlignment.BottomRight"/> the bottom-right corners coincide; the origin is
/// <c>box.Left + (box.Width - TileWidth) × fx</c> with fx = 0, 1/2 or 1 for left, middle or right, and the same for the vertical
/// axis. The alignment also fixes the phase of a repeating grid, because the other tiles follow from tile (0, 0). A pattern paint
/// has no alignment: <see cref="ForPattern(RectangleF)"/> starts the grid at the origin of the tile rectangle.
/// </para>
/// <para>
/// With <see cref="ImageTileMode.None"/> only tile (0, 0) exists and every other point is not covered (the area outside stays unpainted).
/// With the other modes the grid repeats without bound in both directions. <see cref="ImageTileMode.FlipX"/> mirrors the content of
/// the tiles whose column is odd, <see cref="ImageTileMode.FlipY"/> those whose row is odd and <see cref="ImageTileMode.FlipXY"/> mirrors
/// each axis by its own index, so tile (1, 1) is mirrored on both axes and tile (1, 0) on the horizontal axis only. Negative indexes
/// follow the same parity: −1 is odd and −2 is even. Mirroring turns the tile around its own center, so the picture on both sides of a
/// seam is the same and the result is continuous there.
/// </para>
/// <para>
/// Computation is in double precision in this fixed order: lattice coordinate <c>(p - origin) / size</c>, floor for the index, the
/// difference for the fraction, then a product with the tile size. A point more than 2^53 tiles from the origin has no representable
/// index and is not covered. The mapping is an immutable value; the default value has no tiles and covers nothing.
/// </para>
/// </remarks>
internal readonly struct TileMapping
{
    // Beyond 2^53 a double has no fraction, so neither the index nor its parity is defined.
    private const double MaximumLatticeMagnitude = 9007199254740992.0;

    private TileMapping(ImageTileMode mode, double originX, double originY, double tileWidth, double tileHeight)
    {
        Mode = mode;
        OriginX = originX;
        OriginY = originY;
        TileWidth = tileWidth;
        TileHeight = tileHeight;
    }

    /// <summary>Initializes the grid of an image paint.</summary>
    /// <param name="mode">Whether and how the tiles repeat.</param>
    /// <param name="alignment">The position of the first tile within the fill box.</param>
    /// <param name="fillBox">The bounds of the painted area in tiling space; finite, with a width and height that are not negative.</param>
    /// <param name="naturalSize">The natural size of the image in tiling units; finite and greater than zero in both directions.</param>
    /// <param name="scaleX">The horizontal scale relative to <paramref name="naturalSize"/>; finite and greater than zero.</param>
    /// <param name="scaleY">The vertical scale relative to <paramref name="naturalSize"/>; finite and greater than zero.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An enumeration value is not defined, <paramref name="fillBox"/> is not finite or has a negative size,
    /// <paramref name="naturalSize"/> is not finite and positive, or a scale is not finite and greater than zero.
    /// </exception>
    internal TileMapping(ImageTileMode mode, ImageAlignment alignment, RectangleF fillBox, SizeF naturalSize, float scaleX, float scaleY)
    {
        PaintChecks.RequireDefined(mode, nameof(mode));
        PaintChecks.RequireDefined(alignment, nameof(alignment));
        PaintChecks.RequireRectangle(fillBox, nameof(fillBox), positiveSize: false);
        if (!naturalSize.IsFinite || naturalSize.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(naturalSize), naturalSize, "The natural size must be finite and greater than zero in both directions.");
        }

        PaintChecks.RequirePositive(scaleX, nameof(scaleX));
        PaintChecks.RequirePositive(scaleY, nameof(scaleY));

        double width = (double)naturalSize.Width * scaleX;
        double height = (double)naturalSize.Height * scaleY;
        (double anchorX, double anchorY) = Anchor(alignment);
        Mode = mode;
        TileWidth = width;
        TileHeight = height;
        OriginX = fillBox.X + (((double)fillBox.Width - width) * anchorX);
        OriginY = fillBox.Y + (((double)fillBox.Height - height) * anchorY);
    }

    /// <summary>Gets whether and how the tiles repeat.</summary>
    internal ImageTileMode Mode { get; }

    /// <summary>Gets the x coordinate of the left edge of the tile in column 0.</summary>
    internal double OriginX { get; }

    /// <summary>Gets the y coordinate of the top edge of the tile in row 0.</summary>
    internal double OriginY { get; }

    /// <summary>Gets the width of a tile in tiling units; greater than zero except for the default value.</summary>
    internal double TileWidth { get; }

    /// <summary>Gets the height of a tile in tiling units; greater than zero except for the default value.</summary>
    internal double TileHeight { get; }

    /// <summary>Gets how texels beyond the left and right edge of a tile are addressed when the tile image is filtered.</summary>
    internal TileAddressing XAddressing => Mode switch
    {
        ImageTileMode.None => TileAddressing.Clamp,
        ImageTileMode.FlipX or ImageTileMode.FlipXY => TileAddressing.Mirror,
        _ => TileAddressing.Wrap,
    };

    /// <summary>Gets how texels beyond the top and bottom edge of a tile are addressed when the tile image is filtered.</summary>
    internal TileAddressing YAddressing => Mode switch
    {
        ImageTileMode.None => TileAddressing.Clamp,
        ImageTileMode.FlipY or ImageTileMode.FlipXY => TileAddressing.Mirror,
        _ => TileAddressing.Wrap,
    };

    /// <summary>Creates the grid of a pattern paint: tiles of the size of the tile rectangle that repeat without flipping from its origin.</summary>
    /// <param name="tileRect">The area of one tile, in tile space; finite with a width and height greater than zero.</param>
    /// <returns>The grid, in <see cref="ImageTileMode.Tile"/> mode.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tileRect"/> is not finite or has a width or height that is not greater than zero.</exception>
    internal static TileMapping ForPattern(RectangleF tileRect)
    {
        PaintChecks.RequireRectangle(tileRect, nameof(tileRect), positiveSize: true);
        return new TileMapping(ImageTileMode.Tile, tileRect.X, tileRect.Y, tileRect.Width, tileRect.Height);
    }

    /// <summary>Finds the tile that holds a point and the position of the point within the content of the tile.</summary>
    /// <param name="x">The x coordinate in tiling space.</param>
    /// <param name="y">The y coordinate in tiling space.</param>
    /// <returns>The tile and the position; <see cref="TileSample.IsCovered"/> is false for a point that is not painted, including a point with a NaN or infinite coordinate.</returns>
    internal TileSample Map(double x, double y)
    {
        if (!TryGetLattice(x, y, out double lx, out double ly))
        {
            return default;
        }

        double column = Math.Floor(lx);
        double row = Math.Floor(ly);
        long indexX = (long)column;
        long indexY = (long)row;
        if (Mode == ImageTileMode.None && (indexX != 0L || indexY != 0L))
        {
            return new TileSample(indexX, indexY, 0.0, 0.0, false);
        }

        double u = lx - column;
        double v = ly - row;
        if (XAddressing == TileAddressing.Mirror && (indexX & 1L) != 0L)
        {
            u = 1.0 - u;
        }

        if (YAddressing == TileAddressing.Mirror && (indexY & 1L) != 0L)
        {
            v = 1.0 - v;
        }

        return new TileSample(indexX, indexY, u * TileWidth, v * TileHeight, true);
    }

    /// <summary>Gets the position of a point on the grid, in tiles, when the point is painted.</summary>
    /// <param name="x">The x coordinate in tiling space.</param>
    /// <param name="y">The y coordinate in tiling space.</param>
    /// <param name="latticeX">The horizontal position in tiles from <see cref="OriginX"/>: the column is its floor and its fraction is the position within the tile before mirroring.</param>
    /// <param name="latticeY">The vertical position in tiles from <see cref="OriginY"/>.</param>
    /// <returns><see langword="true"/> when the point is covered, as <see cref="TileSample.IsCovered"/> of <see cref="Map(double, double)"/> says.</returns>
    internal bool TryLocate(double x, double y, out double latticeX, out double latticeY)
    {
        if (!TryGetLattice(x, y, out latticeX, out latticeY))
        {
            return false;
        }

        // The half-open tile [0, 1) in both lattice coordinates is tile (0, 0).
        return Mode != ImageTileMode.None || (latticeX >= 0.0 && latticeX < 1.0 && latticeY >= 0.0 && latticeY < 1.0);
    }

    // The alignment point of the tile and of the fill box, as the fraction of the free room (box minus tile) that the origin moves.
    private static (double X, double Y) Anchor(ImageAlignment alignment)
    {
        return alignment switch
        {
            ImageAlignment.TopLeft => (0.0, 0.0),
            ImageAlignment.Top => (0.5, 0.0),
            ImageAlignment.TopRight => (1.0, 0.0),
            ImageAlignment.Left => (0.0, 0.5),
            ImageAlignment.Center => (0.5, 0.5),
            ImageAlignment.Right => (1.0, 0.5),
            ImageAlignment.BottomLeft => (0.0, 1.0),
            ImageAlignment.Bottom => (0.5, 1.0),
            _ => (1.0, 1.0),
        };
    }

    // False for a NaN or infinite point, for the default value (no tile size) and where the index is not representable. NaN fails
    // every comparison, so the negated forms below also reject it.
    private bool TryGetLattice(double x, double y, out double latticeX, out double latticeY)
    {
        latticeX = 0.0;
        latticeY = 0.0;
        if (!(TileWidth > 0.0 && TileHeight > 0.0))
        {
            return false;
        }

        double lx = (x - OriginX) / TileWidth;
        double ly = (y - OriginY) / TileHeight;
        if (!(Math.Abs(lx) < MaximumLatticeMagnitude && Math.Abs(ly) < MaximumLatticeMagnitude))
        {
            return false;
        }

        latticeX = lx;
        latticeY = ly;
        return true;
    }
}
